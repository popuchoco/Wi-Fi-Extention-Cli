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
        var snapshot = await provider.GetSnapshotAsync(cancellationToken)
                       ?? throw new InvalidDataException("The gateway provider returned no snapshot.");

        RequireNonBlank(snapshot.GatewayId, "gatewayId", maximumLength: 128);
        RequireNonBlank(snapshot.SiteId, "siteId", maximumLength: 128);
        RequireNonBlank(snapshot.Scenario, "scenario");
        if (snapshot.ObservedAt == default)
        {
            throw new InvalidDataException("The gateway snapshot must include a non-default observation timestamp.");
        }

        if (snapshot.Devices is null)
        {
            throw new InvalidDataException("The gateway snapshot must include a device collection.");
        }

        var deviceIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < snapshot.Devices.Count; index++)
        {
            var device = snapshot.Devices[index];
            if (device is null)
            {
                throw new InvalidDataException($"The gateway snapshot contains a null device at index {index}.");
            }

            ValidateDevice(device, index);
            if (!deviceIds.Add(device.DeviceId))
            {
                throw new InvalidDataException("The gateway snapshot contains duplicate device identifiers.");
            }
        }

        return snapshot;
    }

    private static void ValidateDevice(DeviceObservation device, int index)
    {
        var prefix = $"devices[{index}]";
        RequireNonBlank(device.DeviceId, $"{prefix}.deviceId");
        if (device.DeviceId.Length > 128 || device.DeviceId.Any(character =>
                !(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or ':' or '-')))
        {
            throw new InvalidDataException($"The gateway snapshot field '{prefix}.deviceId' is not a valid v1 identifier.");
        }

        RequireNonBlank(device.Manufacturer, $"{prefix}.manufacturer", maximumLength: 128);
        RequireNonBlank(device.Model, $"{prefix}.model", maximumLength: 128);
        RequireOptionalNonBlank(device.HardwareRevision, $"{prefix}.hardwareRevision", maximumLength: 64);
        RequireNonBlank(device.Firmware, $"{prefix}.firmware", maximumLength: 128);
        RequireOneOf(device.Overall, $"{prefix}.overall", "HEALTHY", "DEGRADED", "UNAVAILABLE", "UNKNOWN");
        RequireOneOf(device.CurrentMode, $"{prefix}.currentMode", "ETHERNET", "WI_FI", "UNKNOWN", "UNAVAILABLE");
        RequireOneOf(device.UpstreamConnection, $"{prefix}.upstreamConnection", "CONNECTED", "DISCONNECTED", "UNKNOWN", "UNAVAILABLE");
        RequireOneOf(device.Freshness, $"{prefix}.freshness", "FRESH", "STALE", "UNKNOWN");
        if (device.UptimeSeconds is < 0)
        {
            throw new InvalidDataException($"The gateway snapshot field '{prefix}.uptimeSeconds' cannot be negative.");
        }

        RequireOptionalNonBlank(device.EndpointMode, $"{prefix}.endpointMode", maximumLength: 128);
        RequireOptionalNonBlank(device.LanIpv4, $"{prefix}.lanIpv4", maximumLength: 128);
        RequireOptionalNonBlank(device.LanMask, $"{prefix}.lanMask", maximumLength: 128);
    }

    private static void RequireNonBlank(string? value, string field, int? maximumLength = null)
    {
        if (string.IsNullOrWhiteSpace(value) || (maximumLength is int max && value.Length > max))
        {
            throw new InvalidDataException($"The gateway snapshot field '{field}' must be non-empty and within its contract length.");
        }
    }

    private static void RequireOptionalNonBlank(string? value, string field, int maximumLength)
    {
        if (value is not null && (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength))
        {
            throw new InvalidDataException($"The gateway snapshot field '{field}' must be null or non-empty and within its contract length.");
        }
    }

    private static void RequireOneOf(string? value, string field, params string[] allowedValues)
    {
        if (string.IsNullOrWhiteSpace(value) || !allowedValues.Contains(value, StringComparer.Ordinal))
        {
            throw new InvalidDataException($"The gateway snapshot field '{field}' is missing or outside its contract values.");
        }
    }
}

public sealed class DeviceNotFoundException(string deviceId)
    : Exception($"Managed device '{deviceId}' was not found in the authorized gateway inventory.");
