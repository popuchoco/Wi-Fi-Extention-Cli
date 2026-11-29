using ModelContextProtocol.Client;
using System.Text.Json;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: WiFiExtender.Mcp.IntegrationTests <path-to-WiFiExtender.Mcp.dll> [observations-json-output]");
    return 2;
}

var serverAssembly = Path.GetFullPath(args[0]);
if (!File.Exists(serverAssembly))
{
    Console.Error.WriteLine($"MCP server assembly was not found: {serverAssembly}");
    return 2;
}

var previousScenario = Environment.GetEnvironmentVariable("WIFI_EXTENDER_SIMULATION_SCENARIO");
Environment.SetEnvironmentVariable("WIFI_EXTENDER_SIMULATION_SCENARIO", "partial");
try
{
    var transport = new StdioClientTransport(new StdioClientTransportOptions
    {
        Name = "Wi-Fi Extender Offline MCP Integration Test",
        Command = "dotnet",
        Arguments = [serverAssembly]
    });

    await using var client = await McpClient.CreateAsync(transport);
    var tools = await client.ListToolsAsync();
    var expectedTools = new[]
    {
        "wifi_list_devices",
        "wifi_get_device_status",
        "wifi_get_topology"
    };
    foreach (var expected in expectedTools)
    {
        if (!tools.Any(tool => string.Equals(tool.Name, expected, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"MCP tool '{expected}' was not registered.");
        }
    }

    var inventory = await CallJsonAsync(client, "wifi_list_devices", new Dictionary<string, object?>());
    Contains(inventory, "site-a-extender-01", "simulated inventory");
    Contains(inventory, "SIMULATED", "inventory source marker");

    var status = await CallJsonAsync(
        client,
        "wifi_get_device_status",
        new Dictionary<string, object?> { ["deviceId"] = "site-a-extender-02" });
    Contains(status, "schemaVersion", "normalized status schema version");
    Contains(status, "SIMULATION", "simulated evidence marker");
    Contains(status, "UNAVAILABLE", "partial-data scenario status");
    ValidateObservationJson(status);

    var topology = await CallJsonAsync(client, "wifi_get_topology", new Dictionary<string, object?>());
    Contains(topology, "gateway-lab-01", "simulated upstream relationship");
    using (var topologyDocument = JsonDocument.Parse(topology))
    {
        if (topologyDocument.RootElement.ValueKind != JsonValueKind.Array ||
            topologyDocument.RootElement.GetArrayLength() != 2)
        {
            throw new InvalidOperationException("Topology tool should return both simulated observations.");
        }

        foreach (var observation in topologyDocument.RootElement.EnumerateArray())
        {
            ValidateObservationElement(observation);
        }
    }

    if (args.Length == 2)
    {
        File.WriteAllText(Path.GetFullPath(args[1]), topology);
    }

    var missing = await client.CallToolAsync(
        "wifi_get_device_status",
        new Dictionary<string, object?> { ["deviceId"] = "not-in-inventory" },
        cancellationToken: CancellationToken.None);
    if (missing.IsError is not true)
    {
        throw new InvalidOperationException("Unknown deviceId should return an MCP tool error.");
    }

    Console.WriteLine("MCP integration checks: PASS (stdio tools, simulation-only data, contract markers, unknown ID error).");
    return 0;
}
finally
{
    Environment.SetEnvironmentVariable("WIFI_EXTENDER_SIMULATION_SCENARIO", previousScenario);
}

static async Task<string> CallJsonAsync(
    McpClient client,
    string toolName,
    Dictionary<string, object?> arguments)
{
    var result = await client.CallToolAsync(
        toolName,
        arguments,
        cancellationToken: CancellationToken.None);
    if (result.IsError is true)
    {
        throw new InvalidOperationException($"MCP tool '{toolName}' returned an error.");
    }

    var json = result.StructuredContent?.ToString();
    if (string.IsNullOrWhiteSpace(json))
    {
        throw new InvalidOperationException($"MCP tool '{toolName}' returned no structured content.");
    }

    return json;
}

static void Contains(string value, string expected, string label)
{
    if (!value.Contains(expected, StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"{label}: expected JSON to contain '{expected}'.");
    }
}

static void ValidateObservationJson(string json)
{
    using var document = JsonDocument.Parse(json);
    ValidateObservationElement(document.RootElement);
}

static void ValidateObservationElement(JsonElement observation)
{
    if (observation.GetProperty("schemaVersion").GetString() != "1.0.0" ||
        !Guid.TryParse(observation.GetProperty("observationId").GetString(), out _) ||
        observation.GetProperty("evidence").GetProperty("source").GetString() != "SIMULATION" ||
        observation.GetProperty("evidence").GetProperty("trustLevel").GetString() != "SIMULATED" ||
        observation.GetProperty("topology").GetProperty("relationshipTrust").GetString() != "SIMULATION")
    {
        throw new InvalidOperationException("MCP observation did not satisfy the v1 simulation contract markers.");
    }

    _ = DateTimeOffset.Parse(observation.GetProperty("observedAt").GetString()!);
    _ = observation.GetProperty("device").GetProperty("deviceId").GetString()
        ?? throw new InvalidOperationException("Observation deviceId must be present.");
}
