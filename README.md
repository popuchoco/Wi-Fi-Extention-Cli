# Wi-Fi Extender CLI

這是供本機使用的 .NET 命令列工具，參考 D-Link DAP-1325 Rev A 與 ZyXEL WRE2206 V1.00 手冊，列出管理頁、手冊中的出廠帳密提示，並提供有限的唯讀探索。DAP-1325 可選擇讀取目前操作模式；WRE2206 的即時狀態尚未實作。

## 支援範圍

| 設備 | 手冊列出的管理位置 | 手冊中的出廠帳密提示 | 本工具的即時狀態 |
| --- | --- | --- | --- |
| D-Link DAP-1325 Rev A | `http://dlinkap.local/`；尚未取得 DHCP 位址時的預設位置為 `http://192.168.0.50/` | 帳號 `admin`；密碼空白。這只代表出廠提示，不代表目前密碼。 | `status --model dap1325 --live` 可讀取 `CurrentOPMode`，輸出標示 `ENDPOINT_REPORTED`。 |
| ZyXEL WRE2206 V1.00 | `http://zyxelsetup/`；預設位置 `http://192.168.1.2/`，加入上游 AP 後位址可能改變 | 帳號 `admin`；密碼 `1234`。這只代表出廠提示，不代表目前密碼。 | 未實作。手冊列的 Universal Repeater 是產品模式描述，不等於目前已連上上游 AP。 |

一般 `status` 與 `modes` 指令不會連設備；目前模式回報為 `UNKNOWN`。手冊記載的出廠帳密不會被自動拿來登入。

### DAP 登入名稱的大小寫

DAP 手冊的帳號提示是小寫 `admin`。但這台 A1／1.06 韌體的 `SOAPLogin` JavaScript 建立 HNAP Login 請求時使用大寫 `Admin`；一次成功的唯讀讀取也使用這個值。因此程式刻意在 HNAP 封包中保留精確的 `Admin`，不要依照手冊提示把它改成小寫。這是韌體前端行為的觀察結果，不是手冊對 API 的規格保證。

### 最近一次 DAP 觀察

2026-11-28，DAP 端點回報 `CurrentOPMode=WirelessRepeaterExtender`，CLI 對應顯示 `Wi-Fi`。這是當時透過 HTTP 取得的端點回覆，沒有驗證實體設備身分，模式之後也可能改變。

## 安裝需求

- Windows PowerShell 或其他可互動的本機終端機。
- .NET 10 SDK。

在專案目錄執行以下命令。若只要查手冊提示或離線模式資訊，不需要連接設備。

## 指令

```powershell
dotnet run --project .\WiFiExtenderCli.csproj -- defaults [--model all|dap1325|wre2206] [--json]
dotnet run --project .\WiFiExtenderCli.csproj -- modes [--model all|dap1325|wre2206] [--json]
dotnet run --project .\WiFiExtenderCli.csproj -- status [--model all|dap1325|wre2206] [--json]
dotnet run --project .\WiFiExtenderCli.csproj -- status --model dap1325 --live
dotnet run --project .\WiFiExtenderCli.csproj -- discover [--model all|dap1325|wre2206] [--json]
dotnet run --project .\WiFiExtenderCli.csproj -- discover --model wre2206 --target http://192.168.1.2/
```

`discover` 只對手冊列出的網址，或你明確指定的一個網址，送出未登入的 `GET /`。指定 `--target` 時必須同時選一個 `--model`；工具不會掃描其他位址。目標必須解析到唯一的 RFC1918 IPv4，並拒絕重新導向。

探索結果中的型號提示只是未驗證 HTML 文字的子字串比對。頁面註解或其他無關內容也可能造成誤判；同時出現兩個型號標記時不回報型號提示。提示不代表設備身分，也不會用來授權登入或判斷目前模式。

### DAP 唯讀即時讀取

`status --model dap1325 --live` 會：

1. 將 `dlinkap.local` 解析成唯一的 RFC1918 IPv4，並將請求固定送到該位址。
2. 顯示目標與 HTTP 風險，要求本次執行明確輸入 `Y`。
3. 以不回顯的互動式輸入讀取目前管理密碼。
4. 最多送出三個 HNAP POST：Login challenge、Login、`GetOperationMode`。失敗即停止，不重試。
5. 將 `WirelessAp` 對應為 `Ethernet`，將 `WirelessRepeaterExtender` 對應為 `Wi-Fi`。未知值會被拒絕。

此流程不使用 CAPTCHA、不接受密碼命令列參數／環境變數／設定檔、不保存密碼，也不讀取上游 Wi-Fi SSID 或密碼。若按 `Ctrl+C`，CLI 會取消 DNS、提示輸入或 HTTP 流程並以取消狀態結束；已開始的 HTTP 請求可能已送達設備，程式不會重試。

WRE2206 手冊中的管理頁使用 HTTP Basic 驗證，傳輸沒有 TLS 保護。此版本不會送出 WRE2206 帳密，也不解析它的 Status 頁。要支援即時 `To AP Connection` 狀態，仍需取得已遮蔽敏感資料的實際 Status 頁樣本並確認其協定。

## 安全與限制

- DAP 管理流程使用未加密 HTTP，且端點沒有密碼學身分驗證。區網觀察者可能取得可供離線猜測密碼的衍生 HMAC 資料；其他設備也可能偽裝端點。結果只代表 HTTP 端點回報，不是設備真實身分證明。
- 不要在不可信或共用的電腦／網路執行 DAP 即時讀取。執行期間不要擷取 process dump、crash dump，或使用 debugger、profiler、診斷追蹤；這些資料可能包含密碼或衍生認證材料。若不可避免地產生 dump，應依敏感憑證資料管控。
- 可變的密碼與衍生位元組緩衝區會盡力清除，但 .NET XML／HTTP 流程建立的 immutable string 無法可靠清除，可能留到記憶體回收，也可能出現在 dump。程式不宣稱可完整抹除記憶體中的秘密。
- 工具不會修改 Wi-Fi、管理密碼或設備設定；不會 reset、reboot、上傳設定或更新韌體，也不會掃描網段。
- DAP CAPTCHA 與瀏覽器工作階段處理列為 TODO；不會嘗試繞過 CAPTCHA。
- 手冊只作為設備資料來源；手冊中的操作步驟不會自動變成 CLI 執行指令。

## 建置與離線自我檢查

需要 .NET 10 SDK。自我檢查使用假傳輸，不會解析 DNS、連設備或讀取密碼。

```powershell
dotnet build .\WiFiExtenderCli.csproj
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-dap
```

`--self-test-dap` 是開發用離線診斷旗標，不是設備操作指令；`--help` 也會標示這項用途。

## 資料來源

- `DAP-1325_REVA_MANUAL_v1.00_DI_EN.pdf`：Web-based Setup 第 17–18 頁；Home／狀態第 28–30 頁；Extender Settings 第 32–33 頁；Network Settings 第 34 頁。
- `WRE2206 User's Guide.pdf`：Quick Start 第 1 頁；Introduction 第 9–10 頁；Web Configurator 第 13–15 頁；Status 第 21–22 頁；LAN overview 第 47 頁。
- [D-Link DAP-1325 Rev A 官方支援目錄](https://support.dlink.com/resource/products/DAP-1325/REVA/)：韌體 1.06B06 與發行說明。
- [D-Link GPL source support](https://tsd.dlink.com.tw/GPL.asp)：D-Link 提供的 GPL／LGPL 原始碼申請資訊。

兩份 PDF 由使用者保管，未複製到此 repo。
