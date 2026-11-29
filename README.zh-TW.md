# Wi-Fi Extender CLI

[English](README.md) | 繁體中文

本機使用的 .NET 命令列工具，針對 D-Link DAP-1325 Rev A 與 ZyXEL WRE2206 V1.00 提供有限的唯讀狀態查詢。
僅讀取管理頁回報的必要欄位，不修改使用者或設備設定、不掃描網段，也不是通用 AP 管理工具。
一般查詢不連線設備；`--live` 才會存取管理頁，並要求互動確認與帳密輸入。

## 產品架構

Repo 現已分成 CLI、Core、Legacy HTTP Adapter、Gateway Simulation 與 MCP Host 專案。詳見[架構規格](docs/architecture.zh-TW.md)、[產品規格](docs/product-spec.zh-TW.md)、[閘道/MCP 整合規格](docs/mcp-gateway-integration.zh-TW.md)、[發佈流程](docs/release-process.zh-TW.md)、[安全政策](SECURITY.md)，以及版本化的[設備觀測 JSON Schema](contracts/device-observation.v1.schema.json)。

MCP stdio Server 已完成，但目前只提供模擬資料，不會執行非互動的實機查詢。支援設備的管理端點使用未驗證 HTTP，因此即時讀取仍限於明確 opt-in 的互動式 CLI。

不需要實體閘道即可使用記憶體內模擬器；它不會開啟網路連線，也不會查詢實機：

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- simulate-gateway --scenario healthy --json
dotnet run --project .\WiFiExtenderCli.csproj -- simulate-gateway --scenario partial --json
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-gateway
```

另提供 MCP stdio Server，目前同樣只讀取模擬資料，不開啟 HTTP Listener，也不連線閘道/設備：

```powershell
$env:WIFI_EXTENDER_SIMULATION_SCENARIO = "partial"
dotnet run --project .\src\Hosts\Mcp\WiFiExtender.Mcp.csproj
```

請由支援 stdio 的 MCP Host 啟動此命令；直接執行時會等待 MCP protocol 訊息。

MCP 整合自我測試會以子程序啟動這個 Server，透過 stdio 驗證 tool discovery/call，全程只用模擬資料：

```powershell
dotnet run --project .\tests\McpIntegration\WiFiExtender.Mcp.IntegrationTests.csproj -- .\src\Hosts\Mcp\bin\Debug\net10.0\WiFiExtender.Mcp.dll
```

## 快速開始

需求：Windows PowerShell 或其他可互動的本機終端機，以及 .NET 10 SDK。

```powershell
# 查詢手冊列出的出廠帳密提示
dotnet run --project .\WiFiExtenderCli.csproj -- defaults [--model all|dap1325|wre2206]

# 查詢支援模式與目前離線狀態
dotnet run --project .\WiFiExtenderCli.csproj -- modes [--model all|dap1325|wre2206]
dotnet run --project .\WiFiExtenderCli.csproj -- status [--model all|dap1325|wre2206]

# 互動確認後唯讀讀取設備
dotnet run --project .\WiFiExtenderCli.csproj -- status --model dap1325 --live
dotnet run --project .\WiFiExtenderCli.csproj -- status --model wre2206 --live
```

`defaults` 顯示的是手冊出廠提示，不代表目前帳密；即時讀取不會自動使用這些值。`--live` 需要可達設備管理頁，會先顯示風險並要求本次確認。

其他唯讀探索指令：

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- discover [--model all|dap1325|wre2206] [--json]
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model wre2206 --target http://192.168.1.2/
```

`discover` 對手冊列出的網址或明確指定的一個網址送未登入 `GET /`；不掃描網段。指定 `--target` 時必須選一個型號，網址須解析到唯一 RFC1918 IPv4，且不接受重新導向。

## 支援範圍

| 設備 | 手冊列出的管理位置 | 手冊中的出廠帳密提示 | 即時狀態輸出 |
| --- | --- | --- | --- |
| D-Link DAP-1325 Rev A | `http://dlinkap.local/`；預設 `http://192.168.0.50/` | `admin`／空白密碼；僅供參考 | 讀取 `CurrentOPMode`，標示 `ENDPOINT_REPORTED`；可對應 Ethernet／Wi-Fi |
| ZyXEL WRE2206 V1.00 | `http://zyxelsetup/`；預設 `http://192.168.1.2/`，加入上游 AP 後可能改變 | `admin`／`1234`；僅供參考 | 韌體、運作時間、LAN IPv4／遮罩、上游連線；模式固定 `UNKNOWN` |

## 即時讀取行為

| 設備 | 請求上限 | 讀取欄位 | 模式判讀 |
| --- | --- | --- | --- |
| DAP-1325 | 最多 3 個 HNAP POST：challenge、login、`GetOperationMode`；不重試 | 操作模式 | `WirelessAp` → `Ethernet`；`WirelessRepeaterExtender` → `Wi-Fi` |
| WRE2206 | 1 個 `GET /home.asp`；不重試 | 韌體、運作時間、LAN IPv4／遮罩、上游連線狀態 | 固定 `UNKNOWN`；韌體中的 `sysOPMode=2` 是 UI 常數 |

### DAP-1325

- 固定解析 `dlinkap.local`，必須得到唯一 RFC1918 IPv4；顯示目標與 HTTP 風險後，使用者輸入 `Y` 才會提示隱藏密碼。
- 依 DAP 韌體前端行為，HNAP 使用大寫帳號 `Admin`；手冊的出廠帳號提示是小寫 `admin`。這是韌體行為觀察，不是 API 規格保證。
- 不使用 CAPTCHA、不讀取上游 Wi-Fi SSID／密碼。`Ctrl+C` 可取消 DNS、輸入或 HTTP 流程；已送出的請求不會重試。

### WRE2206

- 固定解析 `zyxelsetup`，3 秒內必須得到唯一 RFC1918 IPv4；連線固定釘選該 IP 與 `zyxelsetup:80`。
- 顯示 HTTP Basic 風險並經 `Y` 確認後，使用者可見輸入帳號、隱藏輸入密碼；空白帳號或含 `:` 的帳號在 HTTP 前拒絕。帳密不接受命令列、環境變數、設定檔或出廠值作為預設／備援。
- 只接受 HTTP 200 `text/html`，回應本文上限 256 KiB。解析器只接受精確且唯一的欄位與明確的 ASCII 空格、Tab、CR、LF 分隔；不執行 JavaScript，也不輸出原始頁面或錯誤本文。
- 輸出白名單不含 SSID、Wi-Fi／RADIUS 金鑰、安全設定、MAC、RSSI、掃描網路或用戶端明細。完整 `/home.asp` 回應仍含 SSID 與用戶端資訊，程式需接收該頁才能讀取狀態。

## 已知實機觀察

以下為特定日期、單一設備與網路環境的觀察，不代表其他設備個體、韌體版本或網路拓樸。

- **DAP-1325，2026-11-28：** HTTP 端點回報 `CurrentOPMode=WirelessRepeaterExtender`，CLI 顯示 `Wi-Fi`。端點身分未驗證。
- **WRE2206，2026-11-29：** 韌體 `V1.00(AAVZ.4)C0`；端點回報 LAN `192.168.1.2/255.255.255.0`、上游 `CONNECTED`。操作模式仍為 `UNKNOWN`。首次讀取發現 LAN 欄位使用換行縮排，更新解析器後成功讀取。
- WRE 測試環境中，`zyxelsetup` 透過區網名稱解析到 `192.168.1.114`，但解析偶爾超過 3 秒期限；超時時 CLI 在帳密輸入與 HTTP 請求前停止。

## 安全與限制

- **設備身分不受驗證：** DAP 與 WRE 都使用未加密 HTTP，端點沒有密碼學身分驗證；同網段設備可能觀察流量或偽冒管理頁。輸出是未驗證端點回報，不是設備身分或真實狀態的證明。
- **DAP 認證風險：** HNAP 衍生認證資料可供離線猜測密碼。CAPTCHA 與瀏覽器工作階段處理列為 TODO；CLI 不嘗試繞過 CAPTCHA。
- **WRE 認證風險：** HTTP Basic 在 HTTP 上相當於可重放的明文憑證；不要在不可信或共用的電腦／網路執行。
- **記憶體風險：** 可變的帳號、密碼與衍生緩衝區會盡力清除，但 .NET 建立的 immutable Base64、HTTP header 或 XML 字串無法可靠清除。避免 process／crash dump、debugger、profiler 與診斷追蹤；程式不宣稱能完整抹除記憶體中的秘密。
- 工具不修改 Wi-Fi、管理密碼或其他設定，不 reset／reboot、不匯入或上傳設定、不更新韌體、不掃描網段，也不自動用出廠帳密登入。
- WRE `sysOPMode` 是固定 UI 常數，因此不作為實際模式來源。解析錯誤訊息刻意保持通用，不回傳頁面原文。
- `discover` 的型號提示使用未驗證 HTML 字串比對，可能誤判；僅供參考，不用於登入、授權或模式判定。

## 網路環境與設備適用性

連在同一台路由器下的另一個 AP，不保證管理頁可達。用戶端／AP 隔離、訪客網路、VLAN、ACL、防火牆與本機名稱解析都可能阻擋存取；瀏覽器用 IP 能開頁，也不代表 CLI 固定使用的設備名稱可解析。即時流程不接受任意目標 IP，請先確認執行電腦所在 AP 與設備管理網段之間的實際可達性。

隨 Mesh 技術逐步成熟，部分傳統 Repeater／Extender 可能接近 EOL；實際支援狀態以廠商公告為準。本工具不判定設備 EOL，使用時應衡量涵蓋範圍、漫遊需求、韌體安全支援及是否規劃 Mesh 替代方案。

## 建置與離線測試

```powershell
dotnet build .\WiFiExtenderCli.csproj
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-dap
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-wre
```

離線自我檢查使用 fixture、假 DNS 與假 HTTP handler，不連設備、不讀互動式密碼。`--self-test-dap` 與 `--self-test-wre` 是開發診斷旗標，不是設備操作指令。

GitHub Actions 會使用 .NET 10 建置 CLI/Adapter 專案並執行以上兩組離線檢查。
另外會執行 Gateway Simulation 自我測試；三組離線測試皆使用 fixture，不接觸實體設備。

## 資料來源

- `DAP-1325_REVA_MANUAL_v1.00_DI_EN.pdf`：Web-based Setup 第 17–18 頁；Home／狀態第 28–30 頁；Extender Settings 第 32–33 頁；Network Settings 第 34 頁。
- `WRE2206 User's Guide.pdf`：Quick Start 第 1 頁；Introduction 第 9–10 頁；Web Configurator 第 13–15 頁；Status 第 21–22 頁；LAN overview 第 47 頁。
- [D-Link DAP-1325 Rev A 官方支援目錄](https://support.dlink.com/resource/products/DAP-1325/REVA/)：韌體 1.06B06 與發行說明。
- [D-Link GPL source support](https://tsd.dlink.com.tw/GPL.asp)：D-Link 提供的 GPL／LGPL 原始碼申請資訊。

兩份 PDF 由使用者保管，未複製到此 repo。

## 授權

本專案自行撰寫的原始碼與文件採 Apache-2.0 授權，詳見 [LICENSE](LICENSE) 與 [NOTICE](NOTICE)。第三方相依套件仍依各自授權條款使用，不因本專案授權而重新授權；MCP Host 的直接套件相依資訊列於 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
