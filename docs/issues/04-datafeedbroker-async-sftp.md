# Slice 4 — DataFeedBroker 改用 SSH.NET 非同步 API

> Type: AFK · Source PRD: `docs/prd-datafeedbroker-async-sftp.md`

## What to build

把 `DataFeedBroker` 內凡有 async 版本的 SFTP 呼叫,全部置換為 SSH.NET `2025.1.0` 的非同步版本,
並把 `CancellationToken` 一路串接到連線、列目錄與下載。這是**行為不變的內部重構** —— 對外
`RunAsync(CancellationToken)` 介面、回傳的 `DataFeedResult`、下載→原子換名→刪遠端的流程、`_del`
優先序與單檔容錯語意皆不變。

置換對照(經套件隨附 `Renci.SshNet.xml` 文件確認,非推測):

| 目前同步呼叫 | 置換為 |
|---|---|
| `Connect()` | `await ConnectAsync(ct)` |
| `ListDirectory(path)` | `ListDirectoryAsync(path, ct)`(回 `IAsyncEnumerable<ISftpFile>`,以 `await foreach` 列舉並就地過濾 `IsRegularFile`,不引入 `System.Linq.Async`) |
| `BeginDownloadFile`/`EndDownloadFile`(APM,`Task.Factory.FromAsync`) | `await DownloadFileAsync(path, stream, ct)` |
| `DeleteFile(path)` | `await DeleteFileAsync(path, ct)` |
| `Disconnect()` | **維持同步**(SSH.NET 無 `DisconnectAsync`) |

效益:I/O 真正非阻塞、不佔用 thread pool 執行緒;`CancellationToken` 在 I/O 層即時生效,
單檔下載過程本身可即時取消,而非只在逐檔迴圈邊界。

## Acceptance criteria

- [x] `Connect` / `ListDirectory` / 下載 / `DeleteFile` 皆改用對應的 async method,並傳入 `CancellationToken`
- [x] `ListDirectoryAsync` 以 `await foreach` 列舉,就地過濾 `IsRegularFile`,未新增 `System.Linq.Async` 套件依賴
- [x] 下載改用 `DownloadFileAsync`,移除 `Task.Factory.FromAsync` + `Begin/EndDownloadFile` 的 APM 包裝
- [x] `Disconnect()` 維持同步呼叫(未引入不存在的 `DisconnectAsync`)
- [x] 對外 `RunAsync` 介面、`DataFeedResult`、下載流程、`_del` 優先序、單檔容錯與連線/認證失敗語意皆不變
- [x] `dotnet build` 整個 solution 成功
- [x] 既有整合測試 `DataFeedBrokerTests` 通過(行為回歸驗證)

## Blocked by

- None - can start immediately(Slice 1–3 已完成,`DataFeedBroker` 同步版流程已就位)
