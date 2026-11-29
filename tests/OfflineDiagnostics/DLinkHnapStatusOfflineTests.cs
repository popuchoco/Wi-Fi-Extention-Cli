using System.Net;
using System.Text;
using System.Xml.Linq;

internal static class DLinkHnapStatusOfflineTests
{
    private static readonly byte[] ChallengeResponse = Xml("""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
          <soap:Body>
            <LoginResponse xmlns="http://purenetworks.com/HNAP1/">
              <LoginResult>OK</LoginResult>
              <Challenge>challenge-123</Challenge>
              <Cookie>cookie value/123</Cookie>
              <PublicKey>public-key-456</PublicKey>
            </LoginResponse>
          </soap:Body>
        </soap:Envelope>
        """);

    private static readonly byte[] LoginResponse = Xml("""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
          <soap:Body>
            <LoginResponse xmlns="http://purenetworks.com/HNAP1/">
              <LoginResult>OK</LoginResult>
            </LoginResponse>
          </soap:Body>
        </soap:Envelope>
        """);

    internal static async Task<int> RunAsync()
    {
        var tests = new (string Name, Func<Task> Run)[]
        {
            ("HMAC-MD5 RFC 2202 vector", TestHmacKnownVectorAsync),
            ("HMAC-MD5 UTF-8 vector", TestHmacUtf8VectorAsync),
            ("HNAP auth JS seconds modulo and action formatting", TestHnapAuthHeaderAsync),
            ("JavaScript cookie encoding", TestCookieEncodingAsync),
            ("exact SOAP envelope namespaces", TestEnvelopeNamespacesAsync),
            ("shared RFC1918 IPv4 boundaries", TestNetworkAddressPolicyAsync),
            ("discovery model hints remain unauthenticated heuristics", TestModelHintsAsync),
            ("login response parsing", TestLoginResponseAsync),
            ("known mode mappings", TestKnownModesAsync),
            ("malformed XML rejected", () => ExpectParseFailureAsync("<broken", false)),
            ("DTD rejected", TestDtdRejectedAsync),
            ("wrong namespace rejected", TestWrongNamespaceRejectedAsync),
            ("missing mode rejected", TestMissingModeRejectedAsync),
            ("duplicate mode rejected", TestDuplicateModeRejectedAsync),
            ("unknown mode rejected", TestUnknownModeRejectedAsync),
            ("missing operation result rejected", TestMissingResultRejectedAsync),
            ("duplicate operation result rejected", TestDuplicateResultRejectedAsync),
            ("unknown operation result rejected", TestUnknownResultRejectedAsync),
            ("successful stage order and three-call cap", TestStageOrderAsync),
            ("first HTTP failure stops without retry", () => TestFailureStopsAsync(1)),
            ("second HTTP failure stops without retry", () => TestFailureStopsAsync(2)),
            ("third HTTP failure stops without retry", () => TestFailureStopsAsync(3)),
            ("cancellation after challenge stops before authentication", () => TestCancellationStopsAsync(1)),
            ("cancellation after authentication stops before mode request", () => TestCancellationStopsAsync(2)),
            ("cancellation after mode response remains cancelled", () => TestCancellationStopsAsync(3))
        };

        var failures = 0;
        foreach (var test in tests)
        {
            try
            {
                await test.Run();
                Console.WriteLine($"PASS {test.Name}");
            }
            catch (Exception exception)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
            }
        }

        Console.WriteLine($"Offline DAP tests: {tests.Length - failures} passed, {failures} failed.");
        return failures == 0 ? 0 : 1;
    }

    private static Task TestHmacKnownVectorAsync()
    {
        var key = Enumerable.Repeat((byte)0x0b, 16).ToArray();
        var data = Encoding.ASCII.GetBytes("Hi There");
        var actual = DLinkHnapStatus.ComputeUpperHexHmac(key, data);
        Equal("9294727A3638BB1C13F48EF8158BFC9D", actual, "RFC HMAC-MD5 output");
        return Task.CompletedTask;
    }

    private static Task TestHmacUtf8VectorAsync()
    {
        var key = Encoding.UTF8.GetBytes("密碼");
        var data = Encoding.UTF8.GetBytes("挑戰");
        var actual = DLinkHnapStatus.ComputeUpperHexHmac(key, data);
        Equal("FDD7FC5E2623DD3134653AEDD1DDEAD5", actual, "UTF-8 HMAC-MD5 output");
        return Task.CompletedTask;
    }

    private static Task TestHnapAuthHeaderAsync()
    {
        var privateKey = Encoding.ASCII.GetBytes("00112233445566778899AABBCCDDEEFF");
        var actual = DapHnapHttpTransport.BuildHnapAuthHeader(
            privateKey,
            DapHnapAction.GetOperationMode,
            2_000_000_123_999);
        Equal(
            "F7C140171AB625DF4E2323DF488986BE 123",
            actual,
            "HNAP_AUTH header");
        Equal(
            "\"http://purenetworks.com/HNAP1/Login\"",
            DapHnapHttpTransport.GetQuotedSoapAction(DapHnapAction.Login),
            "quoted Login SOAPAction");
        Equal(
            "\"http://purenetworks.com/HNAP1/GetOperationMode\"",
            DapHnapHttpTransport.GetQuotedSoapAction(DapHnapAction.GetOperationMode),
            "quoted GetOperationMode SOAPAction");
        return Task.CompletedTask;
    }

    private static Task TestCookieEncodingAsync()
    {
        Equal(
            "cookie%20value%2F%E5%AF%86%E7%A2%BC!~*'()",
            DapHnapHttpTransport.EncodeURIComponent("cookie value/密碼!~*'()"),
            "encodeURIComponent-compatible cookie value");
        return Task.CompletedTask;
    }

    private static Task TestEnvelopeNamespacesAsync()
    {
        var loginText = Encoding.UTF8.GetString(
            DLinkHnapStatus.BuildLoginEnvelope("request", string.Empty));
        True(
            loginText.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", StringComparison.Ordinal),
            "UTF-8 XML declaration");
        True(
            loginText.Contains($"xmlns:xsi=\"{DLinkHnapStatus.XmlSchemaInstanceNamespace}\"", StringComparison.Ordinal),
            "xsi namespace declaration");
        True(
            loginText.Contains($"xmlns:xsd=\"{DLinkHnapStatus.XmlSchemaNamespace}\"", StringComparison.Ordinal),
            "xsd namespace declaration");
        True(
            loginText.Contains($"xmlns:soap=\"{DLinkHnapStatus.SoapNamespace}\"", StringComparison.Ordinal),
            "soap namespace declaration");
        True(
            loginText.Contains("<LoginPassword></LoginPassword>", StringComparison.Ordinal),
            "full empty LoginPassword element");
        True(
            loginText.Contains("<Captcha></Captcha>", StringComparison.Ordinal),
            "full empty Captcha element");
        True(
            !loginText.Contains("<LoginPassword />", StringComparison.Ordinal) &&
            !loginText.Contains("<Captcha />", StringComparison.Ordinal),
            "no self-closing Login fields");

        var escapedText = Encoding.UTF8.GetString(
            DLinkHnapStatus.BuildLoginEnvelope("login", "A<&\"B"));
        True(
            escapedText.Contains("<LoginPassword>A&lt;&amp;\"B</LoginPassword>", StringComparison.Ordinal),
            "LoginPassword XML escaping");

        var login = XDocument.Parse(loginText);
        var envelope = login.Root;
        Equal(XName.Get("Envelope", DLinkHnapStatus.SoapNamespace), envelope?.Name, "SOAP envelope name");
        var body = envelope!.Elements(XName.Get("Body", DLinkHnapStatus.SoapNamespace)).Single();
        var action = body.Elements(XName.Get("Login", DLinkHnapStatus.HnapNamespace)).Single();
        Equal("request", action.Element(XName.Get("Action", DLinkHnapStatus.HnapNamespace))?.Value, "login action");
        Equal("Admin", action.Element(XName.Get("Username", DLinkHnapStatus.HnapNamespace))?.Value, "login username");

        var getMode = XDocument.Parse(Encoding.UTF8.GetString(
            DLinkHnapStatus.BuildGetOperationModeEnvelope()));
        var modeBody = getMode.Root!.Elements(XName.Get("Body", DLinkHnapStatus.SoapNamespace)).Single();
        Equal(
            XName.Get("GetOperationMode", DLinkHnapStatus.HnapNamespace),
            modeBody.Elements().Single().Name,
            "GetOperationMode action name");
        True(
            Encoding.UTF8.GetString(DLinkHnapStatus.BuildGetOperationModeEnvelope())
                .Contains("</GetOperationMode>", StringComparison.Ordinal),
            "full GetOperationMode action element");
        return Task.CompletedTask;
    }

    private static Task TestNetworkAddressPolicyAsync()
    {
        var allowed = new[]
        {
            "10.0.0.0",
            "10.255.255.255",
            "172.16.0.0",
            "172.31.255.255",
            "192.168.0.0",
            "192.168.255.255"
        };
        foreach (var value in allowed)
        {
            True(NetworkAddressPolicy.IsAllowedPrivateIpv4(IPAddress.Parse(value)), $"RFC1918 allowed: {value}");
        }

        var rejected = new[]
        {
            "9.255.255.255",
            "11.0.0.0",
            "127.0.0.1",
            "169.254.1.1",
            "172.15.255.255",
            "172.32.0.0",
            "192.167.255.255",
            "192.169.0.0",
            "100.64.0.1",
            "8.8.8.8",
            "::1",
            "::ffff:192.168.1.1"
        };
        foreach (var value in rejected)
        {
            True(!NetworkAddressPolicy.IsAllowedPrivateIpv4(IPAddress.Parse(value)), $"address rejected: {value}");
        }

        True(!NetworkAddressPolicy.IsAllowedPrivateIpv4(null), "null address rejected");
        return Task.CompletedTask;
    }

    private static Task TestModelHintsAsync()
    {
        var noHint = DeviceDiscoveryCommand.IdentifyModelHint("ordinary page");
        Equal<string?>(null, noHint.Name, "no marker name");
        Equal("NO_HINT", noHint.Assessment, "no marker assessment");

        var dapHint = DeviceDiscoveryCommand.IdentifyModelHint("DAP-1325");
        Equal("D-Link DAP-1325", dapHint.Name, "DAP marker name");
        Equal("UNAUTHENTICATED_HEURISTIC_ONLY", dapHint.Assessment, "DAP marker assessment");

        var wreHint = DeviceDiscoveryCommand.IdentifyModelHint("WRE2206");
        Equal("ZyXEL WRE2206", wreHint.Name, "WRE marker name");
        Equal("UNAUTHENTICATED_HEURISTIC_ONLY", wreHint.Assessment, "WRE marker assessment");

        var ambiguous = DeviceDiscoveryCommand.IdentifyModelHint("DAP-1325 and WRE2206");
        Equal<string?>(null, ambiguous.Name, "ambiguous marker name");
        Equal("AMBIGUOUS_MARKERS", ambiguous.Assessment, "ambiguous marker assessment");

        var incidental = DeviceDiscoveryCommand.IdentifyModelHint("<!-- incidental DAP-1325 documentation comment -->");
        Equal("D-Link DAP-1325", incidental.Name, "incidental marker name");
        Equal("UNAUTHENTICATED_HEURISTIC_ONLY", incidental.Assessment, "incidental marker remains heuristic only");
        return Task.CompletedTask;
    }

    private static Task TestLoginResponseAsync()
    {
        var parsed = DLinkHnapStatus.ParseLoginResponse(ChallengeResponse.ToArray(), true);
        Equal("OK", parsed.Result, "login result");
        Equal("challenge-123", parsed.Challenge, "challenge");
        Equal("cookie value/123", parsed.Cookie, "cookie");
        Equal("public-key-456", parsed.PublicKey, "public key");

        ExpectDapFailure(() => DLinkHnapStatus.ParseLoginResponse(Xml(LoginXml("")), true));
        ExpectDapFailure(() => DLinkHnapStatus.ParseLoginResponse(Xml(LoginXml("FAILED")), false));
        ExpectDapFailure(() => DLinkHnapStatus.ParseLoginResponse(Xml(LoginXml("ERROR")), false));
        ExpectDapFailure(() => DLinkHnapStatus.ParseLoginResponse(Xml(LoginXml("OK", duplicateResult: true)), false));
        return Task.CompletedTask;
    }

    private static Task TestKnownModesAsync()
    {
        var ethernet = DLinkHnapStatus.ParseOperationModeResponse(ModeResponse("OK", "WirelessAp"));
        Equal("Ethernet", ethernet.DisplayMode, "WirelessAp mapping");
        var wifi = DLinkHnapStatus.ParseOperationModeResponse(ModeResponse("OK", "WirelessRepeaterExtender"));
        Equal("Wi-Fi", wifi.DisplayMode, "WirelessRepeaterExtender mapping");
        return Task.CompletedTask;
    }

    private static Task TestDtdRejectedAsync()
    {
        const string xml = """
            <!DOCTYPE soap:Envelope [<!ENTITY xxe "blocked">]>
            <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
              <soap:Body><GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><GetOperationModeResult>OK</GetOperationModeResult><OperationModeList><OperationModeInfo><CurrentOPMode>&xxe;</CurrentOPMode></OperationModeInfo></OperationModeList></GetOperationModeResponse></soap:Body>
            </soap:Envelope>
            """;
        return ExpectParseFailureAsync(xml, false);
    }

    private static Task TestWrongNamespaceRejectedAsync()
    {
        const string xml = """
            <soap:Envelope xmlns:soap="urn:wrong-soap">
              <soap:Body><GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><GetOperationModeResult>OK</GetOperationModeResult><OperationModeList><OperationModeInfo><CurrentOPMode>WirelessAp</CurrentOPMode></OperationModeInfo></OperationModeList></GetOperationModeResponse></soap:Body>
            </soap:Envelope>
            """;
        return ExpectParseFailureAsync(xml, false);
    }

    private static Task TestMissingModeRejectedAsync() => ExpectParseFailureAsync("""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body>
          <GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><GetOperationModeResult>OK</GetOperationModeResult><OperationModeList><OperationModeInfo /></OperationModeList></GetOperationModeResponse>
        </soap:Body></soap:Envelope>
        """, false);

    private static Task TestDuplicateModeRejectedAsync() => ExpectParseFailureAsync("""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body>
          <GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><GetOperationModeResult>OK</GetOperationModeResult><OperationModeList><OperationModeInfo><CurrentOPMode>WirelessAp</CurrentOPMode><CurrentOPMode>WirelessAp</CurrentOPMode></OperationModeInfo></OperationModeList></GetOperationModeResponse>
        </soap:Body></soap:Envelope>
        """, false);

    private static Task TestUnknownModeRejectedAsync() => ExpectParseFailureAsync(
        Encoding.UTF8.GetString(ModeResponse("OK", "FutureMode")),
        false);

    private static Task TestMissingResultRejectedAsync() => ExpectParseFailureAsync("""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body>
          <GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><OperationModeList><OperationModeInfo><CurrentOPMode>WirelessAp</CurrentOPMode></OperationModeInfo></OperationModeList></GetOperationModeResponse>
        </soap:Body></soap:Envelope>
        """, false);

    private static Task TestDuplicateResultRejectedAsync() => ExpectParseFailureAsync("""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body>
          <GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><GetOperationModeResult>OK</GetOperationModeResult><GetOperationModeResult>OK</GetOperationModeResult><OperationModeList><OperationModeInfo><CurrentOPMode>WirelessAp</CurrentOPMode></OperationModeInfo></OperationModeList></GetOperationModeResponse>
        </soap:Body></soap:Envelope>
        """, false);

    private static Task TestUnknownResultRejectedAsync() => ExpectParseFailureAsync(
        Encoding.UTF8.GetString(ModeResponse("MAYBE", "WirelessAp")),
        false);

    private static async Task TestStageOrderAsync()
    {
        using var transport = new FakeTransport(
            [ChallengeResponse.ToArray(), LoginResponse.ToArray(), ModeResponse("OK", "WirelessAp")]);
        var password = Encoding.UTF8.GetBytes("test-password");
        var result = await DLinkHnapStatus.ReadModeAsync(transport, password, CancellationToken.None);

        Equal("Ethernet", result.DisplayMode, "successful flow mode");
        Equal(3, transport.CallCount, "successful POST count");
        SequenceEqual(
            [DapHnapAction.Login, DapHnapAction.Login, DapHnapAction.GetOperationMode],
            transport.Actions,
            "stage order");
        True(transport.AuthenticationStates.SequenceEqual([false, true, true]), "authentication stage order");
        True(password.All(value => value == 0), "password buffer cleared");
    }

    private static async Task TestFailureStopsAsync(int failureCall)
    {
        using var transport = new FakeTransport(
            [ChallengeResponse.ToArray(), LoginResponse.ToArray(), ModeResponse("OK", "WirelessAp")],
            failureCall);
        var password = Encoding.UTF8.GetBytes("test-password");
        var exception = await ExpectDapFailureAsync(() =>
            DLinkHnapStatus.ReadModeAsync(transport, password, CancellationToken.None));
        Equal(failureCall, transport.CallCount, $"failure call count at stage {failureCall}");
        True(password.All(value => value == 0), "password buffer cleared after failure");
        var expectedStage = failureCall switch
        {
            1 => "Login challenge stage failed:",
            2 => "Login authentication stage failed:",
            3 => "GetOperationMode stage failed:",
            _ => throw new ArgumentOutOfRangeException(nameof(failureCall))
        };
        True(exception.Message.StartsWith(expectedStage, StringComparison.Ordinal), "nonsecret stage diagnostic");
        True(!exception.Message.Contains("challenge-123", StringComparison.Ordinal), "diagnostic omits challenge");
        True(!exception.Message.Contains("cookie value", StringComparison.Ordinal), "diagnostic omits cookie");
    }

    private static async Task TestCancellationStopsAsync(int cancelAfterCall)
    {
        using var cancellation = new CancellationTokenSource();
        using var transport = new FakeTransport(
            [ChallengeResponse.ToArray(), LoginResponse.ToArray(), ModeResponse("OK", "WirelessAp")],
            cancelAfterCall: cancelAfterCall,
            cancellationSource: cancellation);
        var password = Encoding.UTF8.GetBytes("test-password");

        await ExpectCancellationAsync(() =>
            DLinkHnapStatus.ReadModeAsync(transport, password, cancellation.Token));

        Equal(cancelAfterCall, transport.CallCount, $"no POST after cancellation at stage {cancelAfterCall}");
        True(password.All(value => value == 0), "password buffer cleared after cancellation");
    }

    private static Task ExpectParseFailureAsync(string xml, bool login)
    {
        ExpectDapFailure(() =>
        {
            if (login)
            {
                _ = DLinkHnapStatus.ParseLoginResponse(Xml(xml), true);
            }
            else
            {
                _ = DLinkHnapStatus.ParseOperationModeResponse(Xml(xml));
            }
        });
        return Task.CompletedTask;
    }

    private static void ExpectDapFailure(Action action)
    {
        try
        {
            action();
        }
        catch (DapStatusException)
        {
            return;
        }

        throw new InvalidOperationException("Expected DapStatusException.");
    }

    private static async Task<DapStatusException> ExpectDapFailureAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (DapStatusException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected DapStatusException.");
    }

    private static async Task ExpectCancellationAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new InvalidOperationException("Expected OperationCanceledException.");
    }

    private static string LoginXml(string result, bool duplicateResult = false) => $"""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body>
          <LoginResponse xmlns="http://purenetworks.com/HNAP1/"><LoginResult>{result}</LoginResult>{(duplicateResult ? "<LoginResult>OK</LoginResult>" : string.Empty)}<Challenge>c</Challenge><Cookie>u</Cookie><PublicKey>p</PublicKey></LoginResponse>
        </soap:Body></soap:Envelope>
        """;

    private static byte[] ModeResponse(string result, string mode) => Xml($"""
        <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body>
          <GetOperationModeResponse xmlns="http://purenetworks.com/HNAP1/"><GetOperationModeResult>{result}</GetOperationModeResult><OperationModeList><OperationModeInfo><CurrentOPMode>{mode}</CurrentOPMode></OperationModeInfo></OperationModeList></GetOperationModeResponse>
        </soap:Body></soap:Envelope>
        """);

    private static byte[] Xml(string value) => Encoding.UTF8.GetBytes(value);

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{label}: expected '{expected}', actual '{actual}'.");
        }
    }

    private static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string label)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException($"{label}: sequence differs.");
        }
    }

    private static void True(bool condition, string label)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{label}: condition was false.");
        }
    }

    private sealed class FakeTransport : IDapHnapTransport
    {
        private readonly Queue<byte[]> responses;
        private readonly int? failureCall;
        private readonly int? cancelAfterCall;
        private readonly CancellationTokenSource? cancellationSource;

        internal FakeTransport(
            IEnumerable<byte[]> responses,
            int? failureCall = null,
            int? cancelAfterCall = null,
            CancellationTokenSource? cancellationSource = null)
        {
            this.responses = new Queue<byte[]>(responses);
            this.failureCall = failureCall;
            this.cancelAfterCall = cancelAfterCall;
            this.cancellationSource = cancellationSource;
        }

        internal List<DapHnapAction> Actions { get; } = [];

        internal List<bool> AuthenticationStates { get; } = [];

        internal int CallCount => Actions.Count;

        public Task<byte[]> PostAsync(
            DapHnapAction action,
            byte[] envelope,
            byte[]? privateKeyAscii,
            string? sessionCookie,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Actions.Add(action);
            AuthenticationStates.Add(privateKeyAscii is not null && sessionCookie is not null);
            if (Actions.Count > 3)
            {
                throw new DapStatusException("Fake observed more than three POSTs.");
            }

            var body = Encoding.UTF8.GetString(envelope);
            if (Actions.Count == 1 && (!body.Contains("<Action>request</Action>", StringComparison.Ordinal) ||
                                       privateKeyAscii is not null || sessionCookie is not null))
            {
                throw new InvalidOperationException("Challenge stage contract differs.");
            }

            if (Actions.Count == 2 && (!body.Contains("<Action>login</Action>", StringComparison.Ordinal) ||
                                       privateKeyAscii is null || sessionCookie is null))
            {
                throw new InvalidOperationException("Login stage contract differs.");
            }

            if (Actions.Count == 3 && (action != DapHnapAction.GetOperationMode ||
                                       privateKeyAscii is null || sessionCookie is null))
            {
                throw new InvalidOperationException("GetOperationMode stage contract differs.");
            }

            if (failureCall == Actions.Count)
            {
                throw new DapStatusException("Simulated HTTP failure.");
            }

            if (responses.Count == 0)
            {
                throw new InvalidOperationException("No fake response remains.");
            }

            var response = responses.Dequeue();
            if (cancelAfterCall == Actions.Count)
            {
                cancellationSource?.Cancel();
            }

            return Task.FromResult(response);
        }

        public void Dispose()
        {
            while (responses.TryDequeue(out var response))
            {
                Array.Clear(response);
            }
        }
    }
}
