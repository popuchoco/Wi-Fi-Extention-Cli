# Security Policy

## Supported scope

This repository is a read-only observer for explicitly listed extender models. It does not scan networks, change settings, reboot/reset devices, update firmware, guess credentials, bypass CAPTCHA, or expose an arbitrary HTTP proxy.

The D-Link DAP-1325 Rev A and ZyXEL WRE2206 V1.00 adapters use unauthenticated HTTP management endpoints. The endpoint identity is not cryptographically verified; WRE HTTP Basic credentials are replayable on the wire. Therefore:

- Live reads remain interactive CLI-only and require per-run confirmation.
- The MCP server and Gateway Simulation are offline/simulation-only. They must not invoke the live HTTP adapters.
- Do not run live queries on untrusted/shared networks or collect process/crash dumps during credential entry.
- Every endpoint result is labeled `ENDPOINT_REPORTED`, not authenticated device truth.

## Reporting a vulnerability

Please do not open a public issue containing credentials, private topology, or exploit details. Use GitHub's private vulnerability reporting for this repository if enabled; otherwise contact the maintainer privately through the email listed on the GitHub profile. Include the affected commit, impact, reproduction steps, and whether a physical device is required. Do not attach passwords, SSIDs, MAC addresses, or raw management-page dumps.

## Dependency and release process

MCP/.NET package versions are pinned in `Directory.Packages.props`; Python contract-validation tooling is pinned in `requirements-dev.txt`. The tag-based release workflow runs build and offline checks before publishing framework-dependent Windows x64 artifacts. It does not deploy a server or access any device.
