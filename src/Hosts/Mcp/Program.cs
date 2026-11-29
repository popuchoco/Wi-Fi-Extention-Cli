using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using WiFiExtender.Core;
using WiFiExtender.Gateway.Simulation;

var scenario = Environment.GetEnvironmentVariable("WIFI_EXTENDER_SIMULATION_SCENARIO") ?? "healthy";
try
{
    _ = GatewaySimulation.CreateSnapshot(scenario);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine($"Invalid simulation scenario: {exception.Message}");
    return 2;
}

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton<IGatewayStatusProvider>(_ => new GatewaySimulation(scenario));
builder.Services.AddSingleton<GatewayStatusService>();
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
return 0;
