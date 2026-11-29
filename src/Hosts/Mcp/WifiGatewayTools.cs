using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol.Server;
using WiFiExtender.Core;

[McpServerToolType]
public static class WifiGatewayTools
{
    private const string SimulationLimitation =
        "Synthetic offline data only; no physical gateway or extender was queried.";

    [McpServerTool(
        Name = "wifi_list_devices",
        Title = "List simulated Wi-Fi devices",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Lists the devices in the in-memory simulated gateway inventory. This server has no live network adapter.")]
    public static async Task<IReadOnlyList<DeviceSummaryV1>> ListDevices(GatewayStatusService statusService)
    {
        var devices = await statusService.ListDevicesAsync();
        return devices.Select(device => new DeviceSummaryV1(
            device.DeviceId,
            device.Manufacturer,
            device.Model,
            device.HardwareRevision,
            device.Firmware,
            "SIMULATED")).ToArray();
    }

    [McpServerTool(
        Name = "wifi_get_device_status",
        Title = "Get simulated Wi-Fi device status",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Returns one normalized observation for a deviceId in the simulated gateway inventory. It never accepts a host, URL, or credential.")]
    public static async Task<DeviceObservationV1> GetDeviceStatus(
        [Description("Stable deviceId from wifi_list_devices; no IP address or URL.")] string deviceId,
        GatewayStatusService statusService)
    {
        var result = await statusService.GetDeviceStatusWithSnapshotAsync(deviceId);
        return ToObservation(result.Snapshot, result.Device);
    }

    [McpServerTool(
        Name = "wifi_get_topology",
        Title = "Get simulated Wi-Fi topology",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Returns normalized observations and synthetic upstream relationships from the in-memory gateway topology.")]
    public static async Task<IReadOnlyList<DeviceObservationV1>> GetTopology(GatewayStatusService statusService)
    {
        var snapshot = await statusService.GetTopologyAsync();
        return snapshot.Devices.Select(device => ToObservation(snapshot, device)).ToArray();
    }

    private static DeviceObservationV1 ToObservation(GatewaySnapshot snapshot, DeviceObservation device)
    {
        var fields = new List<ObservationFieldV1>();
        if (device.EndpointMode is not null)
        {
            fields.Add(new ObservationFieldV1("endpointMode", device.EndpointMode, false));
        }

        if (device.LanIpv4 is not null)
        {
            fields.Add(new ObservationFieldV1("lanIpv4", device.LanIpv4, false));
        }

        if (device.LanMask is not null)
        {
            fields.Add(new ObservationFieldV1("lanMask", device.LanMask, false));
        }

        return new DeviceObservationV1(
            "1.0.0",
            Guid.NewGuid().ToString("D"),
            snapshot.ObservedAt,
            new DeviceV1(
                device.DeviceId,
                device.Manufacturer,
                device.Model,
                device.HardwareRevision,
                device.Firmware),
            new StatusV1(
                device.Overall,
                device.CurrentMode,
                device.UpstreamConnection,
                device.UptimeSeconds,
                device.Freshness),
            new TopologyV1(snapshot.SiteId, snapshot.GatewayId, "SIMULATION"),
            new EvidenceV1(
                "SIMULATION",
                "SIMULATED",
                "OFFLINE",
                [SimulationLimitation]),
            fields);
    }
}

public sealed record DeviceSummaryV1(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("manufacturer")] string Manufacturer,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("hardwareRevision")] string? HardwareRevision,
    [property: JsonPropertyName("firmware")] string Firmware,
    [property: JsonPropertyName("source")] string Source);

public sealed record DeviceObservationV1(
    [property: JsonPropertyName("schemaVersion")] string SchemaVersion,
    [property: JsonPropertyName("observationId")] string ObservationId,
    [property: JsonPropertyName("observedAt")] DateTimeOffset ObservedAt,
    [property: JsonPropertyName("device")] DeviceV1 Device,
    [property: JsonPropertyName("status")] StatusV1 Status,
    [property: JsonPropertyName("topology")] TopologyV1 Topology,
    [property: JsonPropertyName("evidence")] EvidenceV1 Evidence,
    [property: JsonPropertyName("fields")] IReadOnlyList<ObservationFieldV1> Fields);

public sealed record DeviceV1(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("manufacturer")] string Manufacturer,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("hardwareRevision")] string? HardwareRevision,
    [property: JsonPropertyName("firmware")] string? Firmware);

public sealed record StatusV1(
    [property: JsonPropertyName("overall")] string Overall,
    [property: JsonPropertyName("currentMode")] string CurrentMode,
    [property: JsonPropertyName("upstreamConnection")] string UpstreamConnection,
    [property: JsonPropertyName("uptimeSeconds")] long? UptimeSeconds,
    [property: JsonPropertyName("freshness")] string Freshness);

public sealed record TopologyV1(
    [property: JsonPropertyName("siteId")] string SiteId,
    [property: JsonPropertyName("upstreamDeviceId")] string UpstreamDeviceId,
    [property: JsonPropertyName("relationshipTrust")] string RelationshipTrust);

public sealed record EvidenceV1(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("trustLevel")] string TrustLevel,
    [property: JsonPropertyName("transport")] string Transport,
    [property: JsonPropertyName("limitations")] IReadOnlyList<string> Limitations);

public sealed record ObservationFieldV1(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value")] string? Value,
    [property: JsonPropertyName("reportedByEndpoint")] bool ReportedByEndpoint);
