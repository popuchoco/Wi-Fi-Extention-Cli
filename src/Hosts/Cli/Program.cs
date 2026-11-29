using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using WiFiExtender.Core;
using WiFiExtender.Gateway.Simulation;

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
            "Use 'status --model wre2206 --live' for an opt-in endpoint-reported read. Current mode remains UNKNOWN because sysOPMode=2 is hard-coded UI metadata, not live mode evidence.")
    ];

    public static async Task<int> Main(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("--self-test-wre", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine("Argument error: --self-test-wre does not accept other options.");
                return 2;
            }

            return await Wre2206StatusOfflineTests.RunAsync();
        }

        if (args.Length > 0 && args[0].Equals("--self-test-dap", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine("Argument error: --self-test-dap does not accept other options.");
                return 2;
            }

            return await DLinkHnapStatusOfflineTests.RunAsync();
        }

        if (args.Length > 0 && args[0].Equals("--self-test-gateway", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine("Argument error: --self-test-gateway does not accept other options.");
                return 2;
            }

            return await GatewaySimulationOfflineTests.RunAsync();
        }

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

        if (options.ContainsKey("--scenario") && command != "simulate-gateway")
        {
            Console.Error.WriteLine("Argument error: --scenario is only valid with simulate-gateway.");
            return 2;
        }

        if (command == "simulate-gateway" &&
            (options.ContainsKey("--target") || options.ContainsKey("--model")))
        {
            Console.Error.WriteLine("Argument error: simulate-gateway uses only in-memory fixtures; --target and --model are not accepted.");
            return 2;
        }

        var modelOption = options.GetValueOrDefault("--model", "all");
        var selected = SelectDevices(modelOption);
        if (selected is null)
        {
            Console.Error.WriteLine($"Unknown model '{modelOption}'. Use dap1325, wre2206, or all.");
            return 2;
        }

        using var commandCancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            commandCancellation.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;
        try
        {
            return command switch
            {
                "defaults" => ShowDefaults(selected, options.ContainsKey("--json")),
                "modes" => ShowModes(selected, options.ContainsKey("--json")),
                "status" when options.ContainsKey("--live") => await ShowLiveStatusAsync(
                    modelOption,
                    options,
                    commandCancellation.Token),
                "status" => ShowModes(selected, options.ContainsKey("--json")),
                "discover" => await DiscoverAsync(
                    selected,
                    options,
                    options.ContainsKey("--json"),
                    commandCancellation.Token),
                "simulate-gateway" => await ShowSimulatedGatewayAsync(
                    options.GetValueOrDefault("--scenario", "healthy"),
                    options.ContainsKey("--json"),
                    commandCancellation.Token),
                _ => UnknownCommand(command)
            };
        }
        catch (OperationCanceledException) when (commandCancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine(
                "Cancelled. An HTTP request that had already started may have reached the endpoint; no request is retried.");
            return 130;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static bool IsHelp(string value) => value is "-h" or "--help" or "help";

    private static async Task<int> ShowSimulatedGatewayAsync(
        string scenario,
        bool json,
        CancellationToken cancellationToken)
    {
        GatewaySnapshot snapshot;
        try
        {
            var service = new GatewayStatusService(new GatewaySimulation(scenario));
            snapshot = await service.GetTopologyAsync(cancellationToken);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }

        var observations = snapshot.Devices.Select(device =>
        {
            var fields = new List<object>();
            if (device.EndpointMode is not null)
            {
                fields.Add(new
                {
                    name = "endpointMode",
                    value = device.EndpointMode,
                    reportedByEndpoint = false
                });
            }

            if (device.LanIpv4 is not null)
            {
                fields.Add(new
                {
                    name = "lanIpv4",
                    value = device.LanIpv4,
                    reportedByEndpoint = false
                });
            }

            if (device.LanMask is not null)
            {
                fields.Add(new
                {
                    name = "lanMask",
                    value = device.LanMask,
                    reportedByEndpoint = false
                });
            }

            return new
            {
                schemaVersion = "1.0.0",
                observationId = Guid.NewGuid().ToString("D"),
                observedAt = snapshot.ObservedAt,
                device = new
                {
                    deviceId = device.DeviceId,
                    manufacturer = device.Manufacturer,
                    model = device.Model,
                    hardwareRevision = device.HardwareRevision,
                    firmware = device.Firmware
                },
                status = new
                {
                    overall = device.Overall,
                    currentMode = device.CurrentMode,
                    upstreamConnection = device.UpstreamConnection,
                    uptimeSeconds = device.UptimeSeconds,
                    freshness = device.Freshness
                },
                topology = new
                {
                    siteId = snapshot.SiteId,
                    upstreamDeviceId = snapshot.GatewayId,
                    relationshipTrust = "SIMULATION"
                },
                evidence = new
                {
                    source = "SIMULATION",
                    trustLevel = "SIMULATED",
                    transport = "OFFLINE",
                    limitations = new[]
                    {
                        "Generated in memory for offline testing; no physical gateway or extender was queried."
                    }
                },
                fields
            };
        }).ToArray();

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(observations, JsonOptions));
            return 0;
        }

        Console.WriteLine($"Simulated gateway: {snapshot.GatewayId}");
        Console.WriteLine($"Scenario: {snapshot.Scenario.ToUpperInvariant()} (offline; no network calls)");
        Console.WriteLine($"Observed at: {snapshot.ObservedAt:O}");
        foreach (var device in snapshot.Devices)
        {
            Console.WriteLine($"  {device.DeviceId} — {device.Manufacturer} {device.Model}");
            Console.WriteLine($"    Mode: {device.CurrentMode}; upstream: {device.UpstreamConnection}; freshness: {device.Freshness}");
        }

        Console.WriteLine("All values are synthetic and do not represent live equipment telemetry.");
        return 0;
    }

    private static Task<int> ShowLiveStatusAsync(
        string modelOption,
        IReadOnlyDictionary<string, string> options,
        CancellationToken cancellationToken) =>
        modelOption.ToLowerInvariant() switch
        {
            "dap1325" or "dap-1325" or "dlink" => ShowLiveDapStatusAsync(
                modelOption,
                options,
                cancellationToken),
            "wre2206" or "zyxel" => ShowLiveWreStatusAsync(
                modelOption,
                options,
                cancellationToken),
            _ => Task.FromResult(LiveStatusModelError())
        };

    private static int LiveStatusModelError()
    {
        Console.Error.WriteLine("Live status requires --model dap1325 or --model wre2206.");
        return 2;
    }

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
        IReadOnlyDictionary<string, string> options,
        CancellationToken cancellationToken)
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
            address = await DLinkHnapStatus.ResolveTargetAsync(cancellationToken);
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
        Console.WriteLine("  Memory warning: mutable password/derived buffers are cleared best-effort only; immutable strings may remain, and process/crash dumps, debuggers, profilers, or diagnostic tracing can capture password or derived authentication material.");
        Console.WriteLine("  Do not run a live read on an untrusted/shared machine or collect dumps/diagnostics during it.");

        char[]? confirmationChars = null;
        char[]? passwordChars = null;
        byte[]? passwordUtf8 = null;
        try
        {
            confirmationChars = await ReadConsoleCharsAsync(
                "Continue for this run only? Type Y and press Enter: ",
                hidden: false,
                maximumLength: 1,
                cancellationToken);
            var confirmed = confirmationChars.Length == 1 &&
                            (confirmationChars[0] == 'Y' || confirmationChars[0] == 'y');
            if (!confirmed)
            {
                Console.WriteLine("Stopped before password entry or any HTTP POST.");
                return 1;
            }

            Array.Clear(confirmationChars);
            confirmationChars = null;
            passwordChars = await ReadConsoleCharsAsync(
                "Administrator password (hidden): ",
                hidden: true,
                maximumLength: 1024,
                cancellationToken);
            passwordUtf8 = DLinkHnapStatus.EncodePassword(passwordChars);
            using IDapHnapTransport transport = new DapHnapHttpTransport(address);
            var result = await DLinkHnapStatus.ReadModeAsync(
                transport,
                passwordUtf8,
                cancellationToken);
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
            Console.Error.WriteLine("DAP live status stopped: interactive console input was unavailable, cancelled, or too long.");
            return 1;
        }
        finally
        {
            if (confirmationChars is not null)
            {
                Array.Clear(confirmationChars);
            }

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

    private static async Task<int> ShowLiveWreStatusAsync(
        string modelOption,
        IReadOnlyDictionary<string, string> options,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(modelOption, "wre2206", StringComparison.OrdinalIgnoreCase) ||
            !options.ContainsKey("--model"))
        {
            Console.Error.WriteLine("Live WRE status requires exactly: status --model wre2206 --live");
            return 2;
        }

        if (options.ContainsKey("--json"))
        {
            Console.Error.WriteLine("Live status does not support --json because confirmation and interactive username/password prompts are required.");
            return 2;
        }

        if (options.ContainsKey("--target"))
        {
            Console.Error.WriteLine("Live WRE status uses only zyxelsetup; --target is not allowed.");
            return 2;
        }

        IPAddress address;
        try
        {
            address = await Wre2206Status.ResolveTargetAsync(cancellationToken);
        }
        catch (WreStatusException exception)
        {
            Console.Error.WriteLine($"WRE live status stopped: {exception.Message}");
            return 1;
        }

        Console.WriteLine("ZyXEL WRE2206 V1.00 live status (read-only)");
        Console.WriteLine($"  Hostname: {Wre2206Status.Hostname}");
        Console.WriteLine($"  Pinned IPv4: {address}");
        Console.WriteLine("  HTTP Basic warning: unencrypted HTTP sends a cleartext-equivalent, replayable Basic credential; the peer is unauthenticated, so a LAN attacker can capture credentials or impersonate the endpoint.");
        Console.WriteLine("  The result will be an unverified endpoint report, not proof of device identity or real-device behavior.");
        Console.WriteLine("  Memory warning: mutable username, password, credential, and response buffers are cleared best-effort only; the immutable Base64 credential and HTTP header may remain until reclaimed and may appear in process/crash dumps, debuggers, profilers, or diagnostics.");
        Console.WriteLine("  Do not run a live read on an untrusted/shared machine or network, or collect dumps/diagnostics during it.");

        char[]? confirmationChars = null;
        char[]? usernameChars = null;
        char[]? passwordChars = null;
        byte[]? usernameUtf8 = null;
        byte[]? passwordUtf8 = null;
        try
        {
            confirmationChars = await ReadConsoleCharsAsync(
                "Continue for this run only? Type Y and press Enter: ",
                hidden: false,
                maximumLength: 1,
                cancellationToken);
            var confirmed = confirmationChars.Length == 1 &&
                            (confirmationChars[0] == 'Y' || confirmationChars[0] == 'y');
            if (!confirmed)
            {
                Console.WriteLine("Stopped before credential entry or any HTTP GET.");
                return 1;
            }

            Array.Clear(confirmationChars);
            confirmationChars = null;
            usernameChars = await ReadConsoleCharsAsync(
                "Administrator username: ",
                hidden: false,
                maximumLength: 1024,
                cancellationToken);
            usernameUtf8 = Wre2206Status.EncodeUsername(usernameChars);
            passwordChars = await ReadConsoleCharsAsync(
                "Administrator password (hidden): ",
                hidden: true,
                maximumLength: 1024,
                cancellationToken);
            passwordUtf8 = Wre2206Status.EncodePassword(passwordChars);
            using IWre2206Transport transport = new Wre2206HttpTransport(address);
            var result = await Wre2206Status.ReadStatusAsync(
                transport,
                usernameUtf8,
                passwordUtf8,
                cancellationToken);
            usernameUtf8 = null; // ReadStatusAsync cleared the owned buffer.
            passwordUtf8 = null; // ReadStatusAsync cleared the owned buffer.

            Console.WriteLine("ZyXEL WRE2206 V1.00");
            Console.WriteLine($"  Firmware: {result.Firmware}");
            Console.WriteLine($"  Uptime: {result.Uptime}");
            Console.WriteLine($"  LAN IPv4: {result.LanIpv4}");
            Console.WriteLine($"  LAN mask: {result.LanMask}");
            Console.WriteLine($"  Upstream connection: {result.UpstreamConnection}");
            Console.WriteLine("  Current mode: UNKNOWN");
            return 0;
        }
        catch (WreStatusException exception)
        {
            Console.Error.WriteLine($"WRE live status stopped: {exception.Message}");
            return 1;
        }
        catch (InvalidOperationException)
        {
            Console.Error.WriteLine("WRE live status stopped: interactive console input was unavailable, cancelled, or too long.");
            return 1;
        }
        finally
        {
            if (confirmationChars is not null)
            {
                Array.Clear(confirmationChars);
            }

            if (passwordChars is not null)
            {
                Array.Clear(passwordChars);
            }

            if (usernameChars is not null)
            {
                Array.Clear(usernameChars);
            }

            if (usernameUtf8 is not null)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(usernameUtf8);
            }

            if (passwordUtf8 is not null)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(passwordUtf8);
            }
        }
    }

    private static async Task<char[]> ReadConsoleCharsAsync(
        string prompt,
        bool hidden,
        int maximumLength,
        CancellationToken cancellationToken)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            throw new InvalidOperationException("Interactive input requires a real console.");
        }

        Console.Write(prompt);
        var buffer = new char[maximumLength];
        var length = 0;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Console.KeyAvailable)
                {
                    await Task.Delay(50, cancellationToken);
                    continue;
                }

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

                if (!char.IsControl(key.KeyChar))
                {
                    if (length >= buffer.Length)
                    {
                        throw new InvalidOperationException("Interactive input is too long.");
                    }

                    buffer[length++] = key.KeyChar;
                    if (!hidden)
                    {
                        Console.Write(key.KeyChar);
                    }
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
        bool json,
        CancellationToken cancellationToken)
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
            results.Add(await ProbeAsync(target, cancellationToken));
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
                Console.WriteLine($"  Model hint (unauthenticated heuristic): {result.ModelHint ?? "NONE"}");
                Console.WriteLine($"  Model hint assessment: {result.ModelHintAssessment}");
                if (result.Note is not null)
                {
                    Console.WriteLine($"  Note: {result.Note}");
                }
            }
        }

        return 0;
    }

    private static async Task<ProbeResult> ProbeAsync(
        DiscoveryTarget target,
        CancellationToken cancellationToken)
    {
        if (!TryParseTarget(target.Url, out var targetUri, out var parseError))
        {
            return new(target.Device.DisplayName, target.Url, null, "REJECTED", null, "NO_HINT", parseError);
        }

        var hostname = targetUri!.DnsSafeHost;
        IPAddress? address = null;
        if (IPAddress.TryParse(hostname, out var literalAddress))
        {
            address = literalAddress;
        }
        else
        {
            using var resolveTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            resolveTimeout.CancelAfter(RequestTimeout);
            try
            {
                var addresses = await Dns.GetHostAddressesAsync(hostname).WaitAsync(resolveTimeout.Token);
                var privateAddresses = addresses
                    .Where(NetworkAddressPolicy.IsAllowedPrivateIpv4)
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
                        "NO_HINT",
                        "The hostname must resolve once to exactly one RFC1918 IPv4 address.");
                }

                address = privateAddresses[0];
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new(target.Device.DisplayName, target.Url, null, "DNS_TIMEOUT", null, "NO_HINT", "Name resolution exceeded the short timeout.");
            }
            catch (SocketException)
            {
                return new(target.Device.DisplayName, target.Url, null, "DNS_FAILED", null, "NO_HINT", "The documented hostname did not resolve.");
            }
        }

        if (!NetworkAddressPolicy.IsAllowedPrivateIpv4(address))
        {
            return new(target.Device.DisplayName, target.Url, address?.ToString(), "REJECTED", null, "NO_HINT", "Only RFC1918 IPv4 targets are allowed.");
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
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(RequestTimeout);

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

            (string? Name, string Assessment) modelHint = (null, "NO_HINT");
            if (response.IsSuccessStatusCode && IsHtml(response.Content.Headers.ContentType?.MediaType))
            {
                var (body, tooLarge) = await ReadBoundedAsync(response.Content, MaximumResponseBytes, requestTimeout.Token);
                if (tooLarge)
                {
                    return new(target.Device.DisplayName, target.Url, address.ToString(), "RESPONSE_TOO_LARGE", null, "NO_HINT", null);
                }

                if (body is not null)
                {
                    modelHint = IdentifyModelHint(body);
                }
            }

            return new(
                target.Device.DisplayName,
                target.Url,
                address.ToString(),
                result,
                modelHint.Name,
                modelHint.Assessment,
                "Reachability only. A model hint is an unauthenticated substring heuristic, not authentication; incidental text or comments can produce it. This response does not reveal the current mode.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(target.Device.DisplayName, target.Url, address.ToString(), "HTTP_TIMEOUT", null, "NO_HINT", "The request exceeded the short timeout.");
        }
        catch (HttpRequestException)
        {
            return new(target.Device.DisplayName, target.Url, address.ToString(), "HTTP_FAILED", null, "NO_HINT", "No safe HTTP response was obtained.");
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

    internal static (string? Name, string Assessment) IdentifyModelHint(string body)
    {
        var hasDap = body.Contains("DAP-1325", StringComparison.OrdinalIgnoreCase);
        var hasWre = body.Contains("WRE2206", StringComparison.OrdinalIgnoreCase);
        if (hasDap && hasWre)
        {
            return (null, "AMBIGUOUS_MARKERS");
        }

        if (!hasDap && !hasWre)
        {
            return (null, "NO_HINT");
        }

        if (hasDap)
        {
            return ("D-Link DAP-1325", "UNAUTHENTICATED_HEURISTIC_ONLY");
        }

        return ("ZyXEL WRE2206", "UNAUTHENTICATED_HEURISTIC_ONLY");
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

            if (key is not "--model" and not "--target" and not "--scenario")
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
        Console.WriteLine("  wifi-extender-cli status   --model wre2206 --live");
        Console.WriteLine("  wifi-extender-cli discover [--model all|dap1325|wre2206] [--target http://host-or-private-ip/] [--json]");
        Console.WriteLine("  wifi-extender-cli simulate-gateway [--scenario healthy|partial] [--json]");
        Console.WriteLine("  wifi-extender-cli --self-test-dap");
        Console.WriteLine("  wifi-extender-cli --self-test-wre");
        Console.WriteLine("  wifi-extender-cli --self-test-gateway");
        Console.WriteLine();
        Console.WriteLine("Discovery probes only documented targets (or one exact target you provide) with unauthenticated GET /.");
        Console.WriteLine("It refuses redirects, non-HTTP targets, non-RFC1918 IPv4, and ambiguous host resolution.");
        Console.WriteLine("Without --live, current status remains UNKNOWN. Live status is opt-in; DAP uses HNAP and WRE uses HTTP Basic, and neither authenticates the device endpoint.");
        Console.WriteLine("--self-test-dap and --self-test-wre are developer-only offline diagnostics; they perform no real DNS or HTTP and need no password.");
        Console.WriteLine("simulate-gateway and --self-test-gateway use in-memory fixtures only and never contact a physical gateway or extender.");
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
        string? ModelHint,
        string ModelHintAssessment,
        string? Note);
}
