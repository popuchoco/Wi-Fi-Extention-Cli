# Wi-Fi Extender CLI

English | [繁體中文](README.zh-TW.md)

A local .NET command-line tool for limited, read-only status queries on the D-Link DAP-1325 Rev A and ZyXEL WRE2206 V1.00.
It reads only required fields reported by each device's management page. It does not change user or device settings, scan networks, or act as a general-purpose AP management tool.
Offline commands do not connect to devices. Live reads require interactive confirmation and credential entry.

## Product Architecture

The repository is organized into CLI, Core, legacy HTTP adapter, simulation gateway, and MCP host projects. See the [architecture](docs/architecture.zh-TW.md), [product specification](docs/product-spec.zh-TW.md), [gateway/MCP integration contract](docs/mcp-gateway-integration.zh-TW.md), [release process](docs/release-process.zh-TW.md), and the versioned [device observation JSON Schema](contracts/device-observation.v1.schema.json). Security scope is in [SECURITY.md](SECURITY.md).

An MCP stdio server is implemented against simulation data only; it cannot perform non-interactive live-device reads. Current live reads remain opt-in, interactive CLI operations because the supported devices use unauthenticated HTTP management endpoints.

The in-memory gateway simulator does not require hardware and never opens a network connection:

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- simulate-gateway --scenario healthy --json
dotnet run --project .\WiFiExtenderCli.csproj -- simulate-gateway --scenario partial --json
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-gateway
```

An MCP stdio host is also available and currently serves the same simulation only. It opens no listener and makes no gateway/device network calls:

```powershell
$env:WIFI_EXTENDER_SIMULATION_SCENARIO = "partial"
dotnet run --project .\src\Hosts\Mcp\WiFiExtender.Mcp.csproj
```

The MCP integration smoke test launches that server as a child process and checks tool discovery/calls entirely over stdio:

```powershell
dotnet run --project .\tests\McpIntegration\WiFiExtender.Mcp.IntegrationTests.csproj -- .\src\Hosts\Mcp\bin\Debug\net10.0\WiFiExtender.Mcp.dll
```

## Quick Start

Requirements: Windows PowerShell or another interactive local terminal, and the .NET 10 SDK.

```powershell
# Show factory-default credential hints documented in the manuals
dotnet run --project .\WiFiExtenderCli.csproj -- defaults [--model all|dap1325|wre2206]

# Show supported modes and offline status
dotnet run --project .\WiFiExtenderCli.csproj -- modes [--model all|dap1325|wre2206]
dotnet run --project .\WiFiExtenderCli.csproj -- status [--model all|dap1325|wre2206]

# Confirm and perform a read-only live query
dotnet run --project .\WiFiExtenderCli.csproj -- status --model dap1325 --live
dotnet run --project .\WiFiExtenderCli.csproj -- status --model wre2206 --live
```

`defaults` shows factory-default credential hints documented in the manuals; they may not match the current credentials and are never used automatically for live login. A live query first displays its risks and requires confirmation.

Optional read-only discovery commands:

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- discover [--model all|dap1325|wre2206] [--json]
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model wre2206 --target http://192.168.1.2/
```

`discover` sends an unauthenticated `GET /` to documented URLs or one explicitly supplied target; it does not scan networks. `--target` requires one selected model, a unique RFC1918 IPv4 address, and no redirects.

## Supported Devices

| Device | Management URLs from manuals | Factory credential hints | Live status |
| --- | --- | --- | --- |
| D-Link DAP-1325 Rev A | `http://dlinkap.local/`; default `http://192.168.0.50/` | `admin` / blank password; informational only | Reads `CurrentOPMode`, marked `ENDPOINT_REPORTED`; maps to Ethernet or Wi-Fi |
| ZyXEL WRE2206 V1.00 | `http://zyxelsetup/`; default `http://192.168.1.2/`, which may change after connecting to an upstream AP | `admin` / `1234`; informational only | Firmware, uptime, LAN IPv4/mask, and upstream connection; mode is always `UNKNOWN` |

## Live Read Behavior

| Device | Request limit | Fields read | Mode interpretation |
| --- | --- | --- | --- |
| DAP-1325 | Up to 3 HNAP POSTs: challenge, login, `GetOperationMode`; no retries | Operating mode | `WirelessAp` → `Ethernet`; `WirelessRepeaterExtender` → `Wi-Fi` |
| WRE2206 | One `GET /home.asp`; no retry | Firmware, uptime, LAN IPv4/mask, upstream connection | Always `UNKNOWN`; firmware `sysOPMode=2` is a UI constant |

### DAP-1325

- Resolves the fixed hostname `dlinkap.local` to exactly one RFC1918 IPv4 address. It displays the target and HTTP risks; the user must enter `Y` before a hidden password prompt appears.
- The DAP firmware frontend uses the HNAP username `Admin` (uppercase). The manual's factory-default hint is lowercase `admin`. This reflects observed frontend behavior, not an API specification.
- CAPTCHA is not used. Upstream Wi-Fi SSID/password are not read. `Ctrl+C` cancels DNS, prompting, or HTTP; an already-sent request is not retried.

### WRE2206

- Resolves the fixed hostname `zyxelsetup` within 3 seconds to exactly one RFC1918 IPv4 address, then pins the connection to that address and `zyxelsetup:80`.
- After the HTTP Basic warning and `Y` confirmation, the user enters a visible username and hidden password. An empty username or one containing `:` is rejected before HTTP. Credentials are not accepted through command-line arguments, environment variables, or configuration files, and factory values are not fallbacks.
- Accepts only HTTP 200 `text/html`, with a 256 KiB response limit. The parser requires exact unique fields and only permits ASCII space, tab, CR, or LF at field boundaries. It does not execute JavaScript or output the raw page or error body.
- The output whitelist excludes SSIDs, Wi-Fi/RADIUS keys, security settings, MAC addresses, RSSI, scan results, and client/station details. The full `/home.asp` response still contains SSID and client information; the CLI must receive that page to read its status fields.

## Known Device Observations

The following observations are from one device and network environment on each date. They do not establish compatibility with other units, firmware versions, or network topologies.

- **DAP-1325, 2026-11-28:** The HTTP endpoint reported `CurrentOPMode=WirelessRepeaterExtender`; the CLI displayed `Wi-Fi`. Endpoint identity was not authenticated.
- **WRE2206, 2026-11-29:** Firmware `V1.00(AAVZ.4)C0`; the endpoint reported LAN `192.168.1.2/255.255.255.0` and upstream `CONNECTED`. Operating mode remains `UNKNOWN`. The first read exposed newline indentation in LAN fields; the parser was adjusted and a subsequent read succeeded.
- In the WRE test environment, local name resolution mapped `zyxelsetup` to `192.168.1.114`, but some lookups exceeded the CLI's 3-second limit. On timeout, the CLI stops before requesting credentials or sending HTTP.

## Security and Limitations

- **No endpoint identity verification:** DAP and WRE use unencrypted HTTP and do not cryptographically authenticate the management endpoint. A device on the same network may observe traffic or impersonate the management page. Output is an unverified endpoint report, not proof of device identity or actual device state.
- **DAP authentication risk:** HNAP-derived authentication data may enable offline password guessing.
- **WRE authentication risk:** HTTP Basic over HTTP is equivalent to a replayable plaintext credential. Do not run live reads on untrusted or shared computers or networks.
- **Transport guardrails:** Live flows use fixed device hostnames and management paths, require one RFC1918 IPv4 address, pin the connection to that address, and reject redirects. WRE also disables proxy use, cookies, and ambient credentials.
- **Memory handling:** Mutable username, password, and derived buffers are cleared best-effort. Immutable Base64, HTTP-header, or XML strings created by .NET cannot be reliably cleared. Avoid process/crash dumps, debuggers, profilers, and diagnostic traces; the application cannot guarantee complete in-memory secret removal.
- The tool does not change Wi-Fi, management passwords, or other settings; reset or reboot devices; import or upload configuration; update firmware; scan networks; or automatically log in with factory credentials.
- DAP CAPTCHA and browser-session handling remain TODO; CAPTCHA is not bypassed.
- WRE `sysOPMode` is a fixed UI constant and is not used as current mode evidence. Parse errors are intentionally generic and never include page contents.
- `discover` identifies model hints using unauthenticated HTML substring matching. The result may be wrong and is for reference only; it is not used for login, authorization, or mode detection.

## Network Environment and Device Lifecycle

A computer connected through another AP on the same router may still be unable to reach an extender's management page. Client/AP isolation, guest networks, VLANs, ACLs, firewalls, and local hostname resolution can block access. Opening a page by IP in a browser does not guarantee that the fixed hostname used by the CLI will resolve. Live flows do not accept an arbitrary target IP; verify reachability between the computer's AP and the device management network first.

As Mesh technology matures, some traditional repeaters/extenders may approach end-of-life (EOL). Check each vendor's support notices. This project does not determine EOL status; consider coverage, roaming needs, firmware security support, and whether a Mesh replacement is appropriate.

## Build and Offline Tests

```powershell
dotnet build .\WiFiExtenderCli.csproj
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-dap
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-wre
```

Offline self-tests use fixtures, fake DNS, and fake HTTP handlers. They do not contact devices or read interactive passwords. `--self-test-dap` and `--self-test-wre` are developer diagnostics, not device commands.

## Sources

- `DAP-1325_REVA_MANUAL_v1.00_DI_EN.pdf`: Web-based Setup pp. 17–18; Home/status pp. 28–30; Extender Settings pp. 32–33; Network Settings p. 34.
- `WRE2206 User's Guide.pdf`: Quick Start p. 1; Introduction pp. 9–10; Web Configurator pp. 13–15; Status pp. 21–22; LAN overview p. 47.
- [Official D-Link DAP-1325 Rev A support page](https://support.dlink.com/resource/products/DAP-1325/REVA/): firmware 1.06B06 and release notes.
- [D-Link GPL source support](https://tsd.dlink.com.tw/GPL.asp): source-code request information for GPL/LGPL components.

The PDFs remain with the user and are not included in this repository.

## License

Project-authored source and documentation are licensed under Apache-2.0; see [LICENSE](LICENSE) and [NOTICE](NOTICE). Third-party dependencies keep their own licenses and are not relicensed by this project. The MCP host's direct package dependencies are documented in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
