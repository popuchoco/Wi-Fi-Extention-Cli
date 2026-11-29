using System.Text.Json;
using WiFiExtender.Core;
using WiFiExtender.Gateway.Simulation;

internal static class GatewaySimulationCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static async Task<int> RunAsync(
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

}
