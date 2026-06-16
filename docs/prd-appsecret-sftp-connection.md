# PRD: 以全域靜態方法取得機敏 SFTP 連線資訊

## Problem Statement

`DataFeedBroker` 建立 SFTP 連線所需的 host、port、帳號、密碼目前是**寫死在程式碼裡的明碼常數**(`SftpConnectionOptions`)。這有兩個問題:機敏資訊進了原始碼與版控,且要換連線參數就得重新編譯。維運與資安上都不理想。開發者已新增外部機敏檔 `appsecret.json`(現為明碼,未來會加密),希望連線資訊改從此檔取得,而不是寫死在程式裡。

## Solution

連線機敏資訊改由外部檔 `appsecret.json` 提供,透過 `Vista.DbPanda` 套件的**全域靜態方法** `SecretBox.Unbox<TInfo>()` 在需要連線時直接取值(刻意不走 `DataFeedOptions` 的 IOptions/DI 模式)。此方法把「機敏檔讀取/解密/反序列化」封裝在函式庫一處;明碼階段直接讀,未來檔案加密後由函式庫端依同一呼叫處理,呼叫端不需變動。連線資訊與程式碼解耦後,換參數不必重編譯,機敏值也不再散落在原始碼中。

本功能刻意**不採用** `DataFeedOptions` 所用的 IOptions/DI 模式——機敏連線資訊走全域靜態方法取值,與公開可調的傳輸設定(走 appsettings + IOptions)在取值方式上明確區隔。

## User Stories

1. 身為維運人員,我希望 SFTP 連線參數放在 `appsecret.json` 而非程式碼,這樣換主機或帳密時不必重新編譯。
2. 身為資安人員,我希望連線密碼不再以明碼常數存在原始碼與版控歷史中,這樣降低機敏外洩風險。
3. 身為資安人員,我希望機敏檔未來可加密,且切換到加密時呼叫端不需變動,這樣導入加密的成本與風險最小。
4. 身為開發人員,我希望用函式庫的全域靜態方法直接取連線資訊,任何地方都能直接呼叫,這樣不必為機敏值建立 DI 接線或額外的包裝層。
5. 身為開發人員,我希望機敏檔的檔名、entropy 與解密細節由函式庫端依約定處理,這樣呼叫端保持極簡、一行即取得連線資訊。
6. 身為開發人員,我希望機敏連線資訊(全域靜態方法)與公開傳輸設定(IOptions)在取值方式上明確區隔,這樣兩類設定的性質一眼可辨。
7. 身為開發人員,我希望 `DataFeedBroker` 改用全域靜態方法取得連線資訊後,既有下載流程行為完全不變,這樣是純粹的取值來源替換、不影響功能。
8. 身為開發人員,我希望反序列化目標型別的欄位對齊 `appsecret.json`(Host/Port/Username/Credential),這樣設定檔與程式型別一致、不需額外對應。
9. 身為維運人員,我希望機敏檔在執行期能被正確定位(複製到輸出目錄),這樣服務啟動後能順利讀到連線資訊。
10. 身為測試人員,我希望有一個不需 SFTP server 的快速測試,直接驗證機敏檔能正確解開成連線型別的四個欄位,這樣解密/對應一旦壞掉能被立即隔離。
11. 身為測試人員,我希望既有的 `DataFeedBroker` 整合測試在改用機敏檔取值後仍能通過,這樣證明替換沒有破壞下載契約。

## Implementation Decisions

**取值機制(關鍵架構決策):**

- 採 `Vista.DbPanda` 的**全域靜態方法** `SecretBox.Unbox<TInfo>()`(無參數多載,函式庫依約定自行解析機敏檔名與 entropy),在 `DataFeedBroker` 建立連線前**直接一行式呼叫**取得連線資訊。**不**另建包裝用的全域存取器類別。
- 與 `DataFeedOptions`(公開傳輸設定,走 appsettings + IOptions)在取值方式上刻意區隔。
- `SecretAes`(`Vista.DbPanda`)保留供未來 `appsecret.json` 加密。

**型別變更:**

- `SftpConnectionOptions`(機敏 DTO)— **保留型別名**,將 `Password` 欄位**改名為 `Credential`**,對齊 `appsecret.json` 欄位 `Host`/`Port`/`Username`/`Credential`。改為 **public 且可設值屬性**(反序列化由外部組件 `Vista.DbPanda` 執行,需能存取型別與成員),移除原本的明碼常數預設值。

**接線:**

- `DataFeedBroker` 移除內嵌的明碼連線常數,改以全域靜態方法取得連線資訊;下載/容錯流程其餘不變。
- `TEJimporter.Biz` 加入 `Vista.DbPanda` 引用。
- `appsecret.json` 設定為複製到輸出目錄(Worker 與測試專案皆需),使全域靜態方法於執行期能讀到。

## Testing Decisions

- **好的測試**:只驗證對外行為,不綁實作細節。
- **新增一個快速單元測試**:直接呼叫 `SecretBox.Unbox<SftpConnectionOptions>()` 斷言解出的 `Host`/`Port`/`Username`/`Credential` 等於 `appsecret.json` 的值。此測試不需 SFTP server、毫秒級,守住「機敏檔解密 + DTO 欄位對應」這個曾兩度出錯(回傳 null 造成 NRE)的脆弱點。
- **沿用既有整合測試**:`TEJimporter.Tests` 的 `DataFeedBrokerTests`(對真實 SFTP server:自上傳兩檔 → `RunAsync` → 驗證落地、內容相符、遠端清空)作為端到端回歸,證明 broker 改用機敏檔取值後下載契約不變。
- **測試前置**:`appsecret.json` 需連結進測試專案輸出目錄,否則全域靜態方法找不到檔;其內容須與測試 Arrange 上傳所用的連線參數一致。

## Out of Scope

- `appsecret.json` 的**實際加密**(`SecretAes` 套用、entropy 產生與管理)—— 本次僅明碼讀取。
- 把機敏檔自版控排除(`svn:ignore`)或機敏管理流程 —— 依使用者「現用明碼檔」暫不處理。
- `DataFeedOptions`(公開傳輸設定)的任何變動 —— 維持 IOptions 模式不動。
- `Vista.DbPanda` 的資料庫存取功能(`ConnProxy`/Dapper 擴充等)。
- `DataFeedBroker` 下載/容錯邏輯的任何行為變更。

## Further Notes

- **無參數 `Unbox<TInfo>()` 多載**:函式庫依約定自行解析機敏檔名與 entropy。實作期已以快速單元測試與整合測試實跑確認可正確解出明碼 `appsecret.json`。
- **既有契約延續**:因下載成功即刪遠端,`DataFeedBroker` 的冪等性與錯誤語意分層(連線失敗拋例外 / 單檔失敗容錯)不受本次取值來源替換影響。
- **發佈說明**:本專案尚未設定 issue tracker 與 triage label 詞彙,故本 PRD 以檔案形式存於 `docs/prd-appsecret-sftp-connection.md`,未發佈至 issue tracker、未套用 `ready-for-agent` label。
