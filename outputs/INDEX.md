# Outputs

This repository now contains the first modularization/product-spec pass:

- `src/Hosts/Cli` — CLI host
- `src/Core` — shared gateway/status domain contracts and read-only query service
- `src/Adapters/LegacyHttp` — isolated D-Link and ZyXEL legacy HTTP adapters
- `src/Gateway/Simulation` — in-memory smart-gateway/topology simulator (`healthy` and `partial` scenarios)
- `src/Hosts/Mcp` — stdio MCP server over simulated data only
- `tests/McpIntegration` — stdio client smoke tests against the simulated MCP server
- `docs/` — architecture, product, and gateway/MCP integration specifications
- `docs/release-process.zh-TW.md`, `SECURITY.md`, `CHANGELOG.md` — release/security lifecycle
- `Directory.Packages.props`, `global.json`, `requirements-dev.txt` — pinned toolchain and dependency versions
- `contracts/device-observation.v1.schema.json` — versioned redacted observation contract
- `tests/validate_contracts.py` — JSON Schema validation for fixture and simulated output
- `.github/workflows/ci.yml` — build, offline diagnostics, and contract validation

There is not yet a release package. A tag-triggered packaging workflow is prepared. The MCP server is intentionally simulation-only; live reads remain interactive CLI operations. CI exercises tools over an actual child-process stdio session without physical hardware.
