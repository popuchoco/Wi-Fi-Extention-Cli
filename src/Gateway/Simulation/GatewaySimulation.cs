namespace WiFiExtender.Gateway.Simulation;

public sealed record SimulatedGatewaySnapshot(
    string GatewayId,
    string SiteId,
    string Scenario,
    DateTimeOffset ObservedAt,
    IReadOnlyList<SimulatedDeviceObservation> Devices);

public sealed record SimulatedDeviceObservation(
    string DeviceId,
    string Manufacturer,
    string Model,
    string? HardwareRevision,
    string Firmware,
    string CurrentMode,
    string UpstreamConnection,
    string Overall,
    string Freshness,
    long? UptimeSeconds,
    string? EndpointMode,
    string? LanIpv4,
    string? LanMask);

/// <summary>
/// Creates deterministic, in-memory gateway snapshots for offline development and tests.
/// This component contains no network client, DNS lookup, or device credential handling.
/// </summary>
public static class GatewaySimulation
{
    public static SimulatedGatewaySnapshot CreateSnapshot(
        string scenario,
        DateTimeOffset? observedAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scenario);
        var timestamp = (observedAt ?? DateTimeOffset.UtcNow).ToUniversalTime();

        return scenario.Trim().ToLowerInvariant() switch
        {
            "healthy" => new SimulatedGatewaySnapshot(
                "gateway-lab-01",
                "site-a",
                "healthy",
                timestamp,
                [
                    new SimulatedDeviceObservation(
                        "site-a-extender-01",
                        "D-Link",
                        "DAP-1325 Rev A",
                        "Rev A",
                        "SIMULATED",
                        "WI_FI",
                        "CONNECTED",
                        "UNKNOWN",
                        "FRESH",
                        3600,
                        "WirelessRepeaterExtender",
                        null,
                        null),
                    new SimulatedDeviceObservation(
                        "site-a-extender-02",
                        "ZyXEL",
                        "WRE2206 V1.00",
                        null,
                        "SIMULATED",
                        "UNKNOWN",
                        "CONNECTED",
                        "UNKNOWN",
                        "FRESH",
                        null,
                        null,
                        "192.168.1.2",
                        "255.255.255.0")
                ]),
            "partial" => new SimulatedGatewaySnapshot(
                "gateway-lab-01",
                "site-a",
                "partial",
                timestamp,
                [
                    new SimulatedDeviceObservation(
                        "site-a-extender-01",
                        "D-Link",
                        "DAP-1325 Rev A",
                        "Rev A",
                        "SIMULATED",
                        "UNKNOWN",
                        "UNKNOWN",
                        "UNKNOWN",
                        "STALE",
                        null,
                        null,
                        null,
                        null),
                    new SimulatedDeviceObservation(
                        "site-a-extender-02",
                        "ZyXEL",
                        "WRE2206 V1.00",
                        null,
                        "SIMULATED",
                        "UNKNOWN",
                        "UNAVAILABLE",
                        "UNKNOWN",
                        "STALE",
                        null,
                        null,
                        null,
                        null)
                ]),
            _ => throw new ArgumentOutOfRangeException(
                nameof(scenario),
                "Supported offline scenarios are: healthy, partial.")
        };
    }
}
