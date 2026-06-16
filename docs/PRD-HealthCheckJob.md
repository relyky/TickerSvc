# PRD：HealthCheckJob 心跳排程作業

## Problem Statement

TEJimporter 是一個以 Windows Service 形式長駐執行的背景服務。目前除了範例性質的 `WelcomeJob` 外，沒有任何機制可以讓維運人員快速確認「服務是否仍存活、TickerQ 排程是否仍正常運作」。當服務異常停擺或排程靜默失效時，無從及時察覺。

## Solution

新增一個 `HealthCheckJob` 心跳作業，由 TickerQ 依 cron 排程定時觸發，每次觸發只寫一行 log（含作業名稱與排定時間）。維運人員只要檢視 log 是否持續出現心跳紀錄，即可判斷服務與排程是否健康。本作業不依賴任何外部資源（不連 DB、不打 TEJ API），屬最精簡的存活探針。

排程頻率分環境設定：
- 正式環境：每半小時一次（每小時第 17、47 分）。
- 測試環境（Development）：每 6 秒一次，便於開發時即時觀察。

## User Stories

1. As a 維運人員, I want 服務定期在 log 寫下心跳紀錄, so that 我能確認背景服務仍在執行。
2. As a 維運人員, I want 心跳紀錄包含作業名稱與排定時間, so that 我能分辨是哪個排程、在什麼時間點觸發。
3. As a 維運人員, I want 正式環境心跳頻率為每半小時一次, so that log 不會被過度頻繁的心跳灌爆，又能維持合理的存活偵測粒度。
4. As a 開發人員, I want 測試環境心跳頻率為每 6 秒一次, so that 我在本機開發時能快速看到作業確實被觸發。
5. As a 開發人員, I want HealthCheckJob 沿用 WelcomeJob 既有的 TickerQ 模式, so that 程式風格一致、後續維護成本最低。
6. As a 開發人員, I want 心跳作業與既有 send-welcome 作業彼此獨立, so that 兩者互不影響、各自依自己的 cron 觸發。
7. As a 開發人員, I want cron 設定集中放在 appsettings 的 CronTicker 區段, so that 調整頻率時不需改動程式碼。
8. As a 開發人員, I want 有自動化測試驗證 HealthCheckJob 的行為, so that 未來重構時能確保心跳邏輯不被破壞。

## Implementation Decisions

- **新增模組 `HealthCheckJob`**：比照 `WelcomeJob` 結構——以 primary constructor 注入 `ILogger<HealthCheckJob>`，方法以 `[TickerFunction("health-check", cronExpression: "%CronTicker:HealthCheck%")]` 標註，接收 `TickerFunctionContext` 與 `CancellationToken`，方法內僅寫一行 `LogInformation`。
- **不需手動註冊**：TickerQ 透過 source generator 自動探索 `[TickerFunction]`，無須改動 `Program.cs`。
- **cron 設定分層**：於 `appsettings.json`（正式基底）新增 `CronTicker:HealthCheck = "0 17/30 * * * *"`；於 `appsettings.Development.json`（測試覆寫）新增 `CronTicker:HealthCheck = "3/6 * * * * *"`。
- **cron 一律 6 段式（秒 分 時 日 月 週）**：此為 TickerQ parser 的硬性要求。填 5 段式會被靜默拒絕、作業完全不觸發且不拋例外（專案 CLAUDE.md 已記載此陷阱）。
  - `0 17/30 * * * *` → 秒=0、分從 17 起每 30 分（第 17、47 分）→ 每半小時。
  - `3/6 * * * * *` → 秒從 3 起每 6 秒 → 每 6 秒。
- **新增測試專案**：在 solution（`TEJimporter.slnx`）中新增一個測試專案，採用 **xUnit**，目標框架對齊主專案 `net10.0`，並參考主專案 `TEJimporter`。
- **不引入新的執行期相依**：HealthCheckJob 本身不新增任何 NuGet 套件；測試相關套件僅加在測試專案。

## Testing Decisions

- **測試原則**：只驗證對外可觀察的行為，不測實作細節。HealthCheckJob 的唯一外部行為是「以 Information 等級寫出一筆含作業名稱的心跳 log」，因此測試聚焦於此。
- **受測模組**：`HealthCheckJob.HealthCheck(...)`。
- **測試做法**：注入一個可捕捉紀錄的 `ILogger<HealthCheckJob>` 替身（fake / spy），呼叫 `HealthCheck` 後驗證確實寫出一筆 Information 等級、且訊息含作業名稱的紀錄。若 `TickerFunctionContext` 無法在測試中直接建構，則在不破壞既有簽章的前提下，將「組訊息字串」的純函式部分抽出為可獨立測試的單元。
- **prior art**：專案目前尚無測試專案，本 PRD 同時建立第一個測試專案，後續作業（如 TejDataFeedJob）的測試可沿用相同骨架與慣例。

## Out of Scope

- 真正的健康檢查邏輯（DB 連線、TEJ 來源端點可用性偵測）——本次僅做純心跳 log。
- 將心跳結果對外暴露（HTTP health endpoint、告警通知、監控整合）。
- `TejDataFeedJob` 的實作與排程。
- 修改既有 `WelcomeJob` 或 `Worker` 的行為。

## Further Notes

- 驗證方式：`dotnet build` 通過後，以 `dotnet run --project TEJimporter`（預設 Development 環境）執行，觀察 Console 與 `D:/Log/TEJimport.log` 應每約 6 秒出現一筆 `Job health-check executed. scheduled:...`，且與既有 `send-welcome` 各自獨立觸發；測試則以 `dotnet test` 執行。
- 本 PRD 因專案非 git repo、亦無設定 issue tracker，故以文件形式存放於 `docs\`，未發佈至 tracker、未套用 triage label。
