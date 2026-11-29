namespace WiFiExtender.Core;

public sealed record GatewaySnapshot(
    string GatewayId,
    string SiteId,
    string Scenario,
    DateTimeOffset ObservedAt,
    IReadOnlyList<DeviceObservation> Devices);

public sealed record DeviceObservation(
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

public sealed record ManagedDeviceSummary(
    string DeviceId,
    string Manufacturer,
    string Model,
    string? HardwareRevision,
    string Firmware);

public sealed record DeviceStatusQueryResult(
    GatewaySnapshot Snapshot,
    DeviceObservation Device);

/// <summary>
/// Northbound contract for a trusted gateway/controller connector or an offline simulator.
/// Implementations must return normalized, redacted observations and must not accept caller-supplied URLs.
/// </summary>
public interface IGatewayStatusProvider
{
    Task<GatewaySnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);
}
