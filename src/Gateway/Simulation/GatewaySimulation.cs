using WiFiExtender.Core;

namespace WiFiExtender.Gateway.Simulation;

/// <summary>
/// Creates deterministic, in-memory gateway snapshots for offline development and tests.
/// This component contains no network client, DNS lookup, or device credential handling.
/// </summary>
public sealed class GatewaySimulation(string scenario, DateTimeOffset? observedAt = null) : IGatewayStatusProvider
{
    public Task<GatewaySnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateSnapshot(scenario, observedAt));
    }

    public static GatewaySnapshot CreateSnapshot(string scenario, DateTimeOffset? observedAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scenario);
        var timestamp = (observedAt ?? DateTimeOffset.UtcNow).ToUniversalTime();

        return scenario.Trim().ToLowerInvariant() switch
        {
            "healthy" => new GatewaySnapshot(
                "gateway-lab-01",
                "site-a",
                "healthy",
                timestamp,
                [
                    new DeviceObservation(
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
                    new DeviceObservation(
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
            "partial" => new GatewaySnapshot(
                "gateway-lab-01",
                "site-a",
                "partial",
                timestamp,
                [
                    new DeviceObservation(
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
                    new DeviceObservation(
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
