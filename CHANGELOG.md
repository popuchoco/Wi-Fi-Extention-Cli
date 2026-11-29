# Changelog

Notable project changes are recorded here. This repository is not yet declaring a stable 1.0 release.

## Unreleased — productization milestones

### Added

- Modular CLI, Core, legacy HTTP adapter, simulation gateway, and MCP stdio host boundaries.
- Versioned `device-observation` v1 JSON Schema and sample observations.
- In-memory `healthy` and `partial` gateway scenarios for development without physical hardware.
- Read-only MCP tools over simulation data and stdio client integration checks.
- CI validation for offline adapter checks, generated simulation output, MCP tool discovery/calls, and contract examples.
- A tag-triggered Windows x64 packaging workflow and security policy.
- Core snapshot validation for required fields, v1 status values, identifier format/uniqueness, and non-negative uptime.
- Separate CLI command handlers for legacy live reads, discovery probes, and offline gateway simulation.
- A prominent README callout clarifying the MCP/simulation-only boundary and preserving single-environment device observations.

### Security and scope

- MCP has no live-device/network adapter; the existing CLI live reads remain interactive and opt-in.
- Simulated values use `source=SIMULATION` and `trustLevel=SIMULATED` and are not real telemetry.
