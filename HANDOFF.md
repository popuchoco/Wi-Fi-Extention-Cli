# HANDOFF

## 2026-11-27 23:53 | codex
- 做了：確認 GitHub 指定倉庫為空；讀取 DAP-1325 Rev A 與 WRE2206 手冊；完成唯讀安全審查與兩輪計畫審查。兩輪 REVISE 後已裁定：移除 MAC 尾碼探索；S1 不送登入資料；DAP-1325 狀態讀取暫停，等待精確韌體／頁面證據。
- 產出：（待補）
- 下一步／未完：建立本機 .NET CLI；安全探索管理網址與出廠預設值；WRE2206 狀態讀取只作實驗性、回退 UNKNOWN；取得 DAP-1325 管理頁證據後再實作直接狀態讀取；之後才同步 GitHub。
- 風險或坑：手冊只描述 Web UI；HTTP 未加密；不得自動猜測或提交登入表單。DAP 首次登入會進設定精靈。完整設備狀態讀取尚未驗證。
## 2026-11-28 00:02 | codex
- 做了：完成 S1 本機 .NET CLI 的手冊預設值、模式能力說明與受限唯讀 URL 探測；以 .NET 10 SDK 編譯成功（0 警告、0 錯誤）。
- 產出：`WiFiExtenderCli.csproj`、`Program.cs`、`README.md`、`.gitignore`、`outputs/INDEX.md`；來源 ZIP 放在當前工作階段的 outputs。
- 下一步／未完：將明確標示為 S1 的程式與限制記錄到指定 GitHub；要完成直接讀取兩台設備的當前模式，需依其實際韌體提供清理後的登入／狀態頁 HTML 證據。
- 風險或坑：本階段不送出帳密、不登入、不改設定；current mode 仍是 UNKNOWN。沒有執行測試，也沒有連線設備。
## 2026-11-28 00:04 | codex
- 做了：完成本機 source ZIP 並檢查 ZIP 內路徑皆為 `/`；`dotnet build` 成功，0 警告、0 錯誤；未新增或執行測試。
- 產出：`../new-chat/outputs/Wi-Fi-Extender-Cli-S1.zip`；GitHub API 寫入回 403，`gh auth status` 顯示現有登入憑證無效，因此沒有遠端寫入。
- 下一步／未完：待 GitHub 寫入權限恢復後，將已審查的 S1 記錄到 `main`；待取得兩台設備的精確韌體版本及清理後的登入／狀態頁 HTML，才能實作直接讀取當前模式。
- 風險或坑：CLI 只做已記載網址的未登入 GET；模式均顯示 UNKNOWN。沒有設備連線，也沒有真機相容性證據。

## 2026-11-28 00:20 | codex
- 做了：依使用者授權將本機提交作者更新為 `P.Choco <dgitg5266@gmail.com>`。OpenSSL TLS backend 可連接 GitHub，但 `gh auth status -h github.com` 仍回報 token invalid；遠端 `main` 仍為空，推送未完成。
- 產出：本機 `main` 根提交待推送；來源 ZIP 將隨本紀錄更新。
- 下一步／未完：使用者在執行過登入的同一 PowerShell 視窗核對 `gh auth status -h github.com`。取得有效登入後，執行 `git -c http.sslBackend=openssl push --set-upstream origin main`，並以遠端 SHA 核對。
- 風險或坑：Git 預設 Schannel 回報 `SEC_E_NO_CREDENTIALS`；OpenSSL 僅解決 TLS 連線，不能繞過無效 token。沒有任何遠端寫入。

## 2026-11-28 01:00 | codex
- 做了：取得 DAP-1325 Home 頁畫面證據：HW A1、FW 1.06、已連線現有網路、連線用戶 2。使用者另回報增強模式已啟用，但 Extender/Network 頁尚未驗證。Codex shell 對 dlinkap.local 的 HTTP GET 逾時、SSH 22 不通。查閱 D-Link 官方 1.06 發行說明與安全公告；嘗試從官方來源取得 FW zip，但 shell TLS 連線重設、IAB 阻擋，未取得檔案。安全審查判定認證協定未知前不可傳送密碼。
- 產出：無程式碼變更；`work/` 僅作為韌體分析暫存目錄。
- 下一步／未完：取得官方 `DAP-1325_REVA_FIRMWARE_1.06B06.zip` 作靜態檢查，或取得清理後且不含帳密/Cookie 的 A1/1.06 登入/頁面證據，再設計精確唯讀認證流程；無需 reset。
- 風險或坑：官方公告將 A 系列 FW 1.07b01 及以下列為受影響範圍；不得嘗試未經證據支持的登入/API/SSH fallback。尚未實作或驗證 live mode parser。

## 2026-11-28 01:04 | codex
- 做了：記錄使用者提供的 `Extender.html`、`Login.html` 及 `SOAPLogin` 物件片段。前者顯示頁面以 `getOPmode()` 回應的 `CurrentOPMode` 填入模式；`WirelessAp` 對應 Ethernet，`WirelessRepeaterExtender` 對應 Wi-Fi。`Login.html` 將登入交給 `doLogin()`；目前貼出的 `SOAPLogin` 僅含欄位與回應結構（Challenge/Cookie/PublicKey），未包含送出、challenge 或 cookie 處理。確認程式的 `SetWirelessXML()` 為設定寫入流程，排除於唯讀 CLI。
- 產出：無程式碼變更。確認官方站列有 A1 1.06 ZIP，但本環境 HEAD/ZIP 取得逾時或 TLS 失敗，尚未下載／解包／分析韌體。
- 下一步／未完：取得 `doLogin()`、`getOPmode()` 與 `sendSOAPAction()` 的實作或官方 ZIP；先以實際格式的去識別回應建立本機 parser fixture，再以真機做唯讀端對端確認。
- 風險或坑：不可從欄位名稱猜登入協定；不得輸出或重用使用者已提供的密碼、token、Cookie、PrivateKey。無需 reset，亦不呼叫設定保存 API。

## 2026-11-28 01:05 | codex
- 做了：靜態閱讀使用者附上的 `SOAPWLanRadio.js` 貼上內容。確認 `SOAPGetOperationModeResponse` 的物件結構為 `OperationModeList[0].OperationModeInfo`，內含 `CurrentOPMode` 與 `AvailableOPMode`；附件沒有 `getOPmode()`、SOAP action 傳送或原始 HTTP/XML 回應，因此尚非 live API 證據。
- 產出：無程式碼變更。
- 下一步／未完：讀取 `/js/wireless.js` 的 `getOPmode()`、`/js/SOAP/SOAPLogin.js` 的 `doLogin()` 和 `/js/SOAP/SOAPAction.js` 的 `sendSOAPAction()` 實作，或取得官方 1.06 韌體 ZIP；據此建立只解析模式、不讀取 Wi-Fi 金鑰的本機 fixture/唯讀 CLI。
- 風險或坑：SOAP constructor 只描述 JavaScript 物件欄位，不能當作原始 SOAP 回應格式，也不能據此推斷認證封包或寫入 API。

## 2026-11-28 01:10 | codex
- 做了：離線列出並解開使用者提供的官方 `DAP-1325_REVA_FIRMWARE_1.06B06.zip`；ZIP CRC 解包成功，內含 `DAP1325A1_FW106B06.bin` 與 1.06B06 發行說明。映像標頭標示 DAP-1325 / A1 / 1.06 / encrypt；按公開的第三方韌體分析方法離線解密後識別為 uImage（Linux kernel，LZMA）。未執行映像。掃描核心映像未找到 `SOAPLogin`、`getOPmode` 等 UI 字串；核心中的 `070701` 僅為 cpio 錯誤訊息，沒有據此解包檔案系統。
- 產出：暫存分析檔與唯讀檢查腳本位於 `work/dap1325_fw106/`，被 `.gitignore` 排除；沒有改 CLI 程式。
- 下一步／未完：韌體檔目前只解析出核心映像，尚未取得 web UI JS/實際 SOAP XML；仍需 `doLogin()`、`getOPmode()`、`sendSOAPAction()` 原始函式或官方 GPL web source，才能把認證與唯讀狀態請求做成可驗證流程。模擬方式是用實際 API 回應建立本機 fixture 測 parser；這不等於模擬整台設備或驗證真機。
- 風險或坑：加密處理方法來自第三方 reverse-engineering 資料而非 D-Link 規格，僅以解密後 uImage/LZMA 標記作格式佐證；web source 未找到不代表韌體內絕對沒有其他形式的 UI 資料。無需 reset，未送出認證資料，未呼叫設定寫入 API。

## 2026-11-28 01:11 | codex
- 做了：新增根目錄 `/work/` 忽略規則，避免官方韌體、解封裝映像和暫存檢查腳本進入 Git；`git check-ignore` 確認韌體映像被忽略。
- 產出：`.gitignore` 更新。
- 下一步／未完：取得登入與狀態讀取的函式實作，繼續 DAP 唯讀 CLI；之後再實作本機 fixture parser 與真機確認。
- 風險或坑：GitHub 未推送本輪變更。工作樹另有未提交的 `.gitignore`、`HANDOFF.md` 修改。

## 2026-11-28 01:53 | codex
- 做了：新增 `preflight --model dap1325`，只送出一次不含管理員密碼的 HNAP Login challenge 請求；加入互動確認、單一私有 IPv4 固定連線、手動 CAPTCHA 輸入與嚴格回應欄位檢查。更新 README 說明。`dotnet build WiFiExtenderCli.csproj` 成功（0 警告、0 錯誤）。
- 產出：`Program.cs`、`DLinkHnapPreflight.cs`、`README.md`。
- 下一步／未完：等待使用者在官方登入頁手動處理 CAPTCHA，並在 CLI 顯示主機/IP 與 HTTP 風險後明確確認；最多執行一次無密碼 challenge 探測。探測後先做獨立 outcome verifier，確認後才規劃 DAP 模式登入/讀取；WRE2206 live 狀態仍 UNKNOWN。
- 風險或坑：尚未對設備送出任何請求、未讀取或保存密碼、未執行測試或推送。HTTP 無法驗證設備身分；單次 preflight 可能消耗 CAPTCHA 或建立暫時登入工作階段。模式讀取尚未實作。

## 2026-11-28 02:09 | codex
- 做了：將 DAP preflight 的 DNS 等待限時獨立調為 15 秒，保留 HTTP/連線限時 3 秒；建置成功（0 警告、0 錯誤）。執行時 `dlinkap.local` 解析為 `192.168.1.117`，與此前核准時的 `.112` 不同。
- 產出：`DLinkHnapPreflight.cs`。
- 下一步／未完：CLI 目前停在逐次確認提示；等待使用者確認是否對 `.117` 送出一次無密碼 challenge POST，再輸入新的當前 CAPTCHA；若成功，先做獨立 outcome verifier。DAP 模式讀取與 WRE2206 live 狀態仍未完成；GitHub 尚未推送。
- 風險或坑：目前未送出 HTTP 請求、未輸入 CAPTCHA 或管理密碼。HTTP 無法驗證設備身分；舊 CAPTCHA 可能過期。不執行重試或模式登入，直到單次 probe 決策完成。

## 2026-11-28 07:28 | codex
- 做了：使用者確認對目前解析位址 `192.168.1.117` 探測一次；輸入新 CAPTCHA 後，CLI 回報 `challenge_issued=false`、`TIMEOUT`。獨立 verifier 確認程式不重試、結果已遮蔽；無法判定 POST 是否抵達設備。安全審查指出瀏覽器 CAPTCHA 與 CLI 的 `uid` Cookie 工作階段不一致未釐清，且 `LoginResult` 成功值未以來源證實；因此不重送、不進行密碼登入。嘗試在瀏覽器讀取 `SOAPLogin.js` 受 client block，未取得來源。
- 產出：無新增程式；`DLinkHnapPreflight.cs` 的 DNS 等待限時仍為 15 秒，HTTP 限時 3 秒。
- 下一步／未完：需要取得去識別的 `SOAPLogin.js`/`SOAPAction.js` 原始函式，或明確的新恢復方案，才能安全處理 CAPTCHA Cookie 與成功結果；DAP/WRE2206 當前模式讀取仍未完成。未提交或推送。
- 風險或坑：唯一核准的 POST 已使用且結果不確定；任何後續設備請求需要新的明確核准。不得重用 CAPTCHA、發送密碼或宣稱設備收到/接受請求。

## 2026-11-28 07:30 | codex
- 做了：獨立 security review 列出 P1：瀏覽器 `uid`/CAPTCHA 工作階段與 CLI 不一致、逾時投遞狀態不明且單次額度已用；P2：`LoginResult` 未按來源精確允許。提高 HTTP timeout 只屬次要改善，不能單獨支持重試。未取得設備 JS：瀏覽器直接開啟腳本遭 client block，頁面資源清單亦無法匯出 script；登入頁保留給使用者。
- 產出：無程式變更；無新增設備請求。
- 下一步／未完：等待 `SOAPLogin.js` 的 `doLogin()`/`parseHNAP()` 與 `SOAPAction.js` 的 `sendSOAPAction()` 原始邏輯（不得含執行期密碼、Cookie、Challenge、PublicKey 或 CAPTCHA 值），釐清 Cookie 與 LoginResult 後再規劃；不重試、不登入、不推送。
- 風險或坑：目前只證實 CLI 的一次請求逾時，無法證明設備是否收到；DAP/WRE2206 當前模式均未由 CLI 讀取。

## 2026-11-28 08:07 | codex
- 做了：依使用者要求改用內建瀏覽器讀取韌體 UI 來源；登入頁確認為 DAP-1325 A1 / FW 1.06。直接開啟 `/js/Public.js` 遭瀏覽器 client block，臨時空白分頁已關閉，原登入頁保留。離線再核對提供的官方韌體暫存，只有韌體/LZMA 核心及發行說明，未找到 Web UI JS。這次沒有新增設備 HTTP 請求、登入或送出表單。
- 產出：無程式碼變更；完成修正版 DAP 狀態讀取計畫，正交審查中。
- 下一步／未完：`COMM_RandomStr(10)` 的 UID 字元來源仍缺；需取得 `Public.js` 或同版來源作憑證，否則不能安全實作/啟用 DAP HNAP 登入。收到計畫審查後，依結果提交最小下一步；WRE2206 live mode 及 GitHub 推送仍未完成。
- 風險或坑：此前唯一 no-password challenge POST 曾逾時且投遞狀態不明，額度已用；不可重試或重用 CAPTCHA。不得猜 UID 格式，不得把 UNKNOWN 當作即時模式。

## 2026-11-28 08:10 | codex
- 做了：第二次 DAP 狀態切片 plan-verifier 回覆 REVISE；按上限不再重送相同切片。逐項裁定：FIX—下次計畫附上已 READY 的穩定 envelope 收據、來源取得後凍結 UID/編碼/XML 合約、把 build/static 與真機驗收拆成兩切片、定義遮蔽密碼輸入及清除邊界、補齊 slice 預算/停止條件/回復流程；DEFER—無法由目前 UI/韌體證據證明的 DAP HNAP 讀取；其餘安全審查項依前次紀錄 FIX/DEFER，無新設備請求或程式修改。
- 產出：計畫審查與阻塞裁定記錄。
- 下一步／未完：等待取得 DAP A1/FW 1.06 的 `Public.js`（尤其 `COMM_RandomStr`）及來源憑證，再建立一個收斂的新切片；WRE2206 live mode、整合、驗收及 GitHub 推送未完成。
- 風險或坑：舊 preflight POST 已逾時且投遞狀態不明，不可重試；目前程式不得宣稱已讀取任何一台設備的 live mode。未新增或執行測試。

## 2026-11-28 08:11 | codex
- 做了：檢視使用者新附上的 12,117-byte JS 文字檔。內容含 ASCII 檢查、XML escape、`getCharCode()`，但全檔沒有 `COMM_RandomStr`、`uid` Cookie 寫入或呼叫點；因此不能推定 UID 字元集合或產生規則。
- 產出：新增來源檔內容判定；未改 CLI 程式、未連設備、未新增或執行測試。
- 下一步／未完：需要實際定義 `COMM_RandomStr` 的已載入 JS 檔（可能在 `initialJQ.js` 或其他共用檔），或貼上該函式與呼叫點；之後再建立新且範圍收斂的 DAP 狀態切片。WRE2206、整合及 GitHub 推送未完成。
- 風險或坑：本附件不能解決此前已核准的 plan-verifier 阻塞；相同 REVISE 切片不再重送。不得從 `getCharCode()` 猜測 UID alphabet。

## 2026-11-28 08:12 | codex
- 做了：檢視使用者貼上的 `initialJQ.js` 開頭；內容只有載入 jQuery、mobile、stringify、checkbox、selectbox、cookie 外掛的 `document.write()`，未含 UID 產生器。
- 產出：確認此片段不提供 `COMM_RandomStr` 或 UID/Cookie 實作；沒有程式碼或設備狀態變更。
- 下一步／未完：請提供真正定義 `COMM_RandomStr` 的載入 JS 檔，或搜尋 `/js/` 後貼出該函式及呼叫點；恢復後從來源證據建立新的狹義切片。
- 風險或坑：同一 DAP 計畫切片已兩次 REVISE，不再原樣重送；舊 preflight POST 仍禁止重試，尚未完成 WRE2206 讀取及 GitHub 推送。

## 2026-11-28 09:20 | codex
- 做了：使用者將 CAPTCHA 支援列為 TODO，改走 CAPTCHA 關閉時的 DAP 唯讀登入／模式讀取。離線檢查 Downloads `config.bin`，只輸出非機密欄位後確認 `CaptchaEnable=0`；檔案未複製到 repo。`dlinkap.local` 當次解析唯一 IPv4 為 `192.168.1.112`。
- 產出：新範圍安全審查進行中；未修改 CLI、未登入、未向設備發送 HTTP 請求。
- 下一步／未完：依安全審查結果收斂 no-CAPTCHA reader 計畫；實作/真機檢查仍需完成權限與每次執行的 target/IP/HTTP 風險確認。DAP/WRE2206 live mode、整合與 GitHub 推送尚未完成。
- 風險或坑：`config.bin` 僅證明備份內設定為關閉，未證明目前設備已套用；HTTP 無法驗證設備身分，且先前一次 CAPTCHA challenge POST 投遞狀態未知，不得重試該舊流程。

## 2026-11-28 09:24 | codex
- 做了：no-CAPTCHA 範圍 security review 完成，無 P0。裁定 FIX：SR-1 明示 HTTP 可洩漏可供離線猜密碼的衍生值、模式只能標為端點回報；SR-2 區分 CAPTCHA `uid` 與 HNAP session Cookie 並取得來源用法；SR-3 凍結每階段正向成功條件；SR-4 再現瀏覽器 HMAC 位元組語意；SR-5 先停用舊 preflight；SR-6 建立不連設備的傳輸/狀態機驗收；SR-8 列出不可清零的 immutable 衍生字串。DEFER：SR-7 由當次 live run 確認設備目前 CAPTCHA/版本；SR-9 HTTP 重放/偽造風險以僅允許 Login/GetOperationMode 限縮。
- 產出：安全審查證據；尚未修改程式或啟動設備登入。
- 下一步／未完：先按使用者要求、完成當次風險確認後，用瀏覽器確認 CAPTCHA 關閉後登入頁是否正常；之後依來源缺口收斂 CLI 計畫。WRE2206、整合、驗收及 GitHub 推送未完成。
- 風險或坑：服務端回傳 Cookie 和正向 LoginResult/JS HMAC 編碼仍需來源證據；`config.bin` 不證明目前設備狀態。先前 preflight timeout 不重試。

## 2026-11-28 12:16 | codex
- 做了：使用者指出先前瀏覽器不在設備 Wi-Fi；切回同網路後，DAP-1325 A1 / FW 1.06 登入頁無 CAPTCHA，瀏覽器登入成功。Home 頁回報已連線現有網路、連線用戶 1；未變更設備設定。未開 Extender 頁，因貼上的頁面程式會一併讀取上游 SSID 與 Wi-Fi key。讀取 `/js/SOAP/SOAPLogin.js` 仍遭瀏覽器 client policy 阻擋；官方 GPL 資訊指向書面索取原始碼。
- 產出：撤下未完成的 preflight source/入口；README 明列 CAPTCHA 與兩台狀態讀取 TODO。`dotnet build` 成功（0 警告、0 錯誤）；help 沒有 preflight；舊 `preflight` 命令只回 Unknown command；`modes --model dap1325` 仍回報 `UNKNOWN`。未新增或執行測試。
- 下一步／未完：取得同版 `SOAPLogin.js`、`Public.js`、`SOAPAction.js`（不得含密碼、Cookie、Challenge、PublicKey、PrivateKey），補證 server Cookie、成功 token、UID 與 HMAC byte contract；再完成唯讀 `GetOperationMode` reader 的計畫審查與實作。WRE2206 live status、push 尚未完成。
- 風險或坑：HTTP 登入會暴露可供離線猜密碼的衍生資料並可偽造狀態；Home 的「已連線現有網路」不等於已讀取精確 `CurrentOPMode`。未讀取或輸出 Wi-Fi key；先前 timeout 的 CAPTCHA challenge POST 不重送。

## 2026-11-28 14:15 | codex
- 做了：使用者回到 DAP 所在 Wi-Fi 後，命令列對 `http://dlinkap.local/Login.html` 的未登入 GET 回 200，主機解析至 `192.168.1.112`。讀取同一 A1/FW1.06 的 `Login.js`、`SOAPLogin.js`、`SOAPAction.js`、`SOAPWLanRadio.js`、`wireless.js` 與 jQuery Cookie source，補齊登入與 `GetOperationMode` 的來源合約；未呼叫任何無線設定 getter/setter，未從 Extender 頁取得上游 Wi-Fi 資料。S2 slice plan review 已 READY，開始安全限定的 DAP 狀態讀取實作。
- 產出：無新增文件或程式變更（實作代理進行中）。
- 下一步／未完：完成 `status --model dap1325 --live` 的離線解析／傳輸測試，再由 CLI 做一次明確確認的唯讀真機讀取。WRE2206 live status 仍未知，CAPTCHA 支援仍列 TODO；GitHub push 待本機 CLI 完成與驗收。
- 風險或坑：Opera 自動化在登入頁提交後因無法確認目前 URL 而停止，提交結果未知，不重試 UI 登入。本次尚未取得 `CurrentOPMode`。HTTP 不驗證設備身分，且登入交換可讓同網段觀察者離線猜密碼；真機讀取須顯示目標/IP與風險並每次明確確認。

## 2026-11-28 14:24 | codex
- 做了：完成 DAP 唯讀 reader：`status --model dap1325 --live` 只做 Login challenge、Login、`GetOperationMode` 三階段；HTTP 固定到單一解析出的 RFC1918 IPv4、隱藏密碼輸入、每次明確確認；CAPTCHA 保留 TODO。修正 HNAP_AUTH 時間戳為韌體腳本要求的 Unix 秒數取模。根工作階段重跑 build（0 警告/錯誤）與離線自測（20/20）。更新 README。
- 產出：新增 `DLinkHnapStatus.cs`、`DLinkHnapStatusOfflineTests.cs`；更新 `Program.cs`、`README.md`；既有 handoff 紀錄保留。
- 下一步／未完：CLI 已顯示 `dlinkap.local` → `192.168.1.112` 及 HTTP 離線猜密碼／偽造風險；目前停在單次確認，尚未送 HNAP POST。取得使用者回覆後最多做一次真機讀取，接著跑獨立驗證並準備 GitHub 推送。WRE2206 live status 仍未知。
- 風險或坑：第一次 Opera 提交結果仍未知且不重試。CLI 使用 HTTP，結果只代表端點回報。此執行環境 `gh auth status` 顯示未登入，GitHub 遠端讀取亦因目前 TLS/credential 環境失敗；使用者原 PowerShell 的登入不在本 sandbox shell 可用。

## 2026-11-28 14:29 | codex
- 做了：使用者明確同意本次 CLI 唯讀讀取後，程式解析到 `dlinkap.local` / `192.168.1.112`，進入 no-CAPTCHA HNAP 流程但收到 HTTP 404；CLI 停止，沒有自動重試，也沒有輸出原始 SOAP/認證值。未取得登入是否完成的階段資訊，因此 `CurrentOPMode` 維持 UNKNOWN。
- 產出：失敗結果記錄；程式沒有新的變更或設定寫入。
- 下一步／未完：對照現場 `SOAPAction.js`，先修正 XML 宣告、SOAP namespace 宣告及空值元素序列化差異，補離線 fixture，再請使用者確認是否啟動新的一次讀取。WRE2206、GitHub push 未完成。
- 風險或坑：此次單次讀取批准已用完。不要自動重送；後續真機請求必須再次明確確認。HTTP 404 可能來自任何一階段，現在無證據定位，禁止宣稱模式或登入成功。

## 2026-11-28 14:32 | codex
- 做了：修正 SOAP XML 與瀏覽器 source parity 後，另經使用者確認目標 IP 已變為 `192.168.1.117` 並批准新的一次讀取；`status --model dap1325 --live` 成功回報 `CurrentOPMode=WirelessRepeaterExtender`，對應 Wi-Fi。回應明確標示 `ENDPOINT_REPORTED`。只呼叫 Login challenge、Login、GetOperationMode；未讀取 Wi-Fi key，未修改設定。
- 產出：README 記錄 2026-11-28 最近一次讀取結果；離線 build 0 警告/錯誤，自測 20/20。
- 下一步／未完：執行獨立 verifier；檢查 GitHub 權限並完成已授權的 main 推送。WRE2206 live status 尚未實作/驗證，CAPTCHA 仍是 TODO。
- 風險或坑：模式為 HTTP 端點回報，沒有密碼學方式驗證實體身份；`dlinkap.local` 位址由 `192.168.1.112` 變成 `192.168.1.117`，本次使用者已確認新位址。遠端推送可能受限於本 sandbox 沒有 GitHub 憑證。

## 2026-11-28 14:42 | codex
- 做了：使用者在已登入的 PowerShell 將 `main` 推送至 GitHub；我以 OpenSSL `git ls-remote` 確認 `origin/main` 為 `1d599f0913d4872effe8c69c4aa2ad6ea82f67e4`，與 push 輸出一致。
- 產出：DAP-1325 唯讀模式讀取程式與離線自測已在 GitHub `main`；本機與遠端 commit SHA 相同。
- 下一步／未完：WRE2206 即時狀態仍未實作或驗證；目前網路對手冊列出的 `zyxelsetup` 與 `192.168.1.2` 均不可達。待設備可達或取得遮蔽敏感欄位的 Status 頁資料後，再定義安全讀取流程。DAP CAPTCHA 仍列為 TODO。
- 風險或坑：WRE2206 手冊記載的 HTTP Basic 驗證不保護傳輸內容；不得把手冊預設密碼當成目前密碼，也不得宣稱未讀取的當前模式。DAP 結果仍是未驗證身分的 HTTP 端點回報。
## 2026-11-28 21:19 | codex
- 做了：依使用者 code review 更新 HNAP `Admin` 大小寫註解、秘密記憶體／dump 風險說明、Ctrl+C 取消、共用 RFC1918 IPv4 規則、探索型號 heuristic 標示與歧義處理、開發自測旗標；README 改寫為繁體中文。依使用者要求，WRE2206 live status 維持未實作。
- 產出：`README.md`、`Program.cs`、`DLinkHnapStatus.cs`、`DLinkHnapStatusOfflineTests.cs` 與新增的 `NetworkAddressPolicy.cs`。Build 0 警告／錯誤；離線自測 25/25；兩台設備離線 status 仍顯示 UNKNOWN；未發送設備請求。
- 下一步／未完：獨立 verifier 第一輪未回覆，縮小重試因平台使用額度限制失敗；依流程標記 PAUSED_VERIFICATION。恢復時先對目前工作樹完成 verifier，再提交並處理先前尚未推送的本機提交。
- 風險或坑：取消時已開始的 HTTP 請求仍可能到達設備；HNAP 身分仍未經 TLS 驗證；immutable managed string 不能保證清除。這次修改尚未提交或推送。

## 2026-11-29 15:41 | codex
- 做了：唯讀分析使用者提供的 WRE2206 V1.00(AAVZ.4)C0 韌體 ZIP；拆出 Web/Boa 狀態頁模板，盤點 /home.asp 動態狀態欄位、全域 HTTP Basic 與 formStatus POST 限制。沒有執行韌體、對實機送請求或讀取密碼雜湊。另核對本機 Git：HEAD 為 b2cd617，main 追蹤 origin/main；本次未連線確認遠端。
- 產出：../../2026-11-29/wifi-extender-firmware-analysis/outputs/WRE2206-Firmware-Static-Analysis.md；../../2026-11-29/wifi-extender-firmware-analysis/outputs/INDEX.md。
- 下一步／未完：WRE2206 live reader 未實作，實機模式仍 UNKNOWN。若續作，先以單次 authenticated GET /home.asp 為候選，只解析動態狀態白名單；不得以 sysOPMode=2 宣稱目前 AP 模式。
- 風險或坑：HTTP Basic 在 HTTP 80 傳輸不加密且無設備身分驗證；formStatus 的 handler 未證明唯讀。不要讀取含 pskValueAll／rsPassword 的設定頁或輸出用戶端 MAC/RSSI 除非用戶明確需要。

## 2026-11-29 16:08 | codex
- 做了：依 WRE2206 韌體盤點，在 README 記錄規劃方向、候選欄位、UNKNOWN 邊界、HTTP Basic 風險及實機測試待辦；尚未修改 CLI 原始碼。安全審查角色在初次呼叫與一次限時重試後均未回傳有效收據，狀態設為 WAITING_FOR_REVIEW，故暫停 HTTP 認證相關程式碼變更。
- 產出：README.md；靜態分析報告留在 repo 外的本機工作目錄，沒有加入 Git、stage、commit 或 push。專案紀錄 HANDOFF.md 為本機追加。
- 下一步／未完：收到有效 security-reviewer 收據後，先完成 Plan readiness gate，再實作 WRE 唯讀狀態 reader；不連真機。之後的實機測試由使用者稍後執行／確認。
- 風險或坑：WRE 使用 HTTP Basic over HTTP，管理密碼可在同網段被觀察；只能 GET /home.asp，拒絕 POST/config pages；目前模式依然 UNKNOWN。

## 2026-11-29 16:09 | codex
- 做了：更正 Program.cs 中 WRE2206 離線模式說明，標示 /home.asp 連線指示尚未讀取，sysOPMode=2 不代表實機模式。僅為輸出文字修正，尚未加入 HTTP Basic 傳輸或狀態解析；程式碼安全審查仍為 WAITING_FOR_REVIEW。
- 產出：Program.cs；README.md 已記載規劃方向與實機測試待辦。
- 下一步／未完：有效 security-reviewer 收據後再進行 Plan readiness，接著實作 live reader；本次不連真機、不 build、不跑測試，也不 commit/push。
- 風險或坑：WRE live 讀取尚未實作；靜態報告留在本機，切勿 stage/push 報告檔。

## 2026-11-29 17:09 | codex
- 做了：依使用者要求，將此版 CLI 輸出說明與 WRE2206 讀取方向提交至本機 main。
- 產出：本機 Git commit；未推送。靜態分析報告仍留在 repo 外，未加入 commit。
- 下一步／未完：使用者自行推送；WRE live reader 與稍後的實機測試仍待完成。
- 風險或坑：目前 WRE 操作模式仍 UNKNOWN；尚未送出設備請求。