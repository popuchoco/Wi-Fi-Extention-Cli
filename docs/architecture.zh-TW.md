# 架構規格：Wi-Fi Extender Observer

## 1. 目標與邊界

將目前的本機唯讀 CLI 演進為可嵌入智慧網路閘道、可由 MCP Host 呼叫的「網路設備狀態觀測器」。本產品的可信輸出是**有來源、時間與信任等級的觀測值**，不是設備身分證明，也不宣稱代表絕對真實狀態。

產品仍維持唯讀：不變更設定、不重開機、不重置、不更新韌體、不掃描網段、不讀取 Wi-Fi 密碼／SSID／用戶端清單。設備支援必須依型號、硬體版、韌體版逐項列明，不以「通用 AP 管理」宣稱相容性。

## 2. 分層與責任

```text
CLI Host ───────────────┐
Gateway Connector ──────┼── Application / Status Service
MCP Server Host ────────┘              │
                                       ├── Device Inventory + Policy
                                       ├── Normalized Observation Contract (v1)
                                       └── Adapter Registry
                                            ├── D-Link DAP-1325 Rev A (legacy HTTP/HNAP)
                                            └── ZyXEL WRE2206 V1.00 (legacy HTTP)
```

| 模組 | 責任 | 不應承擔 |
| --- | --- | --- |
| `Core`（本次完成） | 網關 snapshot/domain contract、唯讀 inventory/status/topology query service、required 欄位與狀態值、uptime、ID 格式/唯一性驗證 | HTTP、MCP、終端機互動 |
| `Adapters.LegacyHttp`（本次拆出） | 型號專屬解析、固定端點解析與釘選、回應大小/內容限制 | 任意目標、掃描、跨型號推測、原始頁面輸出 |
| `Gateway.Simulation`（本次新增） | 以記憶體 fixture 模擬閘道、拓樸、正常/部分資料兩種情境 | 實體網路 I/O、模擬資料冒充實機 telemetry |
| `Hosts.Cli`（本次整理） | CLI entry/參數解析、`LiveStatusCommand`、`DeviceDiscoveryCommand`、`GatewaySimulationCommand`、互動確認與呈現 | 直接實作設備協定 |
| `Hosts.Mcp`（本次加入） | MCP stdio host 與唯讀 tools；目前注入 simulation provider | 解析 HTML/HNAP、持有另一套設備邏輯、連線真實 gateway |
| `Gateway.Connectors`（規格階段） | 接入閘道既有設備清冊、控制器 API 或標準化狀態服務 | 從閘道任意發起網路探測 |

本次程式碼已將 CLI host、MCP host、Core、legacy HTTP adapters 和純記憶體 Gateway Simulation 拆成獨立 .NET 專案；CLI entry 將 live status、discovery、simulation 命令分派到獨立 handler，CLI 與 MCP tools 均經共用 `GatewayStatusService`/`IGatewayStatusProvider`。Core service 會在每次查詢時驗證 snapshot 的必要欄位、合法狀態、uptime 範圍與 device ID 唯一性，因此 simulation 和未來 provider 共用相同防線。現有自我測試仍由 CLI 專案載入，後續再改為獨立測試專案。模擬器不建立 `HttpClient`、不查 DNS、不使用帳密。MCP host 目前固定只接 simulation provider，不會透過 MCP 觸發 CLI 的 live read。

本機模擬指令：`dotnet run --project .\WiFiExtenderCli.csproj -- simulate-gateway --scenario healthy|partial --json`。`--self-test-gateway` 固定使用注入時間與記憶體資料，供無實機時執行離線驗證。

## 3. 智慧網路拓樸與閘道接法

```text
Repeater / Extender
        │ vendor protocol / supported controller API
        ▼
Management VLAN ──► Gateway Adapter ──► Normalized Status Service
                                           │
                              ┌────────────┴────────────┐
                              ▼                         ▼
                         Gateway REST              Gateway MCP Server
                         (可選)                     (stdio 或受控 HTTP)
                              │                         │
                              └────── NOC / MCP Host ───┘
```

1. **優先走閘道既有控制器介面。** 若網關已具備設備清冊/狀態 API，新增 connector 將其轉成此專案的 observation schema；不要再從閘道繞過廠商控制器、直接向終端設備做同一個查詢。
2. **無控制器 API 才使用單機 adapter。** 由受管理 agent 僅連到管理清冊中已登錄的設備。現有兩款設備只使用固定 hostname、單一 RFC1918 IPv4、固定管理路徑與嚴格回應解析；此限制不能為了「智慧拓樸」而放寬成任意 URL/網段掃描。
3. **拓樸為閘道提供的資料，不是由本 CLI 推導。** 以穩定的 `deviceId` 關聯 `upstreamDeviceId`、`siteId`、`parentLink`；不得用 MAC/SSID 當對外識別值。沒有可信來源時回報 `UNKNOWN`，不根據 IP 相鄰或型號猜測父子關係。
4. **北向介面與南向 driver 分離。** REST、MCP、CLI 共用同一個狀態服務及政策；它們不各自實作設備登入。MCP 應是網關狀態 API 的薄 facade，不能成為一個把任意 LLM 請求代理到 LAN 的通用 HTTP 工具。
5. **本機 HTTP 舊設備的產品限制。** DAP/WRE 現行管理頁使用未加密 HTTP，端點未做密碼學身分驗證；WRE Basic 認證等同可重放明文憑證。故不得把現有互動式 CLI 改成自動化/遠端 MCP live query。先有明確的網關授權、受保護的秘密儲存、每設備 ACL 和風險接受流程，仍須將結果標成 `ENDPOINT_REPORTED`；若產品部署政策要求身份驗證，則應直接將這兩款 adapter 限為手動本機使用。

## 4. Adapter 契約（目標）

```csharp
public interface IDeviceStatusAdapter
{
    string AdapterId { get; }
    IReadOnlyCollection<DeviceCapability> Capabilities { get; }
    Task<DeviceObservation> ReadStatusAsync(
        ManagedDevice device,
        CancellationToken cancellationToken);
}
```

- `ManagedDevice` 由清冊載入並通過政策檢查，不由呼叫端直接傳 IP/URL。
- 每個 adapter 宣告明確的型號/硬體/韌體支援範圍、請求數上限、超時、允許欄位及失敗碼。
- `ReadStatusAsync` 不接收「操作命令」或任意 HTTP 方法/路徑；其唯一副作用是受限讀取。
- adapter 回傳 `DeviceObservation`，而非原始 HTTP response、HTML、header、cookie、密碼或 challenge 資料。
- 每次網路請求不自動重試；逾時/取消時回傳明確失敗，不回傳舊值冒充即時值。

## 5. 狀態和信任語義

- `observedAt`：取得資料的 UTC 時間；`freshness` 表示新鮮度，不能用快取時間偽裝成設備觀測時間。
- `trustLevel=ENDPOINT_REPORTED`：來自未驗證的設備端點。不是 `verified=true`。
- `trustLevel=GATEWAY_VERIFIED`：只在受信閘道已驗證設備/控制器身分且該信任鏈記錄於部署文件後使用。
- `UNKNOWN`：設備/韌體未回報或證據不足；不得以靜態 UI 常數補值。WRE 的 `sysOPMode=2` 仍不得用作目前模式。
- `UNAVAILABLE`：此次未取得資料；與 `DISCONNECTED`（設備明確回報斷線）不同。
- `DEGRADED`：只在產品健康規則明確定義且有證據時使用。單一網路請求失敗不能自行等同設備故障。

## 6. 相容性與版本策略

- 對外 JSON 契約採 `schemaVersion: "1.0.0"`、RFC 3339 UTC 時間，欄位只向後相容地新增；刪欄/改語義升主版本。
- adapter ID 採穩定字串，例如 `dlink.dap1325-reva.legacy-http`；硬體版與韌體範圍不是模糊 wildcard。
- 新設備支援必須附上 fixture 測試、欄位證據來源、限制和韌體版本矩陣。實機觀測需記錄測試日期與網路拓樸，不能視為廠商正式 API 規格。
- MCP 工具名稱/輸入輸出是公開 API；只可在次版本增加可選欄位/工具，重大語義變更以 server/toolset 版本公告。

## 持續觀察（非阻斷）

1. **Live 與 normalized observation 的轉換層：**目前 live CLI 仍以互動方式輸出設備專屬文字；simulation/MCP 則使用 `DeviceObservation` 與 v1 schema。這是現階段的刻意邊界。若未來要讓 live 結果輸出契約，應在 adapter/service 邊界新增轉換層並帶上來源、信任等級與限制，不要把 CLI 文字輸出直接當成結構化證據；互動確認與既有安全限制不變。
2. **Core 與 JSON Schema 同步：**必要欄位、長度、狀態值目前同時由 Core 驗證與 JSON Schema 描述。新增/變更欄位時必須同步更新兩者與 fixture/CI 驗證；目前保留 Python Schema validator，不為純 .NET 執行環境額外引入驗證器。
3. **Observation ID 的生命週期：**MCP `ToObservation` 目前在輸出轉換時產生新 GUID，對合成資料可接受。若接入真實觀測，應由取得/正規化觀測的 provider 或 service 建立一次 ID，並讓 CLI/MCP 等呈現層沿用；是否跨重複讀取維持相同 ID，需依觀測時間與去重需求另定。
4. **CLI 命令註冊：**`Program.cs` 已把 live、discovery、simulation 執行流程分派到獨立 handler，但仍負責參數解析、選項檢查與 model 選擇。若命令數持續增加，再抽成 declarative command registry/parser；目前不阻擋發佈。
5. **Legacy HTTP 安全性：**後續拆分仍須保留固定 hostname/路徑、唯一 RFC1918 IPv4 與 IP pinning、拒絕 redirect、不重試、互動確認及秘密緩衝區 best-effort 清除；需以現有離線測試防止回歸。
