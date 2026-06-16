# Slice 3 — 機敏 SFTP 連線改由 appsecret.json 全域取值

> Type: AFK · Source PRD: `docs/prd-appsecret-sftp-connection.md`

## What to build

把 `DataFeedBroker` 建立 SFTP 連線所用的機敏資訊,從**寫死的明碼常數**改為從外部機敏檔 `appsecret.json` 取得,透過 `Vista.DbPanda` 套件的**全域靜態方法** `SecretBox.Unbox<TInfo>()` 在需要連線時直接一行式取值(刻意不走 `DataFeedOptions` 的 IOptions/DI 模式,也不另建包裝層)。

端到端行為:服務執行時,`DataFeedBroker` 不再內含 host/帳密常數;它呼叫全域靜態 `SecretBox.Unbox<SftpConnectionOptions>()` 取得連線資訊(函式庫依約定解析機敏檔名與 entropy、讀 `appsecret.json` 並反序列化),以此建立 SFTP 連線完成下載。既有下載/容錯流程行為完全不變——本切片是純粹的「取值來源替換」。

一個完整切片包含:

- **機敏 DTO**:保留型別名 `SftpConnectionOptions`,將 `Password` 欄位**改名為 `Credential`**(對齊 `appsecret.json` 欄位 `Host`/`Port`/`Username`/`Credential`),改為 **public 且可設值屬性**(供外部組件反序列化存取),移除原本的明碼常數預設值。
- **broker 接線**:`DataFeedBroker` 移除寫死的連線常數,改在建立連線前以 `SecretBox.Unbox<SftpConnectionOptions>()` 一行式取得連線資訊。
- **引用與檔案定位**:`TEJimporter.Biz` 加入 `Vista.DbPanda` 引用;`appsecret.json` 設定複製到 Worker 輸出目錄;測試專案連結同一 `appsecret.json` 到其輸出目錄,使全域靜態方法能找到檔。

## Acceptance criteria

- [x] `SftpConnectionOptions` 型別名保留,`Password` 欄位改名為 `Credential`,型別改為 public、移除明碼常數預設值 *(後續演進:rename / 去常數 / 可反序列化均成立;型別於 r118 改回 `internal`,以 `InternalsVisibleTo` 供測試存取)*
- [x] `DataFeedBroker` 不再含任何寫死的連線常數,改以 `SecretBox.Unbox<SftpConnectionOptions>()` 全域靜態方法取得連線資訊
- [x] 不另建全域存取器包裝類別
- [x] `TEJimporter.Biz` 加入 `Vista.DbPanda` 引用
- [x] `appsecret.json` 於建置後出現在 Worker 與測試專案的輸出目錄 *(後續演進:加密後 Worker 改複製 `appsecret.b64`、`appsecret.json` 設為不複製;測試輸出仍連結 `appsecret.json`,單元/整合測試均能讀取)*
- [x] 新增不需 SFTP server 的快速單元測試:直接 `Unbox<SftpConnectionOptions>()` 斷言四欄位等於 `appsecret.json` 值
- [x] 既有 `DataFeedBrokerTests` 整合測試仍通過(下載兩檔、內容相符、遠端清空),證明取值來源替換未破壞下載契約
- [x] solution 可成功 build

## Blocked by

None - can start immediately

## Notes

- 本切片**不**含 `appsecret.json` 的實際加密、機敏檔排除版控、`Vista.DbPanda` 的 DB 功能,以及 `DataFeedBroker` 下載邏輯的任何行為變更。
- `Unbox<TInfo>()` 採無參數多載,機敏檔名與 entropy 由函式庫依約定處理。
