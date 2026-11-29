using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using WiFiExtender.Core;

internal static class DeviceDiscoveryCommand
{
    private const int MaximumResponseBytes = 256 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static async Task<int> RunAsync(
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
