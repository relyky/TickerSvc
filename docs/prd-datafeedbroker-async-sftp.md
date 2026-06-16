# PRD: DataFeedBroker 改用 SSH.NET 非同步 API

## Problem Statement

`DataFeedBroker.RunAsync` 對外雖是 async 方法,但內部對 SFTP 的呼叫全是同步阻塞版本
(`Connect`、`ListDirectory`、`BeginDownloadFile/EndDownloadFile`、`DeleteFile`)。這帶來兩個問題:
一是這些同步 I/O 會阻塞 thread pool 執行緒,在背景服務長時間下載大檔時佔用執行緒;二是同步呼叫
無法接收 `CancellationToken`,目前服務停止只能靠逐檔迴圈間的 `ct.ThrowIfCancellationRequested()`
中止,**單一檔案的下載過程本身無法即時取消**。

## Solution

SSH.NET `2025.1.0` 已提供對應的 async method。將 `DataFeedBroker` 內凡有 async 版本的 SFTP 呼叫
全部置換為非同步版本,讓 I/O 真正非阻塞,並把 `CancellationToken` 一路串接到連線、列目錄與下載。
這是**行為不變的內部重構** —— 對外 `RunAsync(CancellationToken)` 的介面、回傳的 `DataFeedResult`、
下載→原子換名→刪遠端的流程與單檔容錯語意皆不變,維運與下游無感。

## User Stories

1. 身為維運人員,我希望服務停止或重啟時,正在進行的單檔下載能即時中止,這樣關機/部署不會卡在等一個大檔下載完。
2. 身為維運人員,我希望這次改動後每日取檔的結果(成功/失敗統計、覆寫、刪遠端、優先序)與改動前完全一致,這樣我不必重新驗證業務行為。
3. 身為開發人員,我希望 SFTP 的連線、列目錄、下載都走 SSH.NET 的 async API,這樣 I/O 不阻塞執行緒,背景服務的執行緒池更健康。
4. 身為開發人員,我希望 `CancellationToken` 串接到 `ConnectAsync`、`ListDirectoryAsync`、`DownloadFileAsync`、`DeleteFileAsync`,這樣取消能在 I/O 層即時生效,而非只在迴圈邊界。
5. 身為開發人員,我希望移除過時的 APM 包裝(`Task.Factory.FromAsync` + `BeginDownloadFile/EndDownloadFile`),改用一行 `await DownloadFileAsync`,這樣下載程式碼更易讀、易維護。
6. 身為開發人員,我希望沒有 async 版本的 `Disconnect` 維持同步呼叫,這樣不引入不存在的 API 或非必要的相依套件。
7. 身為開發人員,我希望本次不為了過濾 `ListDirectoryAsync` 的 `IAsyncEnumerable` 而引入 `System.Linq.Async`,這樣相依保持精簡(MVP)。

## Implementation Decisions

**範圍:** 僅修改 `TEJimporter.Biz/DataFeedBroker.cs`,不新增模組、不改公開介面、不動 DI 接線與 appsettings。

**SSH.NET 2025.1.0 可用 async API(經套件 XML 文件確認):**

| 目前同步呼叫 | 置換為 | 說明 |
|---|---|---|
| `client.Connect()` | `await client.ConnectAsync(ct)` | `BaseClient.ConnectAsync` |
| `client.ListDirectory(path)` | `client.ListDirectoryAsync(path, ct)` | 回傳 `IAsyncEnumerable<ISftpFile>` |
| `BeginDownloadFile`/`EndDownloadFile`(APM) | `await client.DownloadFileAsync(path, stream, ct)` | 取代 `Task.Factory.FromAsync` 包裝 |
| `client.DeleteFile(path)` | `await client.DeleteFileAsync(path, ct)` | |
| `client.Disconnect()` | **不變(維持同步)** | SSH.NET 無 `DisconnectAsync` |

**`ListDirectoryAsync` 的列舉與過濾(關鍵決策):** `ListDirectoryAsync` 回傳 `IAsyncEnumerable<ISftpFile>`,
不能直接接同步 LINQ 的 `.Where(...).ToList()`。為避免引入 `System.Linq.Async`(MVP),改以 `await foreach`
列舉並就地過濾 `IsRegularFile` 收集成 `List<ISftpFile>`;後續 `OrderByDelPriority` 與逐檔迴圈不受影響。

**行為保證(不變):** 一次連線(connect → loop → disconnect,`using` 確保 dispose)、目的目錄自動建立、
無檔記 log 回空結果、下載暫存檔→原子換名(覆寫)→刪遠端、`_del` 優先穩定排序、單檔失敗容錯
(記 log、清 `.tmp`、保留遠端、繼續)、連線/認證失敗整批拋例外、`HostKeyReceived` 指紋驗證,
以上全部維持現狀,僅置換底層呼叫的同步/非同步形式。

## Testing Decisions

**沿用既有整合測試**,本次不新增測試。因為這是行為不變的重構 —— 對外可觀察行為與 `RunAsync` 介面
皆未改變,既有對真實 SFTP server 的整合測試 `DataFeedBrokerTests`(`TEJimporter.Tests`)已涵蓋
下載→換名→刪遠端的端到端流程,可直接作為回歸驗證,確認 async 置換後行為一致。

好的測試只驗證對外行為、不綁實作細節;同步換 async 屬實作細節,不應為此新增綁定實作的測試。

## Out of Scope

- 引入 `System.Linq.Async` 以對 `IAsyncEnumerable` 做 LINQ 過濾 —— 本次以 `await foreach` 替代。
- 為 `Disconnect` 尋找/實作非同步收尾 —— SSH.NET 無此 API,維持同步。
- 任何業務流程、錯誤語意、優先序、設定、DI 接線的變更。
- 新增單元或整合測試。
- 下載後的解壓、轉檔、匯入等後續處理。

## Further Notes

- 本 PRD 承接 `docs/prd-datafeedbroker-sftp.md`(初版建構 PRD),補完其 **User Story 16**
  (`RunAsync` 串接 SFTP 非同步下載)—— 初版實作以同步 / APM 呼叫達成介面,本次才真正
  改用 SSH.NET async API。
- SSH.NET 版本 `2025.1.0`(`TEJimporter.Biz.csproj`)。async 方法清單係讀取 NuGet 套件隨附的
  `Renci.SshNet.xml` 文件確認,非推測。
- 驗證:`dotnet build TEJimporter.Biz/TEJimporter.Biz.csproj`(重點確認 `await foreach`、
  `DownloadFileAsync`、`ConnectAsync` 型別正確)→ `dotnet build` 整個 solution →(若有 SFTP 測試環境)
  跑一次傳檔,確認行為一致且取消能即時中止下載。
- 發佈說明:本專案尚未設定 issue tracker 與 triage label 詞彙,故本 PRD 以檔案形式存於
  `docs/prd-datafeedbroker-async-sftp.md`,未發佈至 issue tracker、未套用 `ready-for-agent` label。
  需要發佈時請先執行 `/setup-matt-pocock-skills`。
