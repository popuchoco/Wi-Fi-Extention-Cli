# Wi-Fi Extender CLI

這是供本機使用的 .NET 命令列工具，參考 D-Link DAP-1325 Rev A 與 ZyXEL WRE2206 V1.00 手冊，列出管理頁、手冊中的出廠帳密提示，並提供有限的唯讀探索。DAP-1325 可選擇讀取目前操作模式；WRE2206 可選擇讀取一組受限的狀態欄位。

## 專案目的與安全原則

本專案用於讀取智慧網路拓樸中已授權設備的狀態，觀察設備運作狀況，以利設備控管。基於 SECURITY 與最小權限原則，CLI 僅提供唯讀查詢，不支援修改使用者或設備設定，也不提供 Wi-Fi／管理密碼變更、重置、重新啟動、設定匯入或韌體更新等寫入操作。狀態輸出限於必要欄位，避免不必要地讀取或揭露設定資料，以降低意外變更及可能的資料外洩風險。

## 適用對象與網路環境

本專案是供本機終端機使用的純文字唯讀狀態觀察工具，主要針對 Wi-Fi 範圍擴展器（Repeater）與訊號延伸器（Extender）設計。它讀取設備管理頁提供的有限狀態，協助檢視既有設備運作情況；不是通用無線 AP 設定管理工具，也不會寫入設備設定。

即使電腦連在同一個路由器下的另一台 AP，管理頁仍可能因網路隔離或名稱解析範圍而無法讀取。同一個 SSID 或同一個上游網路不保證管理頁可達；請確認用戶端／AP 隔離、訪客網路、VLAN、ACL、防火牆，以及本機設備名稱解析等條件。管理頁能用瀏覽器透過 IP 開啟，也不代表 CLI 固定使用的設備名稱一定能解析。本工具不掃描網段；即時狀態流程要求設備名稱解析到唯一的 RFC1918 IPv4，解析或連線條件不符時會停止，不會自行改用其他位址。測試時應先確認執行電腦所在 AP 與設備管理網段之間的實際可達性。

隨著 Mesh 技術逐步成熟，部分傳統 Repeater／Extender 型號可能接近或進入 EOL 週期；實際支援狀態應以各廠商公告為準。本專案不判定設備是否 EOL。採用或維護這類設備時，應一併衡量涵蓋範圍、漫遊需求、管理頁可達性、韌體與安全更新支援、剩餘產品生命週期，以及是否適合規劃 Mesh 替代方案。

## 支援範圍

| 設備 | 手冊列出的管理位置 | 手冊中的出廠帳密提示 | 本工具的即時狀態 |
| --- | --- | --- | --- |
| D-Link DAP-1325 Rev A | `http://dlinkap.local/`；尚未取得 DHCP 位址時的預設位置為 `http://192.168.0.50/` | 帳號 `admin`；密碼空白。這只代表出廠提示，不代表目前密碼。 | `status --model dap1325 --live` 可讀取 `CurrentOPMode`，輸出標示 `ENDPOINT_REPORTED`。 |
| ZyXEL WRE2206 V1.00 | `http://zyxelsetup/`；預設位置 `http://192.168.1.2/`，加入上游 AP 後位址可能改變 | 帳號 `admin`；密碼 `1234`。這只代表出廠提示，不代表目前密碼。 | `status --model wre2206 --live` 可讀取韌體、運作時間、LAN IPv4／遮罩與上游連線狀態；當前操作模式固定顯示 `UNKNOWN`。 |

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
dotnet run --project .\WiFiExtenderCli.csproj -- status --model wre2206 --live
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

### WRE2206 唯讀即時讀取

`status --model wre2206 --live` 只執行以下受限流程：

1. 在三秒界限內解析固定主機名稱 `zyxelsetup`，計算所有相異 IPv4；結果必須恰好是一個 RFC1918 IPv4。零個、公開位址、loopback、多個／公私混合或只有 IPv6 都會在 HTTP 前停止。
2. 顯示精確主機名稱、固定 IPv4，以及未加密 HTTP Basic 的風險；必須為本次執行明確輸入 `Y`，才會進入帳號與密碼輸入。取消或其他輸入不會詢問帳密，也不會送 HTTP。
3. 每次執行都由使用者以可見輸入提供目前管理帳號，再以隱藏輸入提供目前管理密碼；空白帳號或含 `:` 的帳號會在 HTTP 前拒絕。帳號與密碼都不接受命令列參數、環境變數、設定檔或手冊中的出廠值作為預設／備援。
4. 請求 URI 固定為 `http://zyxelsetup/home.asp`；socket 連線回呼只允許 `zyxelsetup:80`，並直接連到步驟 1 固定的位址，驗證實際遠端端點一致。流程只送一次 `GET`，不重試、不跟隨重新導向、不使用 proxy、cookie、預設認證或自動解壓縮，HTTP 逾時三秒。
5. 只接受 HTTP 200 `text/html`，在讀取本文前拒絕其他狀態碼或型別；本文上限 256 KiB。解析器直接檢查位元組中的精確、唯一欄位格式，只容許欄位分隔處的 ASCII 空格、Tab、CR、LF，不執行 JavaScript，也不把整頁轉成字串。

輸出只包含 `/home.asp` 回報的韌體版本、運作時間、LAN IPv4、LAN 遮罩、上游連線狀態（`CONNECTED`／`DISCONNECTED`），以及固定的 `Current mode: UNKNOWN`。程式不請求或讀取 `wlan_s1.asp`；該頁是 AP Select 掃描結果，不是狀態來源。程式也不解析或輸出 SSID、Wi-Fi／RADIUS 金鑰或安全設定、任何 MAC、RSSI、掃描網路、用戶端／station 明細、原始本文或例外本文。`/home.asp` 完整回應本身仍包含 SSID 與用戶端資料；CLI 必須接收完整頁面才能讀取狀態欄位，之後只解析白名單欄位並盡力清除緩衝區。避免在執行期間產生 process dump、debugger／profiler 或診斷追蹤。`lan_mask_ap` 是 IP 值而非遮罩，故刻意不解析；`sysOPMode` 是固定 UI 常數，不能當作目前模式。

HTTP Basic 在未加密 HTTP 上是可重放的明文等價憑證，且端點沒有密碼學身分驗證；區網攻擊者可能攔取帳密或冒充設備。程式以可變字元／位元組處理執行時輸入的帳號與密碼，並盡力清除帳號、密碼、組合憑證與回應緩衝區，但 Base64 文字與 HTTP header 是不可變字串，無法可靠清除，可能存留到記憶體回收或出現在 dump／debugger／profiler／診斷資料中。

### 最近一次 WRE 實機讀取

2026-11-29，CLI 對一台 ZyXEL WRE2206 V1.00(AAVZ.4)C0 完成唯讀 `GET /home.asp`。未驗證端點回報韌體 `V1.00(AAVZ.4)C0`、LAN `192.168.1.2/255.255.255.0` 與上游 `CONNECTED`；目前操作模式仍為 `UNKNOWN`。這確認該次設備、韌體與網路環境的頁面格式可由目前解析器讀取，不代表其他個體、韌體版本或網路拓樸也已驗證，更不是設備身分證明。

該次環境中，`zyxelsetup` 透過區網名稱解析可解析至 `192.168.1.114`，但解析偶爾超過 CLI 的 3 秒期限；解析失敗時，CLI 會在收集帳密與送出 HTTP 前停止。不同 AP、VLAN、用戶端隔離與名稱解析政策可能造成不同結果。HTTP Basic 未加密及狀態頁完整回應含未輸出資料的風險，仍以上述安全限制為準。離線 fixture 測試也會持續驗證解析器拒絕格式漂移與非預期欄位。

## 安全與限制

- DAP 管理流程使用未加密 HTTP，且端點沒有密碼學身分驗證。區網觀察者可能取得可供離線猜測密碼的衍生 HMAC 資料；其他設備也可能偽裝端點。結果只代表 HTTP 端點回報，不是設備真實身分證明。
- WRE 管理流程使用未加密 HTTP Basic。它會送出可重放的明文等價憑證，端點也沒有密碼學身分驗證；區網觀察者可取得管理帳密，其他設備可冒充端點。只在受信任的本機與網路使用。
- 不要在不可信或共用的電腦／網路執行 DAP 即時讀取。執行期間不要擷取 process dump、crash dump，或使用 debugger、profiler、診斷追蹤；這些資料可能包含密碼或衍生認證材料。若不可避免地產生 dump，應依敏感憑證資料管控。
- 可變的帳號、密碼與衍生位元組緩衝區會盡力清除，但 .NET XML／HTTP 流程建立的 immutable string 無法可靠清除，可能留到記憶體回收，也可能出現在 dump。程式不宣稱可完整抹除記憶體中的秘密。
- 工具不會修改 Wi-Fi、管理密碼或設備設定；不會 reset、reboot、上傳設定或更新韌體，也不會掃描網段。
- DAP CAPTCHA 與瀏覽器工作階段處理列為 TODO；不會嘗試繞過 CAPTCHA。
- 手冊只作為設備資料來源；手冊中的操作步驟不會自動變成 CLI 執行指令。

## 建置與離線自我檢查

需要 .NET 10 SDK。自我檢查使用 fixture、假 DNS 與假 HTTP handler，不會執行真實 DNS、連設備或讀取互動式密碼。

```powershell
dotnet build .\WiFiExtenderCli.csproj
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-dap
dotnet run --project .\WiFiExtenderCli.csproj -- --self-test-wre
```

`--self-test-dap` 與 `--self-test-wre` 是開發用離線診斷旗標，不是設備操作指令；`--help` 也會標示這項用途。

## 資料來源

- `DAP-1325_REVA_MANUAL_v1.00_DI_EN.pdf`：Web-based Setup 第 17–18 頁；Home／狀態第 28–30 頁；Extender Settings 第 32–33 頁；Network Settings 第 34 頁。
- `WRE2206 User's Guide.pdf`：Quick Start 第 1 頁；Introduction 第 9–10 頁；Web Configurator 第 13–15 頁；Status 第 21–22 頁；LAN overview 第 47 頁。
- [D-Link DAP-1325 Rev A 官方支援目錄](https://support.dlink.com/resource/products/DAP-1325/REVA/)：韌體 1.06B06 與發行說明。
- [D-Link GPL source support](https://tsd.dlink.com.tw/GPL.asp)：D-Link 提供的 GPL／LGPL 原始碼申請資訊。

兩份 PDF 由使用者保管，未複製到此 repo。
