# 發佈流程

## 版本規則

- 尚未宣告穩定 `1.0`；目前以 `0.x` 發佈候選/內部驗證版本管理。
- tag 使用 `vMAJOR.MINOR.PATCH`，tag 訊息需連到相應的 `CHANGELOG.md` 條目。
- schema 欄位的向後不相容變更必須增加主版本；一般新增 optional 欄位增加次版本。

## 自動化

推送 `v*` tag 會觸發 `.github/workflows/release.yml`：

1. 以鎖定的 .NET 10 SDK 建置 CLI、MCP host 和 MCP smoke-test client。
2. 跑 DAP/WRE 離線診斷、Gateway Simulation、JSON Schema example/runtime output 驗證和 MCP stdio tools/list/tools/call 整合測試。
3. 產生 Windows x64、framework-dependent 的 CLI 與 MCP host 壓縮檔。
4. 計算 SHA-256，將 artifacts 和 checksum 作為 GitHub Actions artifact 保存。

此流程不會部署到網關、不會接觸實體設備，也不會推送或公開 MCP server。正式遠端 MCP 部署仍需另做 TLS、OAuth/workload identity、設備 ACL、審計、速率限制與 egress allowlist 審核。

## 本機驗證

```powershell
dotnet build .\WiFiExtenderCli.csproj --configuration Release
dotnet build .\src\Hosts\Mcp\WiFiExtender.Mcp.csproj --configuration Release
dotnet build .\tests\McpIntegration\WiFiExtender.Mcp.IntegrationTests.csproj --configuration Release
dotnet run --project .\WiFiExtenderCli.csproj --configuration Release --no-build -- --self-test-dap
dotnet run --project .\WiFiExtenderCli.csproj --configuration Release --no-build -- --self-test-wre
dotnet run --project .\WiFiExtenderCli.csproj --configuration Release --no-build -- --self-test-gateway
python -m pip install -r .\requirements-dev.txt
python .\tests\validate_contracts.py
dotnet run --project .\tests\McpIntegration\WiFiExtender.Mcp.IntegrationTests.csproj --configuration Release --no-build -- .\src\Hosts\Mcp\bin\Release\net10.0\WiFiExtender.Mcp.dll
```
