using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

internal static class Wre2206Status
{
    internal const string Hostname = "zyxelsetup";
    internal const int MaximumResponseBytes = 256 * 1024;
    internal static readonly Uri Endpoint = new("http://zyxelsetup/home.asp", UriKind.Absolute);

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly TimeSpan DnsTimeout = TimeSpan.FromSeconds(3);

    internal static Task<IPAddress> ResolveTargetAsync(CancellationToken cancellationToken) =>
        ResolveTargetAsync(
            static (hostname, token) => Dns.GetHostAddressesAsync(hostname, token),
            cancellationToken);

    internal static async Task<IPAddress> ResolveTargetAsync(
        Func<string, CancellationToken, Task<IPAddress[]>> resolver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DnsTimeout);

        IPAddress[] resolved;
        try
        {
            resolved = await resolver(Hostname, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WreStatusException("DNS resolution timed out.");
        }
        catch (SocketException)
        {
            throw new WreStatusException("The documented WRE hostname did not resolve.");
        }

        var ipv4 = resolved
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
            .Distinct()
            .ToArray();
        if (ipv4.Length != 1 || !NetworkAddressPolicy.IsAllowedPrivateIpv4(ipv4[0]))
        {
            throw new WreStatusException(
                "zyxelsetup must resolve to exactly one RFC1918 IPv4 address.");
        }

        return ipv4[0];
    }

    internal static byte[] EncodeUsername(char[] username)
    {
        ArgumentNullException.ThrowIfNull(username);
        try
        {
            if (username.Length == 0 || username.AsSpan().Contains(':'))
            {
                throw new WreStatusException("The username must not be empty or contain ':'.");
            }

            return StrictUtf8.GetBytes(username);
        }
        catch (EncoderFallbackException)
        {
            throw new WreStatusException("The username contains an invalid Unicode sequence.");
        }
        finally
        {
            Array.Clear(username);
        }
    }

    internal static byte[] EncodePassword(char[] password)
    {
        ArgumentNullException.ThrowIfNull(password);
        try
        {
            return StrictUtf8.GetBytes(password);
        }
        catch (EncoderFallbackException)
        {
            throw new WreStatusException("The password contains an invalid Unicode sequence.");
        }
        finally
        {
            Array.Clear(password);
        }
    }

    internal static async Task<WreStatusResult> ReadStatusAsync(
        IWre2206Transport transport,
        byte[] usernameUtf8,
        byte[] passwordUtf8,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(usernameUtf8);
        ArgumentNullException.ThrowIfNull(passwordUtf8);

        byte[]? response = null;
        try
        {
            ValidateUsernameUtf8(usernameUtf8);
            response = await transport.GetHomeAsync(usernameUtf8, passwordUtf8, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return ParseHomePage(response);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(usernameUtf8);
            CryptographicOperations.ZeroMemory(passwordUtf8);
            if (response is not null)
            {
                CryptographicOperations.ZeroMemory(response);
            }
        }
    }

    internal static void ValidateUsernameUtf8(byte[] usernameUtf8)
    {
        if (usernameUtf8.Length == 0 || usernameUtf8.AsSpan().Contains((byte)':'))
        {
            throw new WreStatusException("The username must not be empty or contain ':'.");
        }

        try
        {
            _ = StrictUtf8.GetCharCount(usernameUtf8);
        }
        catch (DecoderFallbackException)
        {
            throw new WreStatusException("The username contains an invalid Unicode sequence.");
        }
    }

    internal static WreStatusResult ParseHomePage(ReadOnlySpan<byte> body)
    {
        if (body.Length > MaximumResponseBytes)
        {
            throw ParseFailure();
        }

        var connection = ReadConnection(body);
        var staObject = ReadUniqueObject(body, "var StaInfo={"u8);
        var firmware = ReadUniqueQuotedField(
            staObject,
            "runtimeCode:\""u8,
            (byte)'"',
            1,
            32,
            IsFirmwareByte);
        var uptime = ReadUniqueQuotedField(
            staObject,
            "uptime:\""u8,
            (byte)'"',
            1,
            32,
            static _ => true);
        if (!IsValidUptime(uptime))
        {
            throw ParseFailure();
        }

        var lanObject = ReadUniqueObject(body, "var LANInfo={"u8);
        var lanIpBytes = ReadUniqueQuotedField(
            lanObject,
            "lan_ip:'"u8,
            (byte)'\'',
            1,
            15,
            IsIpv4Byte);
        var lanMaskBytes = ReadUniqueQuotedField(
            lanObject,
            "lan_mask:'"u8,
            (byte)'\'',
            1,
            15,
            IsIpv4Byte);
        if (!TryParseIpv4(lanIpBytes, out _) ||
            !TryParseIpv4(lanMaskBytes, out var mask) ||
            !IsContiguousMask(mask))
        {
            throw ParseFailure();
        }

        return new WreStatusResult(
            Encoding.ASCII.GetString(firmware),
            Encoding.ASCII.GetString(uptime),
            Encoding.ASCII.GetString(lanIpBytes),
            Encoding.ASCII.GetString(lanMaskBytes),
            connection == (byte)'1' ? "CONNECTED" : "DISCONNECTED");
    }

    private static byte ReadConnection(ReadOnlySpan<byte> body)
    {
        ReadOnlySpan<byte> prefix = "var conn_sta = \""u8;
        var index = FindUnique(body, prefix);
        var valueIndex = index + prefix.Length;
        if (valueIndex + 3 > body.Length ||
            body[valueIndex] is not ((byte)'0') and not ((byte)'1') ||
            !body.Slice(valueIndex + 1, 2).SequenceEqual("\";"u8))
        {
            throw ParseFailure();
        }

        return body[valueIndex];
    }

    private static ReadOnlySpan<byte> ReadUniqueObject(ReadOnlySpan<byte> body, ReadOnlySpan<byte> prefix)
    {
        var index = FindUnique(body, prefix);
        var contentStart = index + prefix.Length;
        var terminatorOffset = body[contentStart..].IndexOf("};"u8);
        if (terminatorOffset < 0)
        {
            throw ParseFailure();
        }

        var objectBytes = body.Slice(contentStart, terminatorOffset);
        RejectComments(objectBytes);
        return objectBytes;
    }

    private static ReadOnlySpan<byte> ReadUniqueQuotedField(
        ReadOnlySpan<byte> objectBytes,
        ReadOnlySpan<byte> prefix,
        byte quote,
        int minimumLength,
        int maximumLength,
        Func<byte, bool> allowed)
    {
        var index = FindUnique(objectBytes, prefix);
        var boundary = index;
        while (boundary > 0 && IsAllowedFieldLeadingWhitespace(objectBytes[boundary - 1]))
        {
            boundary--;
        }

        if (boundary > 0)
        {
            if (objectBytes[boundary - 1] != (byte)',')
            {
                throw ParseFailure();
            }

            var previousValueEnd = boundary - 1;
            while (previousValueEnd > 0 && IsAllowedFieldLeadingWhitespace(objectBytes[previousValueEnd - 1]))
            {
                previousValueEnd--;
            }

            if (previousValueEnd == 0 ||
                objectBytes[previousValueEnd - 1] is not ((byte)'\'') and not ((byte)'"'))
            {
                throw ParseFailure();
            }
        }

        var valueStart = index + prefix.Length;
        var remaining = objectBytes[valueStart..];
        var end = remaining.IndexOf(quote);
        if (end < minimumLength || end > maximumLength)
        {
            throw ParseFailure();
        }

        var valueBoundary = end + 1;
        while (valueBoundary < remaining.Length && IsAllowedFieldLeadingWhitespace(remaining[valueBoundary]))
        {
            valueBoundary++;
        }

        if (valueBoundary < remaining.Length && remaining[valueBoundary] != (byte)',')
        {
            throw ParseFailure();
        }

        var value = remaining[..end];
        foreach (var current in value)
        {
            if (!allowed(current))
            {
                throw ParseFailure();
            }
        }

        return value;
    }

    private static bool IsAllowedFieldLeadingWhitespace(byte value) =>
        value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    private static void RejectComments(ReadOnlySpan<byte> objectBytes)
    {
        byte quote = 0;
        var escaped = false;
        for (var index = 0; index < objectBytes.Length; index++)
        {
            var current = objectBytes[index];
            if (quote != 0)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (current == (byte)'\\')
                {
                    escaped = true;
                }
                else if (current == quote)
                {
                    quote = 0;
                }

                continue;
            }

            if (current is (byte)'\'' or (byte)'"')
            {
                quote = current;
            }
            else if (current == (byte)'/' && index + 1 < objectBytes.Length &&
                     objectBytes[index + 1] is (byte)'/' or (byte)'*')
            {
                throw ParseFailure();
            }
        }
    }

    private static int FindUnique(ReadOnlySpan<byte> source, ReadOnlySpan<byte> value)
    {
        var first = source.IndexOf(value);
        if (first < 0 || source[(first + value.Length)..].IndexOf(value) >= 0)
        {
            throw ParseFailure();
        }

        return first;
    }

    private static bool IsFirmwareByte(byte value) =>
        (value >= (byte)'A' && value <= (byte)'Z') ||
        (value >= (byte)'a' && value <= (byte)'z') ||
        (value >= (byte)'0' && value <= (byte)'9') ||
        value is (byte)'(' or (byte)')' or (byte)'.' or (byte)'_' or (byte)'-';

    private static bool IsIpv4Byte(byte value) =>
        (value >= (byte)'0' && value <= (byte)'9') || value == (byte)'.';

    private static bool IsValidUptime(ReadOnlySpan<byte> value)
    {
        var offset = 0;
        return ReadDigits(value, ref offset, 1, 4) && ReadLiteral(value, ref offset, "day:"u8) &&
               ReadDigits(value, ref offset, 1, 2) && ReadLiteral(value, ref offset, "h:"u8) &&
               ReadDigits(value, ref offset, 1, 2) && ReadLiteral(value, ref offset, "m:"u8) &&
               ReadDigits(value, ref offset, 1, 2) && ReadLiteral(value, ref offset, "s"u8) &&
               offset == value.Length;
    }

    private static bool ReadDigits(ReadOnlySpan<byte> value, ref int offset, int minimum, int maximum)
    {
        var start = offset;
        while (offset < value.Length && offset - start < maximum &&
               value[offset] >= (byte)'0' && value[offset] <= (byte)'9')
        {
            offset++;
        }

        return offset - start >= minimum;
    }

    private static bool ReadLiteral(ReadOnlySpan<byte> value, ref int offset, ReadOnlySpan<byte> literal)
    {
        if (offset + literal.Length > value.Length || !value.Slice(offset, literal.Length).SequenceEqual(literal))
        {
            return false;
        }

        offset += literal.Length;
        return true;
    }

    private static bool TryParseIpv4(ReadOnlySpan<byte> value, out uint address)
    {
        address = 0;
        var offset = 0;
        for (var part = 0; part < 4; part++)
        {
            if (offset >= value.Length || value[offset] < (byte)'0' || value[offset] > (byte)'9')
            {
                return false;
            }

            var octet = 0;
            var digits = 0;
            var octetStart = offset;
            while (offset < value.Length && value[offset] >= (byte)'0' && value[offset] <= (byte)'9')
            {
                if (++digits > 3)
                {
                    return false;
                }

                octet = (octet * 10) + value[offset++] - (byte)'0';
                if (octet > 255)
                {
                    return false;
                }
            }

            if (digits > 1 && value[octetStart] == (byte)'0')
            {
                return false;
            }

            address = (address << 8) | (uint)octet;
            if (part < 3)
            {
                if (offset >= value.Length || value[offset++] != (byte)'.')
                {
                    return false;
                }
            }
        }

        return offset == value.Length;
    }

    private static bool IsContiguousMask(uint mask)
    {
        var inverted = ~mask;
        return (inverted & unchecked(inverted + 1)) == 0;
    }

    private static WreStatusException ParseFailure() =>
        new("The WRE status page did not match the required safe format.");
}

internal interface IWre2206Transport : IDisposable
{
    Task<byte[]> GetHomeAsync(byte[] usernameUtf8, byte[] passwordUtf8, CancellationToken cancellationToken);
}

internal sealed class Wre2206HttpTransport : IWre2206Transport
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    private readonly HttpClient client;
    private int sendCount;

    internal Wre2206HttpTransport(IPAddress pinnedAddress)
        : this(pinnedAddress, CreateProductionHandler(pinnedAddress))
    {
    }

    internal Wre2206HttpTransport(IPAddress pinnedAddress, HttpMessageHandler handler)
    {
        if (!NetworkAddressPolicy.IsAllowedPrivateIpv4(pinnedAddress))
        {
            throw new ArgumentOutOfRangeException(nameof(pinnedAddress));
        }

        ArgumentNullException.ThrowIfNull(handler);
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<byte[]> GetHomeAsync(
        byte[] usernameUtf8,
        byte[] passwordUtf8,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(usernameUtf8);
        ArgumentNullException.ThrowIfNull(passwordUtf8);

        byte[]? credentialBytes = null;
        string? base64Credential = null;
        try
        {
            Wre2206Status.ValidateUsernameUtf8(usernameUtf8);
            if (Interlocked.Increment(ref sendCount) != 1)
            {
                throw new WreStatusException("The WRE status flow exceeded the one-GET limit.");
            }

            credentialBytes = new byte[usernameUtf8.Length + 1 + passwordUtf8.Length];
            usernameUtf8.CopyTo(credentialBytes, 0);
            credentialBytes[usernameUtf8.Length] = (byte)':';
            passwordUtf8.CopyTo(credentialBytes, usernameUtf8.Length + 1);
            base64Credential = Convert.ToBase64String(credentialBytes);

            using var request = new HttpRequestMessage(HttpMethod.Get, Wre2206Status.Endpoint);
            request.Headers.Host = Wre2206Status.Hostname;
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", base64Credential);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                using var response = await client.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token);
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new WreStatusException("The WRE endpoint did not return the required response.");
                }

                if (!string.Equals(
                        response.Content.Headers.ContentType?.MediaType,
                        "text/html",
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new WreStatusException("The WRE endpoint did not return the required response.");
                }

                return await ReadBoundedAsync(response.Content, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new WreStatusException("The WRE HTTP request timed out.");
            }
            catch (HttpRequestException)
            {
                throw new WreStatusException("The WRE HTTP request failed.");
            }
            catch (IOException)
            {
                throw new WreStatusException("The WRE HTTP response could not be read safely.");
            }
        }
        finally
        {
            if (credentialBytes is not null)
            {
                CryptographicOperations.ZeroMemory(credentialBytes);
            }

            CryptographicOperations.ZeroMemory(usernameUtf8);
            CryptographicOperations.ZeroMemory(passwordUtf8);

            // base64Credential and the HTTP header are immutable strings and cannot be zeroed reliably.
            base64Credential = null;
        }
    }

    public void Dispose() => client.Dispose();

    internal static IPEndPoint MapPinnedEndpoint(DnsEndPoint requested, IPAddress pinnedAddress)
    {
        ArgumentNullException.ThrowIfNull(requested);
        if (!string.Equals(requested.Host, Wre2206Status.Hostname, StringComparison.OrdinalIgnoreCase) ||
            requested.Port != 80 ||
            !NetworkAddressPolicy.IsAllowedPrivateIpv4(pinnedAddress))
        {
            throw new WreStatusException("The WRE connection target did not match the pinned endpoint.");
        }

        return new IPEndPoint(pinnedAddress, 80);
    }

    private static SocketsHttpHandler CreateProductionHandler(IPAddress pinnedAddress)
    {
        if (!NetworkAddressPolicy.IsAllowedPrivateIpv4(pinnedAddress))
        {
            throw new ArgumentOutOfRangeException(nameof(pinnedAddress));
        }

        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            Credentials = null,
            DefaultProxyCredentials = null,
            UseCookies = false,
            UseProxy = false,
            ConnectCallback = async (context, cancellationToken) =>
            {
                var endpoint = MapPinnedEndpoint(context.DnsEndPoint, pinnedAddress);
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(endpoint, cancellationToken);
                    if (socket.RemoteEndPoint is not IPEndPoint remote || !remote.Equals(endpoint))
                    {
                        throw new WreStatusException("The WRE connection did not reach the pinned endpoint.");
                    }

                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long length && length > Wre2206Status.MaximumResponseBytes)
        {
            throw new WreStatusException("The WRE response exceeded the size limit.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var rented = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            while (true)
            {
                var remaining = Wre2206Status.MaximumResponseBytes + 1 - (int)output.Length;
                var read = await stream.ReadAsync(
                    rented.AsMemory(0, Math.Min(rented.Length, remaining)),
                    cancellationToken);
                if (read == 0)
                {
                    return output.ToArray();
                }

                if (output.Length + read > Wre2206Status.MaximumResponseBytes)
                {
                    throw new WreStatusException("The WRE response exceeded the size limit.");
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

internal sealed class WreStatusException : Exception
{
    internal WreStatusException(string message)
        : base(message)
    {
    }
}

internal sealed record WreStatusResult(
    string Firmware,
    string Uptime,
    string LanIpv4,
    string LanMask,
    string UpstreamConnection);
