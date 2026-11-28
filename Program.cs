using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

internal static class Program
{
    private const int MaximumResponseBytes = 256 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    private static readonly DeviceProfile[] Devices =
    [
        new(
            "dap1325",
            "D-Link DAP-1325 Rev A",
            "admin",
            "(blank at factory defaults)",
            ["http://dlinkap.local/", "http://192.168.0.50/"],
            ["Ethernet uplink", "Wi-Fi uplink"],
            "The manual describes the current selection under Settings > Extender > Existing Network. Use 'status --model dap1325 --live' for an opt-in endpoint-reported read; this offline command does not access the device."),
        new(
            "wre2206",
            "ZyXEL WRE2206 V1.00",
            "admin",
            "1234",
            ["http://zyxelsetup/", "http://192.168.1.2/"],
            ["Universal Repeater (model-defined)"],
            "The model is described as a universal repeater. The current To AP Connection status requires an authenticated Status page, which this CLI slice does not parse.")
    ];

    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args.Any(IsHelp))
        {
            PrintUsage();
            return 0;
        }

        if (!TryParseOptions(args.Skip(1).ToArray(), out var options, out var parseError))
        {
            Console.Error.WriteLine($"Argument error: {parseError}");
            PrintUsage();
            return 2;
        }

        var command = args[0].ToLowerInvariant();
        if (options.ContainsKey("--live") && command != "status")
        {
            Console.Error.WriteLine("Argument error: --live is only valid with the status command.");
            return 2;
        }

        var modelOption = options.GetValueOrDefault("--model", "all");
        var selected = SelectDevices(modelOption);
        if (selected is null)
        {
            Console.Error.WriteLine($"Unknown model '{modelOption}'. Use dap1325, wre2206, or all.");
            return 2;
        }

        return command switch
        {
            "defaults" => ShowDefaults(selected, options.ContainsKey("--json")),
            "modes" => ShowModes(selected, options.ContainsKey("--json")),
            "status" when options.ContainsKey("--live") => await ShowLiveDapStatusAsync(modelOption, options),
            "status" => ShowModes(selected, options.ContainsKey("--json")),
            "discover" => await DiscoverAsync(selected, options, options.ContainsKey("--json")),
            "self-test-dap" => await DLinkHnapStatusOfflineTests.RunAsync(),
            _ => UnknownCommand(command)
        };
    }

    private static bool IsHelp(string value) => value is "-h" or "--help" or "help";

    private static int ShowDefaults(IReadOnlyList<DeviceProfile> selected, bool json)
    {
        var records = selected.Select(device => new
        {
            device = device.DisplayName,
            source = "Factory default from the supplied manual; current credentials are unknown.",
            username = device.DefaultUsername,
            password = device.DefaultPassword,
            warning = device.Id == "dap1325"
                ? "A blank password is only the factory default. The manual says first login can open a setup wizard that asks the owner to set a new password."
                : "1234 is only the factory default. The manual recommends changing it."
        }).ToArray();

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(records, JsonOptions));
            return 0;
        }

        foreach (var item in records)
        {
            Console.WriteLine(item.device);
            Console.WriteLine($"  Factory-default username: {item.username}");
            Console.WriteLine($"  Factory-default password: {item.password}");
            Console.WriteLine($"  Note: {item.warning}");
            Console.WriteLine("  Current credentials: unknown");
        }

        return 0;
    }

    private static int ShowModes(IReadOnlyList<DeviceProfile> selected, bool json)
    {
        var records = selected.Select(device => new
        {
            device = device.DisplayName,
            documented_modes = device.DocumentedModes,
            current_mode = "UNKNOWN",
            current_status = "UNAVAILABLE_IN_THIS_SLICE",
            note = device.ModeNote
        }).ToArray();

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(records, JsonOptions));
            return 0;
        }

        foreach (var item in records)
        {
            Console.WriteLine(item.device);
            Console.WriteLine($"  Documented mode(s): {string.Join(", ", item.documented_modes)}");
            Console.WriteLine($"  Current mode: {item.current_mode}");
            Console.WriteLine($"  Current status: {item.current_status}");
            Console.WriteLine($"  Note: {item.note}");
        }

        return 0;
    }

    private static async Task<int> ShowLiveDapStatusAsync(
        string modelOption,
        IReadOnlyDictionary<string, string> options)
    {
        if (!string.Equals(modelOption, "dap1325", StringComparison.OrdinalIgnoreCase) ||
            !options.ContainsKey("--model"))
        {
            Console.Error.WriteLine("Live status requires exactly: status --model dap1325 --live");
            return 2;
        }

        if (options.ContainsKey("--json"))
        {
            Console.Error.WriteLine("Live status does not support --json because confirmation and a hidden password prompt are required.");
            return 2;
        }

        if (options.ContainsKey("--target"))
        {
            Console.Error.WriteLine("Live DAP status uses only dlinkap.local; --target is not allowed.");
            return 2;
        }

        IPAddress address;
        try
        {
            address = await DLinkHnapStatus.ResolveTargetAsync(CancellationToken.None);
        }
        catch (DapStatusException exception)
        {
            Console.Error.WriteLine($"DAP live status stopped: {exception.Message}");
            return 1;
        }

        Console.WriteLine("D-Link DAP-1325 Rev A live status (read-only)");
        Console.WriteLine($"  Hostname: {DLinkHnapStatus.Hostname}");
        Console.WriteLine($"  Pinned IPv4: {address}");
        Console.WriteLine("  HTTP warning: no peer authentication; captured derived HMAC values permit offline password guessing; a LAN attacker can spoof the endpoint.");
        Console.WriteLine("  The result will be endpoint-reported, not proof of device authenticity.");
        Console.WriteLine("  CAPTCHA is not supported; any CAPTCHA requirement stops the flow.");
        Console.WriteLine("  Memory note: mutable password/derived buffers are cleared best-effort, but immutable managed strings used by XML/HTTP may remain until reclaimed.");
        Console.Write("Continue for this run only? Type Y and press Enter: ");
        var confirmation = Console.ReadLine();
        if (!string.Equals(confirmation, "Y", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Stopped before password entry or any HTTP POST.");
            return 1;
        }

        char[]? passwordChars = null;
        byte[]? passwordUtf8 = null;
        try
        {
            passwordChars = ReadHiddenPassword();
            passwordUtf8 = DLinkHnapStatus.EncodePassword(passwordChars);
            using IDapHnapTransport transport = new DapHnapHttpTransport(address);
            var result = await DLinkHnapStatus.ReadModeAsync(
                transport,
                passwordUtf8,
                CancellationToken.None);
            passwordUtf8 = null; // ReadModeAsync cleared the owned buffer.

            Console.WriteLine("D-Link DAP-1325 Rev A");
            Console.WriteLine($"  Current mode: {result.DisplayMode}");
            Console.WriteLine("  Current status: ENDPOINT_REPORTED");
            Console.WriteLine($"  Endpoint-reported CurrentOPMode: {result.RawMode}");
            Console.WriteLine("  Note: read from the pinned HTTP endpoint; device authenticity is not established.");
            return 0;
        }
        catch (DapStatusException exception)
        {
            Console.Error.WriteLine($"DAP live status stopped: {exception.Message}");
            return 1;
        }
        catch (InvalidOperationException)
        {
            Console.Error.WriteLine("DAP live status stopped: a hidden interactive console password could not be read.");
            return 1;
        }
        finally
        {
            if (passwordChars is not null)
            {
                Array.Clear(passwordChars);
            }

            if (passwordUtf8 is not null)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(passwordUtf8);
            }
        }
    }

    private static char[] ReadHiddenPassword()
    {
        if (Console.IsInputRedirected)
        {
            throw new InvalidOperationException("Redirected password input is not allowed.");
        }

        Console.Write("Administrator password (hidden): ");
        var buffer = new char[1024];
        var length = 0;
        try
        {
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return buffer.AsSpan(0, length).ToArray();
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    if (length > 0)
                    {
                        buffer[--length] = '\0';
                    }

                    continue;
                }

                if (key.Key == ConsoleKey.Escape)
                {
                    throw new InvalidOperationException("Password entry cancelled.");
                }

                if (!char.IsControl(key.KeyChar))
                {
                    if (length >= buffer.Length)
                    {
                        throw new InvalidOperationException("Password is too long.");
                    }

                    buffer[length++] = key.KeyChar;
                }
            }
        }
        finally
        {
            Array.Clear(buffer);
        }
    }

    private static async Task<int> DiscoverAsync(
        IReadOnlyList<DeviceProfile> selected,
        IReadOnlyDictionary<string, string> options,
        bool json)
    {
        if (options.ContainsKey("--target") && selected.Count != 1)
        {
            Console.Error.WriteLine("When --target is used, specify exactly one --model.");
            return 2;
        }

        var targets = options.TryGetValue("--target", out var exactTarget)
            ? [new DiscoveryTarget(selected[0], exactTarget)]
            : selected.SelectMany(device => device.DocumentedUrls.Select(url => new DiscoveryTarget(device, url))).ToList();

        var results = new List<ProbeResult>(targets.Count);
        foreach (var target in targets)
        {
            results.Add(await ProbeAsync(target));
        }

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(results, JsonOptions));
        }
        else
        {
            foreach (var result in results)
            {
                Console.WriteLine(result.Device);
                Console.WriteLine($"  URL: {result.Url}");
                Console.WriteLine($"  Resolved IPv4: {result.ResolvedAddress ?? "UNKNOWN"}");
                Console.WriteLine($"  Result: {result.Result}");
                Console.WriteLine($"  Identified model: {result.IdentifiedModel ?? "UNKNOWN"}");
                if (result.Note is not null)
                {
                    Console.WriteLine($"  Note: {result.Note}");
                }
            }
        }

        return 0;
    }

    private static async Task<ProbeResult> ProbeAsync(DiscoveryTarget target)
    {
        if (!TryParseTarget(target.Url, out var targetUri, out var parseError))
        {
            return new(target.Device.DisplayName, target.Url, null, "REJECTED", null, parseError);
        }

        var hostname = targetUri!.DnsSafeHost;
        IPAddress? address = null;
        if (IPAddress.TryParse(hostname, out var literalAddress))
        {
            address = literalAddress;
        }
        else
        {
            using var resolveTimeout = new CancellationTokenSource(RequestTimeout);
            try
            {
                var addresses = await Dns.GetHostAddressesAsync(hostname).WaitAsync(resolveTimeout.Token);
                var privateAddresses = addresses
                    .Where(IsAllowedPrivateIpv4)
                    .Distinct()
                    .ToArray();
                if (privateAddresses.Length != 1)
                {
                    return new(
                        target.Device.DisplayName,
                        target.Url,
                        null,
                        privateAddresses.Length == 0 ? "NO_PRIVATE_IPV4" : "AMBIGUOUS_IPV4",
                        null,
                        "The hostname must resolve once to exactly one RFC1918 IPv4 address.");
                }

                address = privateAddresses[0];
            }
            catch (OperationCanceledException)
            {
                return new(target.Device.DisplayName, target.Url, null, "DNS_TIMEOUT", null, "Name resolution exceeded the short timeout.");
            }
            catch (SocketException)
            {
                return new(target.Device.DisplayName, target.Url, null, "DNS_FAILED", null, "The documented hostname did not resolve.");
            }
        }

        if (!IsAllowedPrivateIpv4(address))
        {
            return new(target.Device.DisplayName, target.Url, address?.ToString(), "REJECTED", null, "Only RFC1918 IPv4 targets are allowed.");
        }

        var pinnedUri = new UriBuilder(targetUri)
        {
            Host = address!.ToString(),
            Path = "/",
            Query = string.Empty,
            Fragment = string.Empty
        }.Uri;

        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false
        };
        using var client = new HttpClient(handler) { Timeout = RequestTimeout };
        using var request = new HttpRequestMessage(HttpMethod.Get, pinnedUri);
        var hostHeader = targetUri.IsDefaultPort ? targetUri.DnsSafeHost : $"{targetUri.DnsSafeHost}:{targetUri.Port}";
        request.Headers.Host = hostHeader;
        using var requestTimeout = new CancellationTokenSource(RequestTimeout);

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token);
            var result = (int)response.StatusCode switch
            {
                >= 300 and < 400 => "REDIRECT_REFUSED",
                401 => "AUTH_REQUIRED",
                >= 200 and < 300 => "HTTP_OK",
                _ => $"HTTP_{(int)response.StatusCode}"
            };

            string? identifiedModel = null;
            if (response.IsSuccessStatusCode && IsHtml(response.Content.Headers.ContentType?.MediaType))
            {
                var (body, tooLarge) = await ReadBoundedAsync(response.Content, MaximumResponseBytes, requestTimeout.Token);
                if (tooLarge)
                {
                    return new(target.Device.DisplayName, target.Url, address.ToString(), "RESPONSE_TOO_LARGE", null, null);
                }

                if (body is not null)
                {
                    identifiedModel = IdentifyModel(body);
                }
            }

            return new(
                target.Device.DisplayName,
                target.Url,
                address.ToString(),
                result,
                identifiedModel,
                "Reachability only; this response does not authenticate the device or reveal its current mode.");
        }
        catch (OperationCanceledException)
        {
            return new(target.Device.DisplayName, target.Url, address.ToString(), "HTTP_TIMEOUT", null, "The request exceeded the short timeout.");
        }
        catch (HttpRequestException)
        {
            return new(target.Device.DisplayName, target.Url, address.ToString(), "HTTP_FAILED", null, "No safe HTTP response was obtained.");
        }
    }

    private static bool TryParseTarget(string value, out Uri? uri, out string error)
    {
        uri = null;
        error = "Provide one exact http:// URL with no path, query, fragment, or embedded credentials.";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed) ||
            !string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
            parsed.UserInfo.Length != 0 ||
            parsed.Query.Length != 0 ||
            parsed.Fragment.Length != 0 ||
            parsed.Port != 80 ||
            (parsed.AbsolutePath != "/" && parsed.AbsolutePath.Length != 0))
        {
            return false;
        }

        uri = parsed;
        error = string.Empty;
        return true;
    }

    private static bool IsAllowedPrivateIpv4(IPAddress? address)
    {
        if (address is null || address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 ||
               (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168);
    }

    private static bool IsHtml(string? contentType) =>
        contentType is not null && contentType.Equals("text/html", StringComparison.OrdinalIgnoreCase);

    private static async Task<(string? Body, bool TooLarge)> ReadBoundedAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long length && length > maximumBytes)
        {
            return (null, true);
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var remaining = maximumBytes + 1 - (int)buffer.Length;
            var count = await stream.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remaining)), cancellationToken);
            if (count == 0)
            {
                break;
            }

            if (buffer.Length + count > maximumBytes)
            {
                return (null, true);
            }

            buffer.Write(chunk, 0, count);
        }

        var encoding = content.Headers.ContentType?.CharSet is string charset
            ? TryGetEncoding(charset)
            : System.Text.Encoding.UTF8;
        return (encoding.GetString(buffer.ToArray()), false);
    }

    private static System.Text.Encoding TryGetEncoding(string charset)
    {
        try
        {
            return System.Text.Encoding.GetEncoding(charset.Trim('"', '\''));
        }
        catch (ArgumentException)
        {
            return System.Text.Encoding.UTF8;
        }
    }

    private static string? IdentifyModel(string body)
    {
        if (body.Contains("DAP-1325", StringComparison.OrdinalIgnoreCase))
        {
            return "D-Link DAP-1325";
        }

        if (body.Contains("WRE2206", StringComparison.OrdinalIgnoreCase))
        {
            return "ZyXEL WRE2206";
        }

        return null;
    }

    private static IReadOnlyList<DeviceProfile>? SelectDevices(string model) => model.ToLowerInvariant() switch
    {
        "all" => Devices,
        "dap1325" or "dap-1325" or "dlink" => [Devices[0]],
        "wre2206" or "zyxel" => [Devices[1]],
        _ => null
    };

    private static bool TryParseOptions(string[] args, out Dictionary<string, string> options, out string error)
    {
        options = new(StringComparer.OrdinalIgnoreCase);
        error = string.Empty;
        for (var index = 0; index < args.Length; index++)
        {
            var key = args[index];
            if (key is "--json" or "--live")
            {
                options[key] = "true";
                continue;
            }

            if (key is not "--model" and not "--target")
            {
                error = $"Unknown option '{key}'.";
                return false;
            }

            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Option '{key}' requires a value.";
                return false;
            }

            if (!options.TryAdd(key, args[++index]))
            {
                error = $"Option '{key}' was supplied more than once.";
                return false;
            }
        }

        return true;
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'.");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Wi-Fi Extender CLI (local, read-only)");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  wifi-extender-cli defaults [--model all|dap1325|wre2206] [--json]");
        Console.WriteLine("  wifi-extender-cli modes    [--model all|dap1325|wre2206] [--json]");
        Console.WriteLine("  wifi-extender-cli status   [--model all|dap1325|wre2206] [--json]");
        Console.WriteLine("  wifi-extender-cli status   --model dap1325 --live");
        Console.WriteLine("  wifi-extender-cli discover [--model all|dap1325|wre2206] [--target http://host-or-private-ip/] [--json]");
        Console.WriteLine();
        Console.WriteLine("Discovery probes only documented targets (or one exact target you provide) with unauthenticated GET /.");
        Console.WriteLine("It refuses redirects, non-HTTP targets, non-RFC1918 IPv4, and ambiguous host resolution.");
        Console.WriteLine("Without --live, current status remains UNKNOWN. DAP live status is opt-in and endpoint-reported over unauthenticated HTTP.");
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private sealed record DeviceProfile(
        string Id,
        string DisplayName,
        string DefaultUsername,
        string DefaultPassword,
        string[] DocumentedUrls,
        string[] DocumentedModes,
        string ModeNote);

    private sealed record DiscoveryTarget(DeviceProfile Device, string Url);

    private sealed record ProbeResult(
        string Device,
        string Url,
        string? ResolvedAddress,
        string Result,
        string? IdentifiedModel,
        string? Note);
}
