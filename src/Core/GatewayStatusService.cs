namespace WiFiExtender.Core;

/// <summary>Application-layer read-only query service shared by CLI and future MCP hosts.</summary>
public sealed class GatewayStatusService(IGatewayStatusProvider provider)
{
    public async Task<IReadOnlyList<ManagedDeviceSummary>> ListDevicesAsync(
        CancellationToken cancellationToken = default)
    {
        var snapshot = await GetValidatedSnapshotAsync(cancellationToken);
        return snapshot.Devices
            .Select(device => new ManagedDeviceSummary(
                device.DeviceId,
                device.Manufacturer,
                device.Model,
                device.HardwareRevision,
                device.Firmware))
            .ToArray();
    }

    public async Task<DeviceObservation> GetDeviceStatusAsync(
        string deviceId,
        CancellationToken cancellationToken = default) =>
        (await GetDeviceStatusWithSnapshotAsync(deviceId, cancellationToken)).Device;

    public async Task<DeviceStatusQueryResult> GetDeviceStatusWithSnapshotAsync(
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        var snapshot = await GetValidatedSnapshotAsync(cancellationToken);
        var device = snapshot.Devices.FirstOrDefault(
                         item => string.Equals(item.DeviceId, deviceId, StringComparison.Ordinal))
                     ?? throw new DeviceNotFoundException(deviceId);
        return new DeviceStatusQueryResult(snapshot, device);
    }

    public Task<GatewaySnapshot> GetTopologyAsync(CancellationToken cancellationToken = default) =>
        GetValidatedSnapshotAsync(cancellationToken);

    private async Task<GatewaySnapshot> GetValidatedSnapshotAsync(CancellationToken cancellationToken)
    {
        var snapshot = await provider.GetSnapshotAsync(cancellationToken);
        if (snapshot.Devices.Select(device => device.DeviceId).Distinct(StringComparer.Ordinal).Count() != snapshot.Devices.Count)
        {
            throw new InvalidDataException("The gateway snapshot contains duplicate device identifiers.");
        }

        if (snapshot.Devices.Any(device => string.IsNullOrWhiteSpace(device.DeviceId)))
        {
            throw new InvalidDataException("The gateway snapshot contains an empty device identifier.");
        }

        return snapshot;
    }
}

public sealed class DeviceNotFoundException(string deviceId)
    : Exception($"Managed device '{deviceId}' was not found in the authorized gateway inventory.");
