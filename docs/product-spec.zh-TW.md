# 產品規格：Wi-Fi Extender Observer

## 產品定位

供家庭實驗室、網路維運人員與智慧網路閘道使用的**唯讀狀態觀測元件**。先對已明確列入支援矩陣、可合法管理的 repeater/extender 回報有限狀態；再逐步抽成 adapter 與 MCP facade。不是通用網路掃描器、AP 管理平台或 Wi-Fi 設定工具。

## 目標使用者與情境

- 本機維運人員確認已知設備的韌體、運作時間、上游連線或操作模式。
- 網路閘道將控制器已知的 extender 狀態統一轉成 versioned observation。
- MCP Host/Agent 只讀取網關明確授權的設備狀態與拓樸，協助摘要、比較與診斷；agent 不拿到裝置帳密，不可自行選任意 LAN 目標。

## MVP 範圍

| 功能 | MVP 行為 | 狀態 |
| --- | --- | --- |
| DAP-1325 Rev A | 固定目標、互動確認、讀取端點回報的模式 | 已有 CLI；HTTP 身分未驗證，僅手動本機 |
| WRE2206 V1.00 | 固定目標、互動確認、讀取白名單狀態欄位 | 已有 CLI；HTTP Basic 風險，僅手動本機 |
| 離線指令 | 型號/文件能力/狀態說明，不連設備 | 已有 |
| 單一目標 discover | 對明確目標送未登入 GET /，不掃描 | 已有；未驗證提示僅供參考 |
| Adapter 專案邊界 | host 與舊 HTTP 驅動分離 | 本次完成 |
| Core query service | Inventory/status/topology 共用服務與 Gateway provider 介面 | 本次完成 |
| MCP stdio Server | `wifi_list_devices`, `wifi_get_device_status`, `wifi_get_topology`，僅模擬資料 | 本次完成；沒有實體網路 I/O |
| MCP stdio 整合測試 | 以官方 client 呼叫三個工具並驗證 unknown ID 錯誤 | 本次完成；CI 不需硬體 |
| 閘道離線模擬器 | 記憶體內產生健康/部分資料拓樸與標準 observation | 本次完成；不需要實體 gateway |
| 正式 JSON observation | 按契約版本輸出安全欄位 | 規格完成，待 service/API 實作 |
| 智慧網關 connector | 將閘道/控制器可信清冊轉換為標準 observation | 下一階段 |
| MCP Server | 只讀 tools/resources，沿用同一狀態 service | 規格完成；尚未接入非互動 live driver |

## 非目標與硬性禁止

- 不寫入設備設定、不 reset/reboot、不更新韌體、不嘗試 CAPTCHA/登入繞過。
- 不做網段掃描、設備猜測、憑證猜測、任意 URL/SSRF、任意 HTTP 方法或通用代理。
- 不把 factory-default credential hints 當成目前密碼或登入 fallback。
- 不將 SSID、密碼、MAC、用戶端清單、掃描結果、原始管理頁或認證 header 放入 CLI JSON、MCP 結果、log 或 telemetry。
- 不把「HTTP endpoint 回覆」等同「已驗證真實設備」。

## 產品化驗收門檻

### 發佈前

1. CI 必須 build 根 CLI 與 adapter 專案，執行兩組離線 fixture 自我測試；所有警告視為錯誤。
2. 每種 adapter 必須有模型/硬體版/韌體範圍、請求上限、字段白名單、錯誤分類與 fixture。
3. observation JSON 必須符合 `contracts/device-observation.v1.schema.json`；契約新增欄位須附向後相容測試。
4. live path 必須拒絕 redirect、非 RFC1918/多筆 DNS、超大回應、錯誤 content type、重複/歧義欄位；取消時不重試。
5. log/錯誤不得包含密碼、Base64 credential、頁面 body、MAC、SSID 或完整 Authorization header。
6. Release notes 必須列支援矩陣、風險、已知限制、變更內容；tag 使用 SemVer，部署包附 checksum 與 SPDX/SBOM（正式自動發佈階段）。

### v1.0 建議支援服務等級

- 本機互動 CLI；.NET 10；Windows 先行，其他平台以測試矩陣確認後標記支援。
- 不承諾舊設備 endpoint 的可用性、韌體相容或端點身份；`UNKNOWN`/`UNAVAILABLE` 是合法輸出。
- MCP gateway integration 在通過部署安全檢核前不承諾遠端舊設備讀取。

## 五個自動執行里程碑

1. **M1 — 模組底座/契約/離線模擬 ✅**：拆出 CLI Host、Legacy HTTP Adapter、Gateway Simulation；建立 observation v1 schema、`healthy`/`partial` 模擬情境和 CI 離線驗證。
2. **M2 — Core/Connector 邊界 ✅**：建立共用 domain/application service 與 `IGatewayStatusProvider`；CLI 與 simulation 都經同一 service，測試清冊查詢、拓樸關聯、未知/過期狀態、無效 ID 和重複 ID。
3. **M3 — MCP stdio Server ✅**：使用官方 .NET MCP SDK，僅以模擬資料提供 `wifi_list_devices`、`wifi_get_device_status`、`wifi_get_topology` 等唯讀工具；不連實體設備。
4. **M4 — MCP/契約整合測試 ✅**：以本機 stdio client/fixture 驗證 tools/list、tools/call、輸出 schema、錯誤與部分資料；MCP 沒有任何寫入/任意 URL 工具。CI 將 MCP tool 輸出的 topology JSON 另送 JSON Schema validator。
5. **M5 — 發佈與維運就緒 ✅**：整理版本/套件/安裝文件、CI、安全政策和 tag-triggered Windows x64 packaging workflow；Streamable HTTP 只留部署規格，需日後完成身分驗證/ACL/審計檢查後才能啟用。

五個里程碑各自以獨立 commit 完成，後續維護修正另行提交；目前成果已推送至 GitHub `main`。缺少實體閘道不會阻擋 M1–M4，所有 gateway/MCP 驗證都用 `SIMULATION` 來源的離線資料。非阻斷的架構觀察與延後決策記錄於[架構規格](architecture.zh-TW.md#持續觀察非阻斷)。
