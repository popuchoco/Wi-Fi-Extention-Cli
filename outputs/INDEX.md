# Outputs

This repository now contains the first modularization/product-spec pass:

- `src/Hosts/Cli` — CLI host
- `src/Core` — shared gateway/status domain contracts and read-only query service
- `src/Adapters/LegacyHttp` — isolated D-Link and ZyXEL legacy HTTP adapters
- `src/Gateway/Simulation` — in-memory smart-gateway/topology simulator (`healthy` and `partial` scenarios)
- `docs/` — architecture, product, and gateway/MCP integration specifications
- `contracts/device-observation.v1.schema.json` — versioned redacted observation contract
- `tests/validate_contracts.py` — JSON Schema validation for fixture and simulated output
- `.github/workflows/ci.yml` — build, offline diagnostics, and contract validation

There is not yet a release package or an MCP server implementation. Gateway scenarios are synthetic/in-memory; live reads remain interactive CLI operations.
