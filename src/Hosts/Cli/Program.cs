using System.Text.Json;

internal static class Program
{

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
                "status" when options.ContainsKey("--live") => await LiveStatusCommand.RunAsync(
                    modelOption,
                    options,
                    commandCancellation.Token),
                "status" => ShowModes(selected, options.ContainsKey("--json")),
                "discover" => await DeviceDiscoveryCommand.RunAsync(
                    selected,
                    options,
                    options.ContainsKey("--json"),
                    commandCancellation.Token),
                "simulate-gateway" => await GatewaySimulationCommand.RunAsync(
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


}
