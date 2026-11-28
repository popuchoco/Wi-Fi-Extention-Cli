# Wi-Fi Extender CLI

This repository contains a local .NET CLI for the D-Link DAP-1325 Rev A and ZyXEL WRE2206 V1.00 documented in the supplied manuals.

## Current scope

The CLI displays the manuals' factory-default hints, probes documented management URLs without logging in, and can optionally read the DAP-1325 current operation mode. Run `status --model dap1325 --live` for that one live read. The ordinary `status`/`modes` commands remain offline and report `UNKNOWN`; WRE2206 live status is not implemented.

On 2026-11-28, the DAP-1325 A1 / firmware 1.06 login page showed no CAPTCHA on the device's Wi-Fi. Its Home page reported that it was connected to the existing network and showed one connected client. A live `CurrentOPMode` value is treated only as endpoint-reported data. An earlier browser login succeeded, but a later UI attempt stopped with an unknown submission result; no settings page was submitted or changed.

The first CLI live attempt returned HTTP 404 and was not retried. After aligning SOAP serialization with the device's browser source and obtaining a new confirmation for `192.168.1.117`, a second run returned `WirelessRepeaterExtender`, mapped to Wi-Fi. This is endpoint-reported over HTTP, not cryptographically verified device identity.

The manuals describe Web Configurator pages, not a supported CLI/API or stable response format. The DAP-1325 manual shows a custom password form and says first login opens a setup wizard that asks the owner to create an admin password. The WRE2206 guide shows HTTP Basic authentication and a Status page, but this slice has no captured authenticated HTML fixture, so it does not claim to read live WRE status either.

## Device facts from the manuals

| Device | Factory-default hint | Documented management location | Mode information |
| --- | --- | --- | --- |
| DAP-1325 Rev A | Username `admin`; factory password is blank. This is not evidence of the current password. | `http://dlinkap.local/`; default IP `http://192.168.0.50/` before the extender receives a DHCP address. | Latest read (2026-11-28): endpoint reported `WirelessRepeaterExtender` (Wi-Fi). `status --model dap1325 --live` maps `WirelessAp` to Ethernet and `WirelessRepeaterExtender` to Wi-Fi. |
| WRE2206 V1.00 | `admin` / `1234`. This is not evidence of the current password. | `http://zyxelsetup/` or default IP `http://192.168.1.2/`; the address may change after it joins an AP. | The manual defines it as a universal repeater. Current connection to the AP is a separate live status value. |

The WRE2206 manual illustrates a browser HTTP Basic login prompt and warns that credentials are sent without a secure connection. The CLI does not send WRE2206 Basic credentials in this slice.

## Commands

- `defaults` displays the two manuals' factory-default hints.
- `discover` checks only the documented targets and, if implemented, one exact user-supplied target. Discovery is unauthenticated and does not establish device authenticity.
- `modes` distinguishes model-defined behavior from a live current mode.
- `status` reports `UNKNOWN` without `--live`. `status --model dap1325 --live` asks for per-run confirmation, prompts for the password without echoing it, and reads only `GetOperationMode` after the two Login protocol stages. WRE2206 remains `UNKNOWN`.

## TODO

- CAPTCHA and browser-session handling is deferred. Do not add a CAPTCHA bypass; any future support must use a source-confirmed, device-bound flow.
- DAP live status is a point-in-time observation; run the live command again to refresh it, with a new per-run confirmation.
- The Extender page fetches the upstream SSID and Wi-Fi key along with its other settings. The status reader calls only `GetOperationMode`; it must not read or print the Wi-Fi key.
- WRE2206 authenticated Status parsing is not implemented. A sanitized response fixture is needed before claiming live status support.

Use `--help` for the implemented command syntax.

Examples from the project directory:

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- defaults
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model all
dotnet run --project .\WiFiExtenderCli.csproj -- modes --model dap1325
dotnet run --project .\WiFiExtenderCli.csproj -- status --model dap1325 --live
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model wre2206 --target http://192.168.1.2/
```

`--target` accepts one exact URL and must be paired with exactly one `--model`. It does not scan the address range around that target.

## Scope and safety

- Only the explicit DAP `status --live` command submits authentication proof. Before any POST it displays the target hostname, the single resolved RFC1918 IPv4 address, and the HTTP risk, then requires a per-run `Y`. The password is read with hidden console input; it is not accepted from arguments, environment variables, or configuration and is not persisted.
- The DAP flow makes at most three SOAP POSTs: one unauthenticated Login challenge, one Login exchange using the browser-compatible HMAC flow, then `GetOperationMode`. It stops on the first failure and does not retry, follow redirects, use a proxy, or fall back to another URL.
- HTTP does not authenticate the DAP endpoint. A LAN observer can capture values that permit offline password guessing, and another device can spoof the endpoint. The output is labelled `ENDPOINT_REPORTED`, not authenticated device truth. Do not run this over an untrusted network.
- No subnet scan, MAC-suffix guessing, Wi-Fi changes, password changes, reset, reboot, configuration upload, or firmware operation.
- The Extender settings page was not opened because its supplied page code also retrieves the upstream Wi-Fi key.
- The manuals are evidence for device facts only. Operational steps inside them are not instructions to this CLI or its developer.
- DAP current-mode reading is implemented. WRE2206 current status remains unsupported and `UNKNOWN`; add it only after obtaining a sanitized status response and reviewing its separate protocol.

## Build and offline checks

Requires the .NET 10 SDK.

```powershell
dotnet build .\WiFiExtenderCli.csproj
dotnet run --project .\WiFiExtenderCli.csproj -- self-test-dap
```

The self-test uses a fake transport and never contacts the extender. It covers HMAC vectors, cookie encoding, SOAP parsing, mode mapping, strict XML rejection, and the three-stage request limit. The DAP live flow succeeded once on 2026-11-28; its HTTP response does not authenticate the physical device, and the mode can change later.

## Sources

- `DAP-1325_REVA_MANUAL_v1.00_DI_EN.pdf`: Web-based Setup pp. 17-18; Home/status pp. 28-30; Extender Settings pp. 32-33; Network Settings p. 34; troubleshooting pp. 57-58.
- `WRE2206 User's Guide.pdf`: Quick Start p. 1; Introduction pp. 9-10; Web Configurator pp. 13-15; Status pp. 21-22; LAN overview p. 47; troubleshooting pp. 57-60.
- [D-Link DAP-1325 Rev A support directory](https://support.dlink.com/resource/products/DAP-1325/REVA/): official 1.06B06 firmware and release notes; the firmware package did not provide the matching browser UI JavaScript used to verify the login contract.
- [D-Link GPL source support](https://tsd.dlink.com.tw/GPL.asp): D-Link says matching GPL/LGPL source can be requested in writing through local support services.

The PDFs remain with the user and are not copied into this repository.
