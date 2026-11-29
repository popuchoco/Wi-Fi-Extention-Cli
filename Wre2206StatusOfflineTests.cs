using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

internal static class Wre2206StatusOfflineTests
{
    private static readonly byte[] ValidFixture = Encoding.ASCII.GetBytes("""
        <html><script>
        var conn_sta = "1";
        var StaInfo={runtimeCode:"V1.00(AANK.4)C0",uptime:"12day:3h:4m:5s",ignored:"x"};
        var LANInfo={lan_ip:'192.168.1.2',lan_mask:'255.255.255.0',lan_mask_ap:'192.168.1.2'};
        </script></html>
        """);

    private static readonly byte[] RedactedLiveLanLayoutFixture = Encoding.ASCII.GetBytes("""
        <html><script>
        var conn_sta = "1";
        var StaInfo={runtimeCode:"V1.00(AANK.4)C0",uptime:"12day:3h:4m:5s",ignored:"x"};
        var LANInfo={
            lan_mac:'MAC_CANARY',
            lan_ip:'192.168.1.2',
            lan_mask:'255.255.255.0',
            lan_mask_ap:'192.168.1.2'
        };
        </script></html>
        """);

    internal static async Task<int> RunAsync()
    {
        var tests = new (string Name, Func<Task> Run)[]
        {
            ("valid result, one GET, fixed URI Host and Basic auth", TestValidHttpFlowAsync),
            ("blank and colon usernames stop before HTTP and clear buffers", TestUsernameRejectionsAsync),
            ("HTTP errors stop before body read without retry", TestHttpErrorsStopAsync),
            ("DNS private IPv4 accepted", TestPrivateDnsAsync),
            ("DNS public loopback multiple mixed and IPv6-only rejected", TestDnsRejectionsAsync),
            ("production connection mapping uses pinned endpoint", TestPinnedEndpointMappingAsync),
            ("parser accepts only explicit LAN field boundary whitespace", TestLanFieldBoundaryWhitespaceAsync),
            ("parser rejects missing duplicate and drifted assignments", TestAssignmentFailuresAsync),
            ("parser rejects overlong and invalid field grammar", TestGrammarFailuresAsync),
            ("parser rejects bad IPv4 and noncontiguous mask", TestNetworkFieldFailuresAsync),
            ("parser rejects invalid connection value", TestConnectionFailureAsync),
            ("sensitive page canaries never enter result or errors", TestCanaryExclusionAsync),
            ("response size cap enforced", TestResponseSizeCapAsync)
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
                Console.Error.WriteLine($"FAIL {test.Name}: {SanitizeTestFailure(exception.Message)}");
            }
        }

        Console.WriteLine($"Offline WRE tests: {tests.Length - failures} passed, {failures} failed.");
        return failures == 0 ? 0 : 1;
    }

    private static async Task TestValidHttpFlowAsync()
    {
        var content = new TrackingContent(ValidFixture, includeLength: true);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("text/html; charset=iso-8859-1");
        using var handler = new RecordingHandler(
            HttpStatusCode.OK,
            content,
            expectedUsername: "operator-canary"u8.ToArray(),
            expectedPassword: "test-password"u8.ToArray());
        using var transport = new Wre2206HttpTransport(IPAddress.Parse("192.168.1.2"), handler);
        var usernameChars = "operator-canary".ToCharArray();
        var passwordChars = "test-password".ToCharArray();
        var username = Wre2206Status.EncodeUsername(usernameChars);
        var password = Wre2206Status.EncodePassword(passwordChars);
        True(usernameChars.All(value => value == '\0'), "username character buffer cleared after encoding");
        True(passwordChars.All(value => value == '\0'), "password character buffer cleared after encoding");
        var result = await Wre2206Status.ReadStatusAsync(
            transport,
            username,
            password,
            CancellationToken.None);

        Equal(1, handler.SendCount, "one GET");
        Equal(HttpMethod.Get, handler.Method, "HTTP method");
        Equal(Wre2206Status.Endpoint, handler.RequestUri, "request URI");
        Equal(Wre2206Status.Hostname, handler.HostHeader, "Host header");
        True(handler.AuthorizationValidated, "preemptive Basic authentication");
        True(username.All(value => value == 0), "username UTF-8 buffer cleared");
        True(password.All(value => value == 0), "password buffer cleared");
        Equal("V1.00(AANK.4)C0", result.Firmware, "firmware");
        Equal("12day:3h:4m:5s", result.Uptime, "uptime");
        Equal("192.168.1.2", result.LanIpv4, "LAN IPv4");
        Equal("255.255.255.0", result.LanMask, "LAN mask");
        Equal("CONNECTED", result.UpstreamConnection, "connection state");

        var secondUsername = Encoding.UTF8.GetBytes("operator-canary");
        var secondPassword = Encoding.UTF8.GetBytes("test-password");
        await ExpectWreFailureAsync(() => transport.GetHomeAsync(
            secondUsername,
            secondPassword,
            CancellationToken.None));
        Equal(1, handler.SendCount, "second send blocked");
        True(secondUsername.All(value => value == 0), "second username buffer cleared");
        True(secondPassword.All(value => value == 0), "second password buffer cleared");
    }

    private static async Task TestUsernameRejectionsAsync()
    {
        foreach (var invalidChars in new[]
                 {
                     Array.Empty<char>(),
                     "operator:canary".ToCharArray()
                 })
        {
            var content = new TrackingContent(ValidFixture, includeLength: true);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            using var handler = new RecordingHandler(
                HttpStatusCode.OK,
                content,
                "unused-user"u8.ToArray(),
                "unused-password"u8.ToArray());
            using var transport = new Wre2206HttpTransport(IPAddress.Parse("192.168.1.2"), handler);

            ExpectWreFailure(() => Wre2206Status.EncodeUsername(invalidChars));
            Equal(0, handler.SendCount, "invalid prompted username sends no request");
            True(invalidChars.All(value => value == '\0'), "invalid username character buffer cleared");
        }

        foreach (var invalidUsername in new[]
                 {
                     Array.Empty<byte>(),
                     "operator:canary"u8.ToArray()
                 })
        {
            var content = new TrackingContent(ValidFixture, includeLength: true);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            using var handler = new RecordingHandler(
                HttpStatusCode.OK,
                content,
                "unused-user"u8.ToArray(),
                "unused-password"u8.ToArray());
            using var transport = new Wre2206HttpTransport(IPAddress.Parse("192.168.1.2"), handler);
            var password = "not-sent"u8.ToArray();

            await ExpectWreFailureAsync(() => Wre2206Status.ReadStatusAsync(
                transport,
                invalidUsername,
                password,
                CancellationToken.None));
            Equal(0, handler.SendCount, "invalid encoded username sends no request");
            True(invalidUsername.All(value => value == 0), "invalid username UTF-8 buffer cleared");
            True(password.All(value => value == 0), "password buffer cleared after username rejection");
        }
    }

    private static async Task TestHttpErrorsStopAsync()
    {
        foreach (var status in new[]
                 {
                     HttpStatusCode.Unauthorized,
                     HttpStatusCode.Redirect,
                     HttpStatusCode.InternalServerError
                 })
        {
            var content = new TrackingContent(
                Encoding.ASCII.GetBytes("var conn_sta = \"1\"; SECRET_RESPONSE_BODY"),
                includeLength: true);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            using var handler = new RecordingHandler(
                status,
                content,
                expectedUsername: "operator-canary"u8.ToArray(),
                expectedPassword: "p"u8.ToArray());
            using var transport = new Wre2206HttpTransport(IPAddress.Parse("192.168.1.2"), handler);
            var username = "operator-canary"u8.ToArray();
            var password = new byte[] { (byte)'p' };
            var exception = await ExpectWreFailureAsync(() =>
                Wre2206Status.ReadStatusAsync(transport, username, password, CancellationToken.None));
            Equal(1, handler.SendCount, $"single send for {(int)status}");
            Equal(0, content.SerializeCount, $"body not read for {(int)status}");
            True(!exception.Message.Contains("SECRET_RESPONSE_BODY", StringComparison.Ordinal), "body absent from error");
            True(username.All(value => value == 0), "username cleared after HTTP error");
            True(password.All(value => value == 0), "password cleared after HTTP error");
        }

        var wrongType = new TrackingContent(ValidFixture, includeLength: true);
        wrongType.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var wrongTypeHandler = new RecordingHandler(
            HttpStatusCode.OK,
            wrongType,
            "operator-canary"u8.ToArray(),
            "p"u8.ToArray());
        using var wrongTypeTransport = new Wre2206HttpTransport(
            IPAddress.Parse("192.168.1.2"),
            wrongTypeHandler);
        await ExpectWreFailureAsync(() => Wre2206Status.ReadStatusAsync(
            wrongTypeTransport,
            "operator-canary"u8.ToArray(),
            new byte[] { (byte)'p' },
            CancellationToken.None));
        Equal(0, wrongType.SerializeCount, "wrong content type body not read");
    }

    private static async Task TestPrivateDnsAsync()
    {
        var result = await Wre2206Status.ResolveTargetAsync(
            (hostname, _) =>
            {
                Equal(Wre2206Status.Hostname, hostname, "fixed DNS hostname");
                return Task.FromResult(new[]
                {
                    IPAddress.Parse("192.168.1.2"),
                    IPAddress.Parse("192.168.1.2")
                });
            },
            CancellationToken.None);
        Equal(IPAddress.Parse("192.168.1.2"), result, "deduplicated private address");
    }

    private static async Task TestDnsRejectionsAsync()
    {
        var cases = new[]
        {
            new[] { IPAddress.Parse("8.8.8.8") },
            new[] { IPAddress.Parse("127.0.0.1") },
            new[] { IPAddress.Parse("192.168.1.2"), IPAddress.Parse("192.168.1.3") },
            new[] { IPAddress.Parse("192.168.1.2"), IPAddress.Parse("8.8.8.8") },
            new[] { IPAddress.Parse("::1"), IPAddress.Parse("fd00::1") }
        };

        foreach (var addresses in cases)
        {
            await ExpectWreFailureAsync(() => Wre2206Status.ResolveTargetAsync(
                (_, _) => Task.FromResult(addresses),
                CancellationToken.None));
        }
    }

    private static Task TestPinnedEndpointMappingAsync()
    {
        var pinned = IPAddress.Parse("192.168.1.2");
        var mapped = Wre2206HttpTransport.MapPinnedEndpoint(
            new DnsEndPoint(Wre2206Status.Hostname, 80),
            pinned);
        Equal(new IPEndPoint(pinned, 80), mapped, "mapped pinned endpoint");
        ExpectWreFailure(() => Wre2206HttpTransport.MapPinnedEndpoint(
            new DnsEndPoint("attacker.invalid", 80),
            pinned));
        ExpectWreFailure(() => Wre2206HttpTransport.MapPinnedEndpoint(
            new DnsEndPoint(Wre2206Status.Hostname, 8080),
            pinned));
        return Task.CompletedTask;
    }

    private static Task TestAssignmentFailuresAsync()
    {
        ExpectParseFailure(Replace("var conn_sta = \"1\";", string.Empty));
        ExpectParseFailure(Append("var conn_sta = \"0\";"));
        ExpectParseFailure(Replace("var StaInfo={", "var StaInfo ={"));
        ExpectParseFailure(Append("var StaInfo={runtimeCode:\"X\",uptime:\"1day:1h:1m:1s\"};"));
        ExpectParseFailure(Replace("runtimeCode:\"V1.00(AANK.4)C0\"", "runtimeCode :\"V1.00(AANK.4)C0\""));
        ExpectParseFailure(Replace("uptime:\"12day:3h:4m:5s\"", ""));
        ExpectParseFailure(Replace("var LANInfo={", "var LANInfo ={"));
        ExpectParseFailure(Append("var LANInfo={lan_ip:'192.168.1.2',lan_mask:'255.255.255.0'};"));
        ExpectParseFailure(Replace("lan_mask:'255.255.255.0'", "lan_mask : '255.255.255.0'"));
        return Task.CompletedTask;
    }

    private static Task TestLanFieldBoundaryWhitespaceAsync()
    {
        var positiveFixtures = new[]
        {
            RedactedLiveLanLayoutFixture,
            BuildLanWhitespaceFixture("\n  ", "\n\t"),
            BuildLanWhitespaceFixture("\r\n  ", "\r\n\t"),
            BuildLanWhitespaceFixture("\t", "\t"),
            BuildLanWhitespaceFixture(" ", " "),
            Replace(
                "lan_ip:'192.168.1.2',lan_mask",
                "lan_ip:'192.168.1.2' \t\r\n, \t\r\nlan_mask"),
            Replace("ignored:\"x\"", "ignored:\"https://example.invalid/*literal*/\"")
        };
        foreach (var fixture in positiveFixtures)
        {
            var result = Wre2206Status.ParseHomePage(fixture);
            Equal("192.168.1.2", result.LanIpv4, "LAN IPv4 with allowed boundary whitespace");
            Equal("255.255.255.0", result.LanMask, "LAN mask with allowed boundary whitespace");
        }

        var boundaryFailures = new[]
        {
            Replace("var LANInfo={lan_ip", "var LANInfo={,lan_ip"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',,lan_mask"),
            Replace(
                "lan_ip:'192.168.1.2',lan_mask:'255.255.255.0'",
                "lan_ip:'192.168.1.2'/*comment,lan_mask:'255.255.255.0',*/"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2'/*comment*/,lan_mask"),
            Replace(
                "lan_ip:'192.168.1.2',lan_mask:'255.255.255.0'",
                "/*lan_mac:'MAC_CANARY',lan_ip:'192.168.1.2',lan_mask:'255.255.255.0'*/"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2'\n  lan_mask"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',/*comment*/\n  lan_mask"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',identifier\n  lan_mask"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',\0lan_mask"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',\vlan_mask"),
            Replace("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',\u001flan_mask"),
            ReplaceUtf8("lan_ip:'192.168.1.2',lan_mask", "lan_ip:'192.168.1.2',\u00a0lan_mask")
        };
        foreach (var fixture in boundaryFailures)
        {
            ExpectParseFailure(fixture);
        }

        ExpectParseFailure(Replace("lan_mask:'255.255.255.0'", "lan_mask :'255.255.255.0'"));
        ExpectParseFailure(Replace(
            "lan_mask:'255.255.255.0'",
            "lan_mask:'255.255.255.0',lan_mask:'255.255.255.0'"));
        ExpectParseFailure(Replace("lan_mask:'255.255.255.0'", "lan_mask:\"255.255.255.0\""));
        ExpectParseFailure(Replace(
            "lan_mask:'255.255.255.0'",
            "lan_mask:'255.255.255.0'trailing"));
        ExpectParseFailure(Replace("lan_ip:'192.168.1.2'", "lan_ip:'999.1.1.1'"));
        ExpectParseFailure(Replace("lan_mask:'255.255.255.0'", "lan_mask:'255.0.255.0'"));
        return Task.CompletedTask;
    }

    private static Task TestGrammarFailuresAsync()
    {
        ExpectParseFailure(Replace("V1.00(AANK.4)C0", new string('A', 33)));
        ExpectParseFailure(Replace("V1.00(AANK.4)C0", "V1.00 bad"));
        ExpectParseFailure(Replace(
            "runtimeCode:\"V1.00(AANK.4)C0\"",
            "runtimeCode:\"V1.00(AANK.4)C0\"trailing"));
        ExpectParseFailure(Replace("12day:3h:4m:5s", "12345day:3h:4m:5s"));
        ExpectParseFailure(Replace("12day:3h:4m:5s", "12days:3h:4m:5s"));
        ExpectParseFailure(Replace("12day:3h:4m:5s", "12day:333h:4m:5s"));
        return Task.CompletedTask;
    }

    private static Task TestNetworkFieldFailuresAsync()
    {
        ExpectParseFailure(Replace("lan_ip:'192.168.1.2'", "lan_ip:'999.1.1.1'"));
        ExpectParseFailure(Replace("lan_ip:'192.168.1.2'", "lan_ip:'192.168.1'"));
        ExpectParseFailure(Replace("lan_ip:'192.168.1.2'", "lan_ip:'192.168.001.2'"));
        ExpectParseFailure(Replace("lan_mask:'255.255.255.0'", "lan_mask:'255.0.255.0'"));
        ExpectParseFailure(Replace("lan_mask:'255.255.255.0'", "lan_mask:'255.255.255.999'"));
        ExpectParseFailure(Replace(
            "lan_mask:'255.255.255.0'",
            "lan_mask:'255.255.255.0'trailing"));
        return Task.CompletedTask;
    }

    private static Task TestConnectionFailureAsync()
    {
        ExpectParseFailure(Replace("var conn_sta = \"1\";", "var conn_sta = \"2\";"));
        ExpectParseFailure(Replace("var conn_sta = \"1\";", "var conn_sta=\"1\";"));
        return Task.CompletedTask;
    }

    private static Task TestCanaryExclusionAsync()
    {
        const string ssidCanary = "CANARY_SSID_DO_NOT_OUTPUT";
        const string macCanary = "CANARY_MAC_DO_NOT_OUTPUT";
        const string rssiCanary = "CANARY_RSSI_DO_NOT_OUTPUT";
        const string keyCanary = "CANARY_KEY_DO_NOT_OUTPUT";
        var fixture = Append($"var WLANInfo={{ssid:'{ssidCanary}',mac:'{macCanary}',rssi:'{rssiCanary}',key:'{keyCanary}'}};");
        var result = Wre2206Status.ParseHomePage(fixture);
        var resultText = result.ToString();
        foreach (var canary in new[] { ssidCanary, macCanary, rssiCanary, keyCanary })
        {
            True(!resultText.Contains(canary, StringComparison.Ordinal), "canary absent from result");
        }

        var invalid = Encoding.ASCII.GetBytes($"{ssidCanary}{macCanary}{rssiCanary}{keyCanary}");
        var exception = CaptureParseFailure(invalid);
        foreach (var canary in new[] { ssidCanary, macCanary, rssiCanary, keyCanary })
        {
            True(!exception.Message.Contains(canary, StringComparison.Ordinal), "canary absent from exception");
        }

        return Task.CompletedTask;
    }

    private static async Task TestResponseSizeCapAsync()
    {
        var oversized = new byte[Wre2206Status.MaximumResponseBytes + 1];
        Array.Fill(oversized, (byte)'x');
        var content = new TrackingContent(oversized, includeLength: false);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        using var handler = new RecordingHandler(
            HttpStatusCode.OK,
            content,
            "operator-canary"u8.ToArray(),
            "p"u8.ToArray());
        using var transport = new Wre2206HttpTransport(IPAddress.Parse("192.168.1.2"), handler);
        var exception = await ExpectWreFailureAsync(() => Wre2206Status.ReadStatusAsync(
            transport,
            "operator-canary"u8.ToArray(),
            new byte[] { (byte)'p' },
            CancellationToken.None));
        True(exception.Message.Contains("size limit", StringComparison.Ordinal), "generic size-limit error");
        Equal(1, handler.SendCount, "oversized response uses one GET");
        Array.Clear(oversized);
    }

    private static byte[] Replace(string oldValue, string newValue) =>
        Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(ValidFixture).Replace(
            oldValue,
            newValue,
            StringComparison.Ordinal));

    private static byte[] ReplaceUtf8(string oldValue, string newValue) =>
        Encoding.UTF8.GetBytes(Encoding.ASCII.GetString(ValidFixture).Replace(
            oldValue,
            newValue,
            StringComparison.Ordinal));

    private static byte[] BuildLanWhitespaceFixture(string objectWhitespace, string fieldWhitespace) =>
        Replace(
            "var LANInfo={lan_ip:'192.168.1.2',lan_mask",
            $"var LANInfo={{{objectWhitespace}lan_ip:'192.168.1.2',{fieldWhitespace}lan_mask");

    private static byte[] Append(string value) =>
        [.. ValidFixture, .. Encoding.ASCII.GetBytes(value)];

    private static void ExpectParseFailure(byte[] fixture) => _ = CaptureParseFailure(fixture);

    private static WreStatusException CaptureParseFailure(byte[] fixture)
    {
        try
        {
            _ = Wre2206Status.ParseHomePage(fixture);
        }
        catch (WreStatusException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected WreStatusException.");
    }

    private static void ExpectWreFailure(Action action)
    {
        try
        {
            action();
        }
        catch (WreStatusException)
        {
            return;
        }

        throw new InvalidOperationException("Expected WreStatusException.");
    }

    private static async Task<WreStatusException> ExpectWreFailureAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (WreStatusException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected WreStatusException.");
    }

    private static string SanitizeTestFailure(string message)
    {
        foreach (var marker in new[] { "CANARY_", "SECRET_RESPONSE_BODY" })
        {
            if (message.Contains(marker, StringComparison.Ordinal))
            {
                return "test assertion failed without printing sensitive fixture data";
            }
        }

        return message;
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{label}: values differ.");
        }
    }

    private static void True(bool condition, string label)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{label}: condition was false.");
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode statusCode;
        private readonly HttpContent content;
        private readonly byte[] expectedUsername;
        private readonly byte[] expectedPassword;

        internal RecordingHandler(
            HttpStatusCode statusCode,
            HttpContent content,
            byte[] expectedUsername,
            byte[] expectedPassword)
        {
            this.statusCode = statusCode;
            this.content = content;
            this.expectedUsername = expectedUsername;
            this.expectedPassword = expectedPassword;
        }

        internal int SendCount { get; private set; }

        internal HttpMethod? Method { get; private set; }

        internal Uri? RequestUri { get; private set; }

        internal string? HostHeader { get; private set; }

        internal bool AuthorizationValidated { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SendCount++;
            Method = request.Method;
            RequestUri = request.RequestUri;
            HostHeader = request.Headers.Host;

            var parameter = request.Headers.Authorization?.Parameter;
            byte[]? decoded = null;
            try
            {
                if (!string.Equals(request.Headers.Authorization?.Scheme, "Basic", StringComparison.Ordinal) ||
                    parameter is null)
                {
                    throw new InvalidOperationException("Basic authorization header missing.");
                }

                decoded = Convert.FromBase64String(parameter);
                AuthorizationValidated = decoded.Length ==
                                             expectedUsername.Length + 1 + expectedPassword.Length &&
                                         decoded.AsSpan(0, expectedUsername.Length).SequenceEqual(expectedUsername) &&
                                         decoded[expectedUsername.Length] == (byte)':' &&
                                         decoded.AsSpan(expectedUsername.Length + 1).SequenceEqual(expectedPassword);
                if (!AuthorizationValidated)
                {
                    throw new InvalidOperationException("Basic authorization bytes differ.");
                }
            }
            finally
            {
                if (decoded is not null)
                {
                    Array.Clear(decoded);
                }
            }

            return Task.FromResult(new HttpResponseMessage(statusCode) { Content = content });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Array.Clear(expectedUsername);
                Array.Clear(expectedPassword);
            }

            base.Dispose(disposing);
        }
    }

    private sealed class TrackingContent : HttpContent
    {
        private readonly byte[] bytes;
        private readonly bool includeLength;

        internal TrackingContent(byte[] bytes, bool includeLength)
        {
            this.bytes = bytes;
            this.includeLength = includeLength;
        }

        internal int SerializeCount { get; private set; }

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context)
        {
            SerializeCount++;
            await stream.WriteAsync(bytes);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = bytes.Length;
            return includeLength;
        }
    }
}
