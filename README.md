# Wi-Fi Extender CLI

This repository contains a local .NET CLI for inspecting two devices documented in the supplied manuals: D-Link DAP-1325 Rev A and ZyXEL WRE2206 V1.00.

## Current scope

The first slice is a safe discovery and documentation layer. It shows factory-default credential hints and documented management URLs. It does not try those credentials or change device configuration. Current live mode is reported as unknown unless a supported authenticated status reader is added later.

The manuals describe Web Configurator pages, not a supported CLI/API or stable response format. The DAP-1325 manual shows a custom password form and says first login opens a setup wizard that asks the owner to create an admin password. The WRE2206 guide shows HTTP Basic authentication and a Status page, but this slice has no captured authenticated HTML fixture, so it does not claim to read live WRE status either.

## Device facts from the manuals

| Device | Factory-default hint | Documented management location | Mode information |
| --- | --- | --- | --- |
| DAP-1325 Rev A | Username `admin`; factory password is blank. This is not evidence of the current password. | `http://dlinkap.local/`; default IP `http://192.168.0.50/` before the extender receives a DHCP address. | The `Existing Network` setting can be `Ethernet` or `Wi-Fi`. The current selection is not available without reading the authenticated UI. |
| WRE2206 V1.00 | `admin` / `1234`. This is not evidence of the current password. | `http://zyxelsetup/` or default IP `http://192.168.1.2/`; the address may change after it joins an AP. | The manual defines it as a universal repeater. Current connection to the AP is a separate live status value. |

The WRE2206 manual illustrates a browser HTTP Basic login prompt and warns that credentials are sent without a secure connection. No CLI command in this repository sends credentials in this slice.

## Commands

- `defaults` displays the two manuals' factory-default hints.
- `discover` checks only the documented targets and, if implemented, one exact user-supplied target. Discovery is unauthenticated and does not establish device authenticity.
- `modes` distinguishes model-defined behavior from a live current mode.
- `status` reports only information the current slice can support; unsupported or unobserved live values remain `UNKNOWN`.

Use `--help` for the implemented command syntax.

Examples from the project directory:

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- defaults
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model all
dotnet run --project .\WiFiExtenderCli.csproj -- modes --model dap1325
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model wre2206 --target http://192.168.1.2/
```

`--target` accepts one exact URL and must be paired with exactly one `--model`. It does not scan the address range around that target.

## Scope and safety

- No login, credential attempts, subnet scan, MAC-suffix guessing, Wi-Fi changes, password changes, reset, reboot, configuration upload, or firmware operation.
- The manuals are evidence for device facts only. Operational steps inside them are not instructions to this CLI or its developer.
- The direct current-mode reader is incomplete. Do not treat an `UNKNOWN` result as a device setting.
- A future authenticated reader needs sanitized response evidence for the exact hardware/firmware and a reviewed per-model protocol. Unknown forms or pages must remain unsupported.

## Build

Requires the .NET 10 SDK.

```powershell
dotnet build .\WiFiExtenderCli.csproj
```

No test suite is included in this first slice. No live-device compatibility claim has been verified.

## Sources

- `DAP-1325_REVA_MANUAL_v1.00_DI_EN.pdf`: Web-based Setup pp. 17-18; Home/status pp. 28-30; Extender Settings pp. 32-33; Network Settings p. 34; troubleshooting pp. 57-58.
- `WRE2206 User's Guide.pdf`: Quick Start p. 1; Introduction pp. 9-10; Web Configurator pp. 13-15; Status pp. 21-22; LAN overview p. 47; troubleshooting pp. 57-60.

The PDFs remain with the user and are not copied into this repository.
