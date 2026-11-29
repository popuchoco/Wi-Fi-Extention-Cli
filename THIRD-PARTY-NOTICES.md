# Third-party notices

This project license applies only to material authored for Wi-Fi Extender CLI. It does not replace the license terms of third-party packages.

## MCP host runtime dependencies

The MCP host directly references the following NuGet packages:

- `ModelContextProtocol` 2.4.0 — Apache-2.0. The package's license is declared on [NuGet](https://www.nuget.org/packages/ModelContextProtocol/2.4.0); the Apache-2.0 license text is included in this distribution as `LICENSE`.
- `Microsoft.Extensions.Hosting` 10.0.15 — MIT. The package's license is declared on [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.Hosting/10.0.15). The upstream MIT notice is reproduced below.

Transitive NuGet dependencies remain under the licenses declared by their respective packages. The published MCP host is framework-dependent and does not bundle the .NET runtime. Python's `jsonschema` requirement is development/test tooling and is not included in runtime release artifacts.

### MIT License — .NET Foundation and Contributors

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
