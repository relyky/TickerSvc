# Slice 1 — 端到端 happy-path SFTP 下載(walking skeleton)

> Type: AFK · Source PRD: `docs/prd-datafeedbroker-sftp.md`

## What to build

打通 `DataFeedBroker` 的端到端 happy path:由 `DataFeedJob`(每日 07:00 既有排程)觸發,連上 SFTP 伺服器,列出來源目錄 `/TEJ/` 根目錄的所有檔案,逐檔下載到本機目的目錄,每檔以「下載到暫存檔 → 原子換名 → 刪遠端原檔」的方式落地,結束回傳結構化結果。

範圍含完成此路徑所需的全部接線與型別:

- `DataFeedBroker` 由 `internal` 改 `public`,建構式注入 `ILogger<DataFeedBroker>` 與 `IOptions<DataFeedOptions>`,對外只暴露 `public async Task<DataFeedResult> RunAsync(CancellationToken ct)`。直接使用 SSH.NET 的 `SftpClient`,不經 `SftpMan`。
- `SftpConnectionOptions`:機敏連線設定(host=`127.0.0.1`、port=`22`、user=`sa`、password=`12345678`),本階段以程式碼常數集中於單一結構。
- `DataFeedOptions`:公開傳輸設定 POCO(`RemoteSourceDir`、`LocalDestDir`),對應 `appsettings.json` 的 `DataFeed` 區段。
- `DataFeedResult`:結果 record(成功數 / 失敗數 / 失敗檔名清單)。
- 接線:`TEJimporter` 加 ProjectReference → `TEJimporter.Biz`;`TEJimporter.Biz` 加 `Microsoft.Extensions.Options` 套件;`Program.cs` 以 `Configure<DataFeedOptions>` 綁定並註冊 `DataFeedBroker` 到 DI;`DataFeedJob` 注入並 `await broker.RunAsync(cancellationToken)`;`appsettings.json` 新增 `DataFeed` 區段。

流程細節:整批一次連線(connect → loop → disconnect,以 `using` 確保 dispose);目的目錄不存在時自動建立;本機已存在同名正式檔則覆寫;`/TEJ/` 無檔時記 log 並回傳空結果(成功 0 / 失敗 0);`CancellationToken` 串接 SSH.NET 非同步下載。

本切片只處理 happy path,失敗韌性留待 Slice 2。

## Acceptance criteria

- [x] `DataFeedBroker` 為 `public`,提供 `RunAsync(CancellationToken)` 回傳 `DataFeedResult`
- [x] 連線設定集中於 `SftpConnectionOptions`(常數),傳輸設定由 `appsettings.json` 的 `DataFeed` 區段經 `IOptions<DataFeedOptions>` 注入 *(後續演進:連線設定已於 Slice 3 改為由 `appsecret` 取值;集中於 `SftpConnectionOptions` 與 IOptions 傳輸設定仍成立)*
- [x] `DataFeedJob` 經 DI 取得 `DataFeedBroker` 並於排程觸發時呼叫 `RunAsync`
- [x] 將檔案放上 SFTP `/TEJ/` 後執行,檔案完整出現在 `D:\MY_SFTP_DIR`,且遠端原檔被刪除
- [x] 下載採「`.tmp` → 原子換名」,過程中不會在目的目錄留下半截可見的正式檔
- [x] 本機已存在同名正式檔時被新下載覆寫
- [x] 目的目錄不存在時自動建立
- [x] `/TEJ/` 無檔時記 log 並回傳成功 0 / 失敗 0 的結果,不報錯
- [x] solution 可成功 build

## Blocked by

None - can start immediately
