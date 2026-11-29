using WiFiExtender.Gateway.Simulation;

internal static class GatewaySimulationOfflineTests
{
    internal static Task<int> RunAsync()
    {
        var fixedTime = new DateTimeOffset(2026, 11, 29, 4, 0, 0, TimeSpan.FromHours(8));
        var healthy = GatewaySimulation.CreateSnapshot("healthy", fixedTime);
        Equal("gateway-lab-01", healthy.GatewayId, "simulated gateway id");
        Equal(TimeSpan.Zero, healthy.ObservedAt.Offset, "timestamp normalized to UTC");
        Equal(2, healthy.Devices.Count, "healthy fixture device count");
        Equal("CONNECTED", healthy.Devices[0].UpstreamConnection, "first device upstream state");
        Equal("UNKNOWN", healthy.Devices[1].CurrentMode, "unknown mode is preserved");
        Equal("SIMULATED", healthy.Devices[0].Firmware, "synthetic firmware marker");

        var partial = GatewaySimulation.CreateSnapshot("partial", fixedTime);
        Equal("STALE", partial.Devices[0].Freshness, "partial fixture staleness");
        Equal("UNAVAILABLE", partial.Devices[1].UpstreamConnection, "partial fixture unavailable state");
        Equal("UNKNOWN", partial.Devices[0].Overall, "no inferred health state");

        var rejected = false;
        try
        {
            _ = GatewaySimulation.CreateSnapshot("unknown", fixedTime);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejected = true;
        }

        True(rejected, "unsupported scenario rejected");
        Console.WriteLine("Gateway simulation offline diagnostics: PASS (in-memory fixtures; no gateway/device network calls).");
        return Task.FromResult(0);
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{label}: expected '{expected}', received '{actual}'.");
        }
    }

    private static void True(bool condition, string label)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{label}: expected true.");
        }
    }
}
