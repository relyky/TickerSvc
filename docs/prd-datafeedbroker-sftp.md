# PRD: DataFeedBroker SFTP 傳檔流程

## Problem Statement

TEJimporter 是一個每日排程的背景服務,需要把 TEJ(台灣經濟新報)提供的資料檔從 SFTP 伺服器取回本機,後續才能匯入。目前 `DataFeedJob` 排程作業已就位(每日 07:00 觸發),但實際「把檔案從 SFTP 拉下來」的工作完全沒有實作 —— `DataFeedBroker` 只是空類別。維運人員無法靠這個服務自動取得每日的 TEJ 檔案,只能手動下載,費時且容易漏檔。

## Solution

實作 `DataFeedBroker`,封裝一條完整、可靠的 SFTP 下載流程:每日由 `DataFeedJob` 觸發,從 SFTP 來源目錄 `/TEJ/` 把所有檔案下載到本機目的目錄,每個檔案確認下載完整後才刪除遠端原檔,避免重複下載與資料遺失。單一檔案失敗不影響整批,流程結束回報成功/失敗統計。維運人員只需在 `appsettings.json` 調整來源/目的目錄即可,連線機敏資訊與業務流程封裝在程式內。

## User Stories

1. 身為維運人員,我希望服務每天自動從 SFTP 取回 TEJ 檔案,這樣我不必每天手動登入下載。
2. 身為維運人員,我希望下載成功後遠端原檔被刪除,這樣下次排程不會重複下載已取得的檔案。
3. 身為維運人員,我希望某個檔案下載失敗時不要中斷整批,這樣其他正常的檔案仍能順利取回。
4. 身為維運人員,我希望失敗的檔案保留在遠端、不被刪除,這樣下次排程還能再試一次,不會遺失資料。
5. 身為維運人員,我希望每次執行結束能在 log 看到成功幾筆、失敗幾筆、哪些檔案失敗,這樣我能快速判斷當日取檔是否完整。
6. 身為維運人員,我希望下載過程中途中斷(程式當掉、磁碟滿)時,本機不會留下半截的壞檔被誤認為完整檔,這樣下游匯入不會吃到壞資料。
7. 身為維運人員,我希望中斷的情況下遠端原檔仍保留,這樣可以重跑取回。
8. 身為維運人員,我希望當 SFTP 伺服器連不上(連線或認證失敗)時,整個 job 明確記為錯誤,這樣監控能立即告警,而不是默默地「成功但沒取到檔」。
9. 身為維運人員,我希望目的目錄不存在時系統自動建立,這樣首次部署或換機不必先手動建資料夾。
10. 身為維運人員,我希望 `/TEJ/` 當天沒有任何檔案時,log 明確記「無檔可傳」並正常結束,這樣我知道是來源端沒檔,而非服務故障。
11. 身為維運人員,我希望本機已存在同名正式檔時會被新下載的覆寫,這樣取得的永遠是最新版本。
12. 身為維運人員,我希望透過 `appsettings.json` 就能調整來源目錄與目的目錄,這樣調整路徑不需重編譯。
13. 身為開發人員,我希望 SFTP 連線的機敏資訊(host、port、帳密)集中在一處連線設定,這樣日後要抽離到 User Secrets 時改一個地方即可。
14. 身為開發人員,我希望 `DataFeedBroker` 對外只暴露一個簡單的 `RunAsync` 方法,這樣 `DataFeedJob` 的呼叫端保持極簡。
15. 身為開發人員,我希望 `DataFeedBroker` 透過 DI 注入到 `DataFeedJob`,這樣相依關係清楚、日後可替換。
16. 身為開發人員,我希望 `RunAsync` 接受 `CancellationToken` 並串接到 SFTP 非同步下載,這樣服務停止時能即時中止。
17. 身為開發人員,我希望 `RunAsync` 回傳結構化結果(成功數/失敗數/失敗檔名清單),這樣呼叫端與未來的測試能取得明確的執行結果。
18. 身為維運人員,我希望主檔名(去副檔名)以 `_del` 結尾的檔案優先傳送,這樣需要優先處理的資料能比一般檔案更早落地;當整批因取消/中斷而未跑完時,優先檔也更可能已先取回。

## Implementation Decisions

**新建模組(`TEJimporter.Biz`):**

- **`DataFeedBroker`(深模組)** — 封裝整條 SFTP 下載流程,直接使用 SSH.NET 的 `SftpClient`,不經由既有的 `SftpMan`(本次不動 `SftpMan`)。對外介面:`public async Task<DataFeedResult> RunAsync(CancellationToken ct)`。建構式注入 `ILogger<DataFeedBroker>` 與 `IOptions<DataFeedOptions>`。
- **`SftpConnectionOptions`(機敏連線設定)** — 集中存放 host=`127.0.0.1`、port=`22`、user=`sa`、password=`12345678`。本階段以**程式碼常數**形式存在,刻意集中於單一資料結構,日後重構時整批抽離至 User Secrets。
- **`DataFeedOptions`(公開傳輸設定 POCO)** — `RemoteSourceDir`(`/TEJ/`)、`LocalDestDir`(`D:\MY_SFTP_DIR`)。對應 `appsettings.json` 的 `DataFeed` 區段,可由維運人員調整。
- **`DataFeedResult`(結果 record)** — 成功數、失敗數、失敗檔名清單。

**設定分層(關鍵架構決策):** 連線設定(機敏,程式碼常數)與傳輸設定(公開,appsettings)刻意分離成兩個獨立結構。機敏資訊不進版控設定檔(遵循 CLAUDE.md 的 User Secrets 規範方向);傳輸路徑公開可調。

**綁定方式:** 採標準 Options pattern。`Program.cs` 以 `Configure<DataFeedOptions>(builder.Configuration.GetSection("DataFeed"))` 綁定,`DataFeedBroker` 注入 `IOptions<DataFeedOptions>`。`TEJimporter.Biz` 需新增 `Microsoft.Extensions.Options` 套件依賴。

**單檔處理流程(逐檔,不遞迴子目錄):**
1. 列出 `/TEJ/` 根目錄所有檔案
2. 下載遠端檔 → 本機 `<檔名>.tmp`
3. 原子換名 `.tmp` → 正式檔(本機已存在同名正式檔則覆寫)
4. 刪除遠端原檔

「下載到暫存檔再原子換名」確保下游不會讀到寫一半的檔,也確保只有完整落地後才刪遠端。

**傳送優先序(`_del` 優先,後續增修):**
- 列檔後、逐檔處理前,先將檔案重排:**主檔名(去副檔名)以 `_del` 結尾(區分大小寫)者整組排在最前**,優先傳送。判定等同 `Path.GetFileNameWithoutExtension(name).EndsWith("_del")`(序數比對)。
- 採**穩定排序**:`_del` 群組與非 `_del` 群組各自維持 `ListDirectory` 的原順序,只把 `_del` 整組提前。
- **僅影響傳送順序**,不改變下載/換名/刪遠端流程與單檔容錯,`_del` 檔無任何其他特殊處理。
- 為可測試性,將此排序抽成一個 **static 純函式**(吃檔名序列、回傳重排後序列),與 IO 解耦,可單獨單元測試。

**錯誤處理語意分層:**
- **連線/認證失敗(整批致命)** → 拋例外,讓 TickerQ/Serilog 記為 job 錯誤。
- **單檔失敗(可容錯)** → 記 log、清掉該檔的 `.tmp`、保留遠端原檔、跳過並繼續下一檔,最後回傳統計。

**邊界行為:**
- 整批一次連線(connect → loop → disconnect),以 `using` 確保 dispose。
- 目的目錄不存在時自動 `Directory.CreateDirectory`。
- `/TEJ/` 無檔時記 log 並回傳空結果(成功 0 / 失敗 0)。

**接線修改:**
- `DataFeedBroker` 由 `internal` 改為 `public`。
- `TEJimporter` 專案新增 ProjectReference → `TEJimporter.Biz`。
- `Program.cs` 註冊 `DataFeedBroker` 到 DI,並加上 `Configure<DataFeedOptions>`。
- `DataFeedJob` 建構式注入 `DataFeedBroker`,於 `DataFeedProcess` 內 `await broker.RunAsync(cancellationToken)`。
- `appsettings.json` 新增 `DataFeed` 區段(`RemoteSourceDir`、`LocalDestDir`)。

## Testing Decisions

**初版下載流程**:不撰寫測試,依使用者當時決定。

**`_del` 優先序(後續增修)**:撰寫**單元測試**。好的測試只驗證對外行為、不綁實作細節 —— 將「`_del` 優先、穩定排序」抽成 static 純函式後,以單元測試驗證其對外行為:輸入混合檔名序列 → 輸出 `_del` 整組在前、且各組維持原序;並涵蓋邊界(主檔名 vs 副檔名 `.del`、大小寫 `_DEL` 不符、多重副檔名 `x_del.tar.gz` 不符)。沿用專案現有純函式測試慣例(`TEJimporter.Tests` 的 `HealthCheckJobTests` 測 `HealthCheckJob.BuildHeartbeatMessage`),不需 SFTP server。

整條下載流程的端到端回歸則由既有整合測試 `DataFeedBrokerTests`(對真實 SFTP server)涵蓋。

## Out of Scope

- 把 SFTP 連線機敏資訊(host/port/帳密)抽離到 User Secrets —— 本階段刻意以程式碼常數集中,留待後續重構。
- 啟用既有的 `SftpMan` 高階封裝類別 —— 本次 `DataFeedBroker` 直接用 SSH.NET,不動 `SftpMan`。
- 遞迴下載 `/TEJ/` 子目錄、依檔名 pattern 過濾 —— 本次只處理根目錄全部檔案(`_del` 規則僅排序提前,不做過濾或排除)。
- `_del` 檔的任何額外特殊處理 —— 僅優先排序,落地/刪除/命名行為與一般檔相同。
- 單檔失敗的自動重試(retry/backoff)。
- 下載後對本機檔案的解壓、轉檔、匯入資料庫等後續處理。
- 撰寫單元/整合測試。

## Further Notes

- `DataFeedJob` 的排程由 `appsettings.json` 的 `CronTicker:DataFeed`(`0 0 7 * * *`,每日 07:00)控制,本次不更動。
- TickerQ cron 為 6 段式(含秒),既有設定已正確,不在本次範圍。
- 因下載成功即刪遠端,此 job 天生具冪等性:重跑只會處理「上次未成功而仍留在遠端」的檔。
- 發佈說明:本專案尚未設定 issue tracker 與 triage label 詞彙,故本 PRD 以檔案形式存於 `docs/prd-datafeedbroker-sftp.md`,未發佈至 issue tracker、未套用 `ready-for-agent` label。需要發佈時請先執行 `/setup-matt-pocock-skills`。
