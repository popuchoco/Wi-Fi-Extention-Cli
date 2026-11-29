# MCP Server 與智慧網路閘道整合規格

## 部署型態

### A. 本機 stdio（目前實作）

MCP Host 以子程序啟動 `WiFiExtender.Mcp`，透過 stdio 與 MCP server 溝通；目前 server 注入記憶體內 `GatewaySimulation`，只供離線契約/整合測試。MCP protocol 訊息走 stdin/stdout，診斷 log 一律寫 stderr。stdio 是本機程序邊界，不等於設備端點已驗證。live device adapter 尚未接入 MCP host。

### B. 閘道內 Streamable HTTP（後續部署）

由智慧網路閘道內的 MCP server 綁定受控介面，服務 NOC/Agent。僅部署於管理平面；要求 TLS、OAuth 2.1/網關工作負載身份、租戶與設備 ACL、審計、速率限制、請求大小限制、明確 Host/CORS 設定和 network egress allowlist。不可把舊 extender 管理頁直接暴露到 agent/公網，也不可將 MCP endpoint 反向代理成任意 HTTP。

目前 host 使用官方 .NET MCP SDK `ModelContextProtocol` 2.4.0 的 stdio/DI 套件，版本由 `Directory.Packages.props` 鎖定；HTTP transport 尚未實作。實作依據：[官方 C# SDK Getting Started](https://github.com/modelcontextprotocol/csharp-sdk/blob/main/docs/concepts/getting-started.md)、[Tools/structured content 文件](https://github.com/modelcontextprotocol/csharp-sdk/blob/main/docs/concepts/tools/tools.md)。MCP tool annotations 是 host UX 的風險提示，不是權限控制或安全邊界。

## Tools（v1）

只公開低變更面、以設備清冊為範圍的查詢；不註冊 write/configure/reboot/update/scan/任意 HTTP tools。

| Tool | 輸入 | 回傳 | 限制 |
| --- | --- | --- | --- |
| `wifi_list_devices` | 無 | 模擬清冊中的 `deviceId`、型號 | 已實作，回傳標記 `SIMULATED` |
| `wifi_get_device_status` | `deviceId` | `device-observation` v1 | 已實作；只接受模擬清冊 ID，不接受 IP/URL/credentials |
| `wifi_get_topology` | 無 | 模擬拓樸的標準化 observations | 已實作；關係標記 `SIMULATION` |
| `wifi_get_capabilities` | 可選 `deviceId` | 型號能力、支援範圍、資料新鮮度說明 | 下一階段；不表示端點已連線/已驗證 |

工具應宣告 `readOnlyHint: true`、`destructiveHint: false`。只有 domain 封閉且所有設備/關係都來自授權清冊時才宣告 `openWorldHint: false`；若 server 會對 LAN endpoint 發出 live request，該互動是 open-world，應如實標 `openWorldHint: true`。這些欄位只是提示，實際存取仍須由 server 內部 ACL/allowlist 強制執行。

### 工具處理流程

1. 驗證 schema 與已認證的 caller principal。
2. 由 inventory lookup `deviceId`，確認 site/tenant/設備 ACL、adapter 是否支援，以及部署政策是否允許 live read。
3. 選擇 controller/gateway connector 優先；僅當明確允許才呼叫 legacy adapter。
4. 執行超時、併發/速率限制與 endpoint pinning；取消時不自動重試。
5. 做輸出白名單與 schema validation，將原始 endpoint 文字視為不可信資料，不輸出 HTML/任意錯誤 body。
6. 回傳 observation 和 `source/trustLevel/observedAt/limitations`；log 僅記錄 caller、deviceId、操作、結果類別、耗時與 correlationId，不記密碼/頁面/headers。

## Resources（可選）

- `wifi://catalog/models`：靜態型號與能力目錄。
- `wifi://topology/v1/{siteId}`：授權站點的標準化拓樸快照。
- `wifi://devices/{deviceId}/status/latest`：最新已正規化狀態；回傳內容與 tool 一致，不額外含原始管理頁。

所有 URI 以 `deviceId/siteId` inventory key 查詢；URI 中不得嵌入 IP、hostname、username、密碼或查詢任意 URL 的參數。Resource 內容可能過期，必須含 `observedAt` 和 `freshness`。

MCP integration smoke test 以官方 .NET MCP client 啟動 stdio 子程序、列舉三個 tools、呼叫清冊/狀態/拓樸並驗證 unknown device 錯誤。測試固定選 `partial` scenario，不需要實體閘道；tool 結果包含 `SIMULATION`/`SIMULATED` 標記。

## 輸入/輸出範例

```json
{
  "name": "wifi_get_device_status",
  "arguments": {
    "deviceId": "site-a-extender-01",
    "maxAgeSeconds": 60
  }
}
```

成功的 `structuredContent` 必須符合 `contracts/device-observation.v1.schema.json`。未知 device、未授權、未支援與暫時不可用是不同的錯誤類別，不能以空 JSON 或偽造的斷線狀態掩飾。

在沒有實體閘道時，使用 `simulate-gateway --scenario healthy|partial --json` 產生 `SIMULATION` 來源 observation，測試資料契約與 agent 對新鮮度/未知狀態的處理。模擬值必須保留 `trustLevel=SIMULATED` 並明確標註離線生成，絕不可和 `GATEWAY_VERIFIED` 或真實量測混為一談。

## 憑證和舊設備的限制

- MCP tool 不接收明文帳密，也不接收讓 server 代為解析的秘密引用。
- 如部署政策允許背景 live read，憑證只能由 gateway/operator 預先配置在 OS/設備級秘密管理器；需最小權限、輪替與稽核，agent 不得讀回。
- 現有 WRE Basic over HTTP 和 DAP HNAP over HTTP 均沒有端點身份驗證。僅將帳密放入 vault 不能消除明文傳輸/假冒風險。
- 在可接受風險且有管理者明確啟用前，MCP 只提供 inventory/topology/capability/快取資料，不觸發 legacy live call。更嚴格部署應停用該 legacy adapter。

## 與閘道南向協定

MCP 是北向 AI/agent 的 context/tool 協定，並非設備管理協定。智慧閘道應由 `Gateway.Connectors` 接入其已驗證的 controller API/設備狀態服務，再共用 observation schema。除非產品需求明確且網關已具備 MCP client trust policy，不能要求每台 extender 跑 MCP，也不能讓設備直連 agent。
