using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

internal static class DLinkHnapStatus
{
    internal const string Hostname = "dlinkap.local";
    internal const string SoapNamespace = "http://schemas.xmlsoap.org/soap/envelope/";
    internal const string HnapNamespace = "http://purenetworks.com/HNAP1/";
    internal const string XmlSchemaInstanceNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    internal const string XmlSchemaNamespace = "http://www.w3.org/2001/XMLSchema";
    internal const int MaximumResponseBytes = 256 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly TimeSpan DnsTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FlowTimeout = TimeSpan.FromSeconds(30);

    internal static async Task<IPAddress> ResolveTargetAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DnsTimeout);

        IPAddress[] resolved;
        try
        {
            resolved = await Dns.GetHostAddressesAsync(Hostname, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DapStatusException("DNS resolution timed out.");
        }
        catch (SocketException)
        {
            throw new DapStatusException("The documented DAP hostname did not resolve.");
        }

        var ipv4 = resolved
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
            .Distinct()
            .ToArray();
        if (ipv4.Length != 1 || !NetworkAddressPolicy.IsAllowedPrivateIpv4(ipv4[0]))
        {
            throw new DapStatusException(
                "dlinkap.local must resolve to exactly one RFC1918 IPv4 address.");
        }

        return ipv4[0];
    }

    internal static byte[] EncodePassword(char[] password)
    {
        try
        {
            return StrictUtf8.GetBytes(password);
        }
        catch (EncoderFallbackException)
        {
            throw new DapStatusException("The password contains an invalid Unicode sequence.");
        }
    }

    internal static async Task<DapModeResult> ReadModeAsync(
        IDapHnapTransport transport,
        byte[] passwordUtf8,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(passwordUtf8);

        using var flowTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        flowTimeout.CancelAfter(FlowTimeout);

        byte[]? privateKeyAscii = null;
        byte[]? challengeEnvelope = null;
        byte[]? loginEnvelope = null;
        byte[]? modeEnvelope = null;
        byte[]? challengeXml = null;
        byte[]? loginXml = null;
        byte[]? modeXml = null;
        byte[]? challengeBytes = null;
        var currentStage = "Login challenge";
        try
        {
            challengeEnvelope = BuildLoginEnvelope("request", string.Empty);
            DapLoginResponse challenge;
            try
            {
                challengeXml = await transport.PostAsync(
                    DapHnapAction.Login,
                    challengeEnvelope,
                    privateKeyAscii: null,
                    sessionCookie: null,
                    flowTimeout.Token);
                flowTimeout.Token.ThrowIfCancellationRequested();
                challenge = ParseLoginResponse(challengeXml, requireChallengeFields: true);
            }
            catch (DapStatusException exception)
            {
                throw StageFailure(currentStage, exception);
            }

            privateKeyAscii = DerivePrivateKeyAscii(
                challenge.PublicKey!,
                passwordUtf8,
                challenge.Challenge!);
            challengeBytes = StrictUtf8.GetBytes(challenge.Challenge!);
            var loginPassword = ComputeUpperHexHmac(privateKeyAscii, challengeBytes);
            Zero(challengeBytes);
            challengeBytes = null;
            loginEnvelope = BuildLoginEnvelope("login", loginPassword);
            currentStage = "Login authentication";
            try
            {
                loginXml = await transport.PostAsync(
                    DapHnapAction.Login,
                    loginEnvelope,
                    privateKeyAscii,
                    challenge.Cookie,
                    flowTimeout.Token);
                flowTimeout.Token.ThrowIfCancellationRequested();
                _ = ParseLoginResponse(loginXml, requireChallengeFields: false);
            }
            catch (DapStatusException exception)
            {
                throw StageFailure(currentStage, exception);
            }

            modeEnvelope = BuildGetOperationModeEnvelope();
            currentStage = "GetOperationMode";
            try
            {
                modeXml = await transport.PostAsync(
                    DapHnapAction.GetOperationMode,
                    modeEnvelope,
                    privateKeyAscii,
                    challenge.Cookie,
                    flowTimeout.Token);
                flowTimeout.Token.ThrowIfCancellationRequested();
                return ParseOperationModeResponse(modeXml);
            }
            catch (DapStatusException exception)
            {
                throw StageFailure(currentStage, exception);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DapStatusException($"{currentStage} stage failed: the DAP status flow exceeded its total timeout.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordUtf8);
            Zero(privateKeyAscii);
            Zero(challengeEnvelope);
            Zero(loginEnvelope);
            Zero(modeEnvelope);
            Zero(challengeXml);
            Zero(loginXml);
            Zero(modeXml);
            Zero(challengeBytes);
        }
    }

    internal static byte[] DerivePrivateKeyAscii(
        string publicKey,
        ReadOnlySpan<byte> passwordUtf8,
        string challenge)
    {
        var publicKeyBytes = StrictUtf8.GetBytes(publicKey);
        var challengeBytes = StrictUtf8.GetBytes(challenge);
        var combinedKey = new byte[publicKeyBytes.Length + passwordUtf8.Length];
        try
        {
            publicKeyBytes.CopyTo(combinedKey, 0);
            passwordUtf8.CopyTo(combinedKey.AsSpan(publicKeyBytes.Length));
            return ComputeUpperHexHmacAscii(combinedKey, challengeBytes);
        }
        finally
        {
            Zero(publicKeyBytes);
            Zero(challengeBytes);
            Zero(combinedKey);
        }
    }

    internal static string ComputeUpperHexHmac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        var keyBytes = key.ToArray();
        var dataBytes = data.ToArray();
        byte[]? digest = null;
        try
        {
            using var hmac = new HMACMD5(keyBytes);
            digest = hmac.ComputeHash(dataBytes);
            return Convert.ToHexString(digest);
        }
        finally
        {
            Zero(keyBytes);
            Zero(dataBytes);
            Zero(digest);
        }
    }

    private static byte[] ComputeUpperHexHmacAscii(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        var keyBytes = key.ToArray();
        var dataBytes = data.ToArray();
        byte[]? digest = null;
        try
        {
            using var hmac = new HMACMD5(keyBytes);
            digest = hmac.ComputeHash(dataBytes);
            var output = new byte[digest.Length * 2];
            const string hex = "0123456789ABCDEF";
            for (var index = 0; index < digest.Length; index++)
            {
                output[index * 2] = (byte)hex[digest[index] >> 4];
                output[index * 2 + 1] = (byte)hex[digest[index] & 0x0F];
            }

            return output;
        }
        finally
        {
            Zero(keyBytes);
            Zero(dataBytes);
            Zero(digest);
        }
    }

    internal static DapLoginResponse ParseLoginResponse(byte[] xml, bool requireChallengeFields)
    {
        var response = GetExpectedResponse(xml, "LoginResponse");
        var result = GetRequiredSingleText(response, "LoginResult", 128);
        if (result.Equals("ERROR", StringComparison.OrdinalIgnoreCase) ||
            result.Equals("FAILED", StringComparison.OrdinalIgnoreCase))
        {
            throw new DapStatusException("The DAP endpoint rejected the login stage.");
        }

        if (!requireChallengeFields)
        {
            return new(result, null, null, null);
        }

        var challenge = GetRequiredSingleText(response, "Challenge", 4096);
        var cookie = GetRequiredSingleText(response, "Cookie", 4096);
        var publicKey = GetRequiredSingleText(response, "PublicKey", 4096);
        return new(result, challenge, cookie, publicKey);
    }

    internal static DapModeResult ParseOperationModeResponse(byte[] xml)
    {
        var response = GetExpectedResponse(xml, "GetOperationModeResponse");
        var result = GetRequiredSingleText(response, "GetOperationModeResult", 128);
        if (!result.Equals("OK", StringComparison.OrdinalIgnoreCase))
        {
            throw new DapStatusException("The DAP endpoint returned an unknown operation-mode result.");
        }

        var operationModeList = GetRequiredSingleElement(response, "OperationModeList");
        var operationModeInfo = GetRequiredSingleElement(operationModeList, "OperationModeInfo");
        var currentMode = GetRequiredSingleText(operationModeInfo, "CurrentOPMode", 128);
        return currentMode switch
        {
            "WirelessAp" => new(currentMode, "Ethernet"),
            "WirelessRepeaterExtender" => new(currentMode, "Wi-Fi"),
            _ => throw new DapStatusException("The DAP endpoint returned an unknown CurrentOPMode value.")
        };
    }

    internal static byte[] BuildLoginEnvelope(string action, string loginPassword)
    {
        if (action is not "request" and not "login")
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        return BuildEnvelope(writer =>
        {
            writer.WriteStartElement("Login", HnapNamespace);
            WriteFullElementString(writer, "Action", action);
            // The manual's account hint is lowercase "admin"; the observed A1/1.06 firmware
            // JavaScript sends the HNAP wire value with this exact "Admin" casing.
            WriteFullElementString(writer, "Username", "Admin");
            WriteFullElementString(writer, "LoginPassword", loginPassword);
            WriteFullElementString(writer, "Captcha", string.Empty);
            writer.WriteFullEndElement();
        });
    }

    internal static byte[] BuildGetOperationModeEnvelope() => BuildEnvelope(writer =>
    {
        writer.WriteStartElement("GetOperationMode", HnapNamespace);
        writer.WriteFullEndElement();
    });

    private static byte[] BuildEnvelope(Action<XmlWriter> writeBody)
    {
        using var buffer = new MemoryStream();
        try
        {
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                OmitXmlDeclaration = false,
                CloseOutput = false
            };
            using (var writer = XmlWriter.Create(buffer, settings))
            {
                writer.WriteStartDocument();
                writer.WriteStartElement("soap", "Envelope", SoapNamespace);
                writer.WriteAttributeString("xmlns", "xsi", null, XmlSchemaInstanceNamespace);
                writer.WriteAttributeString("xmlns", "xsd", null, XmlSchemaNamespace);
                writer.WriteStartElement("soap", "Body", SoapNamespace);
                writeBody(writer);
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndDocument();
            }

            return buffer.ToArray();
        }
        finally
        {
            if (buffer.TryGetBuffer(out var segment) && segment.Array is not null)
            {
                CryptographicOperations.ZeroMemory(segment.Array);
            }
        }
    }

    private static void WriteFullElementString(XmlWriter writer, string localName, string value)
    {
        writer.WriteStartElement(localName, HnapNamespace);
        writer.WriteString(value);
        writer.WriteFullEndElement();
    }

    private static DapStatusException StageFailure(string stage, DapStatusException exception) =>
        new($"{stage} stage failed: {exception.Message}");

    private static XElement GetExpectedResponse(byte[] xml, string responseName)
    {
        if (xml.Length == 0 || xml.Length > MaximumResponseBytes)
        {
            throw new DapStatusException("The SOAP response size is invalid.");
        }

        try
        {
            using var buffer = new MemoryStream(xml, writable: false);
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumResponseBytes,
                MaxCharactersFromEntities = 0
            };
            using var reader = XmlReader.Create(buffer, settings);
            var document = XDocument.Load(reader, LoadOptions.None);
            var envelope = document.Root;
            if (envelope?.Name != XName.Get("Envelope", SoapNamespace))
            {
                throw new DapStatusException("The SOAP envelope namespace or root is invalid.");
            }

            var body = GetRequiredSingleElement(envelope, "Body", SoapNamespace);
            return GetRequiredSingleElement(body, responseName);
        }
        catch (DapStatusException)
        {
            throw;
        }
        catch (Exception exception) when (exception is XmlException or InvalidOperationException)
        {
            throw new DapStatusException("The SOAP response XML is malformed.");
        }
    }

    private static XElement GetRequiredSingleElement(
        XElement parent,
        string localName,
        string elementNamespace = HnapNamespace)
    {
        var matches = parent.Elements(XName.Get(localName, elementNamespace)).Take(2).ToArray();
        if (matches.Length != 1)
        {
            throw new DapStatusException($"The SOAP response has a missing or duplicate {localName} element.");
        }

        return matches[0];
    }

    private static string GetRequiredSingleText(XElement parent, string localName, int maximumLength)
    {
        var element = GetRequiredSingleElement(parent, localName);
        if (element.HasElements || string.IsNullOrEmpty(element.Value) || element.Value.Length > maximumLength)
        {
            throw new DapStatusException($"The SOAP response has an invalid {localName} value.");
        }

        return element.Value;
    }

    private static void Zero(byte[]? buffer)
    {
        if (buffer is not null)
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}

internal enum DapHnapAction
{
    Login,
    GetOperationMode
}

internal interface IDapHnapTransport : IDisposable
{
    Task<byte[]> PostAsync(
        DapHnapAction action,
        byte[] envelope,
        byte[]? privateKeyAscii,
        string? sessionCookie,
        CancellationToken cancellationToken);
}

internal sealed class DapHnapHttpTransport : IDapHnapTransport
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private const long TimestampModulusSeconds = 2_000_000_000;

    private readonly HttpClient client;
    private readonly Uri endpoint;
    private int postCount;

    internal DapHnapHttpTransport(IPAddress address)
    {
        if (!NetworkAddressPolicy.IsAllowedPrivateIpv4(address))
        {
            throw new ArgumentOutOfRangeException(nameof(address));
        }

        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            UseProxy = false
        };
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        endpoint = new Uri($"http://{address}/HNAP1/", UriKind.Absolute);
    }

    public async Task<byte[]> PostAsync(
        DapHnapAction action,
        byte[] envelope,
        byte[]? privateKeyAscii,
        string? sessionCookie,
        CancellationToken cancellationToken)
    {
        if (++postCount > 3)
        {
            throw new DapStatusException("The DAP status flow exceeded the three-POST limit.");
        }

        var quotedSoapAction = GetQuotedSoapAction(action);

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Host = DLinkHnapStatus.Hostname;
        request.Headers.TryAddWithoutValidation("SOAPAction", quotedSoapAction);
        request.Content = new ByteArrayContent(envelope);
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse("text/xml; charset=utf-8");

        if (privateKeyAscii is null)
        {
            if (sessionCookie is not null)
            {
                throw new DapStatusException("A session cookie cannot be sent before authentication.");
            }
        }
        else
        {
            if (string.IsNullOrEmpty(sessionCookie))
            {
                throw new DapStatusException("The authenticated HNAP request is missing its session cookie.");
            }

            var authHeader = BuildHnapAuthHeader(
                privateKeyAscii,
                action,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            request.Headers.TryAddWithoutValidation("HNAP_AUTH", authHeader);

            request.Headers.TryAddWithoutValidation("Cookie", $"uid={EncodeURIComponent(sessionCookie)}");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new DapStatusException($"The DAP endpoint returned HTTP {(int)response.StatusCode}.");
            }

            return await ReadBoundedAsync(response.Content, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DapStatusException("The DAP HTTP request timed out.");
        }
        catch (HttpRequestException)
        {
            throw new DapStatusException("The DAP HTTP request failed.");
        }
        catch (IOException)
        {
            throw new DapStatusException("The DAP HTTP response could not be read safely.");
        }
    }

    public void Dispose() => client.Dispose();

    internal static string BuildHnapAuthHeader(
        ReadOnlySpan<byte> privateKeyAscii,
        DapHnapAction action,
        long unixMilliseconds)
    {
        if (unixMilliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unixMilliseconds));
        }

        var timestamp = ((unixMilliseconds / 1000) % TimestampModulusSeconds).ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        var quotedSoapAction = GetQuotedSoapAction(action);
        var authData = Encoding.UTF8.GetBytes(timestamp + quotedSoapAction);
        try
        {
            var authDigest = DLinkHnapStatus.ComputeUpperHexHmac(privateKeyAscii, authData);
            return $"{authDigest} {timestamp}";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(authData);
        }
    }

    internal static string GetQuotedSoapAction(DapHnapAction action)
    {
        var actionName = action switch
        {
            DapHnapAction.Login => "Login",
            DapHnapAction.GetOperationMode => "GetOperationMode",
            _ => throw new DapStatusException("The HNAP action is not allowed.")
        };
        return $"\"{DLinkHnapStatus.HnapNamespace}{actionName}\"";
    }

    internal static string EncodeURIComponent(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var builder = new StringBuilder(bytes.Length * 3);
        try
        {
            foreach (var current in bytes)
            {
                if ((current >= (byte)'A' && current <= (byte)'Z') ||
                    (current >= (byte)'a' && current <= (byte)'z') ||
                    (current >= (byte)'0' && current <= (byte)'9') ||
                    current is (byte)'-' or (byte)'_' or (byte)'.' or (byte)'!' or (byte)'~' or
                        (byte)'*' or (byte)'\'' or (byte)'(' or (byte)')')
                {
                    builder.Append((char)current);
                }
                else
                {
                    builder.Append('%');
                    builder.Append(current.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            return builder.ToString();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long length && length > DLinkHnapStatus.MaximumResponseBytes)
        {
            throw new DapStatusException("The DAP SOAP response exceeded the size limit.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var rented = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            while (true)
            {
                var remaining = DLinkHnapStatus.MaximumResponseBytes + 1 - (int)output.Length;
                var read = await stream.ReadAsync(
                    rented.AsMemory(0, Math.Min(rented.Length, remaining)),
                    cancellationToken);
                if (read == 0)
                {
                    return output.ToArray();
                }

                if (output.Length + read > DLinkHnapStatus.MaximumResponseBytes)
                {
                    throw new DapStatusException("The DAP SOAP response exceeded the size limit.");
                }

                output.Write(rented, 0, read);
            }
        }
        finally
        {
            if (output.TryGetBuffer(out var segment) && segment.Array is not null)
            {
                CryptographicOperations.ZeroMemory(segment.Array);
            }

            CryptographicOperations.ZeroMemory(rented);
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}

internal sealed class DapStatusException : Exception
{
    internal DapStatusException(string message)
        : base(message)
    {
    }
}

internal sealed record DapLoginResponse(
    string Result,
    string? Challenge,
    string? Cookie,
    string? PublicKey);

internal sealed record DapModeResult(string RawMode, string DisplayMode);
