using System.Net;
using System.Net.Http;
using System.Net.Sockets;

internal static class LiveStatusCommand
{
    internal static Task<int> RunAsync(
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

}
