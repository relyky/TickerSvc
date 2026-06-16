# PRD: 加入 TickerQ Dashboard(Worker 兼 Web App)

## Problem Statement

TEJimporter 目前以純 Worker Service(`Host.CreateApplicationBuilder`)執行,排程跑
`data-feed`、`health-check` 兩個作業。維運人員無法在執行期觀測作業狀態,也無法在
「等不到每日 07:00」時手動踢一次取檔 —— 只能改 cron 或重啟服務,再從
`D:/Log/TEJimport.log` 事後翻查結果。缺乏一個可視化、可即時操作的介面。

## Solution

加入 **TickerQ Dashboard**(已安裝 `TickerQ.Dashboard` 10.4.0),提供一個 web 介面讓維運
人員在瀏覽器觀測排程作業、檢視執行狀態,並可**手動觸發** `data-feed`、`health-check`。

由於 Dashboard 是 ASP.NET Core middleware/endpoint,需要 HTTP pipeline,而現有純 Worker
host 沒有 Kestrel,因此把宿主從 `Host.CreateApplicationBuilder` 換成
`WebApplication.CreateBuilder` —— 它是 generic host 的超集,同時支援 `AddWindowsService`、
Serilog、TickerQ 背景排程,並天生帶 Kestrel 與 endpoint routing。服務維持以 Windows 服務
部署(ServiceName「TEJ Importer」),只是額外在 `localhost:8080` 監聽供本機觀測。

Dashboard 採 **in-memory** 運作(不引入 EF Core 持久化):cron 作業由 source generator
seed 進記憶體 store,Dashboard 讀得到、可手動觸發;代價是執行歷史不持久,服務重啟即失憶 ——
此取捨符合「附帶觀測介面」的定位與 MVP 原則。

## User Stories

1. 身為維運人員,我希望用瀏覽器打開一個 Dashboard 看到 `data-feed`、`health-check` 兩個排程作業,這樣我不必翻 log 就能知道排程設定與狀態。
2. 身為維運人員,我希望在 Dashboard 手動觸發 `data-feed`,這樣每日 07:00 之外臨時需要取檔時,不必改 cron 或重啟服務。
3. 身為維運人員,我希望在 Dashboard 手動觸發 `health-check`,這樣我能即時驗證健康檢查邏輯而不必等下一個 30 分整點。
4. 身為維運人員,我希望 Dashboard 只在本機(`localhost`)可連,這樣這個能觸發真實取檔作業的介面不暴露在區網,降低風險。
5. 身為維運人員,我希望要看 Dashboard 時透過 RDP 登入伺服器再開瀏覽器,這樣存取受作業系統登入控管。
6. 身為維運人員,我希望 Dashboard 的監聽 port 可在 `appsettings.json` 調整,這樣與其他服務 port 衝突時不必重新編譯。
7. 身為維運人員,我希望這次加入 Dashboard 後,原本的每日排程取檔、健康檢查行為完全不變,這樣我不必重新驗證既有業務。
8. 身為維運人員,我希望 Dashboard 的日常 HTTP/SignalR 流量不灌進 `D:/Log/TEJimport.log`,這樣真正重要的 data-feed 執行記錄不被雜訊稀釋。
9. 身為維運人員,我希望服務若因 port 被占而啟動失敗時,EventLog 仍有記錄,這樣服務起不來時我查得到原因。
10. 身為開發人員,我希望宿主換成 `WebApplication.CreateBuilder` 後,既有的 `ContentRootPath`、Serilog、`AddWindowsService` 三項關鍵設定原樣保留,這樣以 Windows 服務執行時仍載得到 `appsettings.json` 與 `appsecret`。
11. 身為開發人員,我希望維持 `Microsoft.NET.Sdk.Worker` 並只加 `FrameworkReference Microsoft.AspNetCore.App`,這樣專案語意仍是「Worker 為主、web 為輔」,不被 Web SDK 帶進用不到的慣例。
12. 身為開發人員,我希望補上 `TickerQ.Dashboard` 套件參考且版本與 `TickerQ` 主套件對齊(10.4.0),這樣 build 得過且子套件不混版。
13. 身為開發人員,我希望不引入 EF Core 持久化 store,這樣不新增 DbContext、migration、連線字串等範圍膨脹。
14. 身為部署人員,我希望 Kestrel 綁 `localhost` 高位 port 不需 netsh urlacl 保留、不需開防火牆,這樣部署無額外手續。

## Implementation Decisions

**宿主變更:** `Program.cs` 的宿主從 `Host.CreateApplicationBuilder(HostApplicationBuilderSettings)`
換成 `WebApplication.CreateBuilder(WebApplicationOptions)`。`WebApplicationOptions` 帶
`Args = args` 與 `ContentRootPath = AppContext.BaseDirectory`(後者**必須保留** —— 以 Windows
服務執行時工作目錄是 `system32`,不設則載不到 `appsettings.json` 與 `appsecret`)。

**保留現有三項組裝(API 在 `WebApplicationBuilder` 上相同,原樣搬移):**

| 設定 | 處置 |
|---|---|
| `ContentRootPath = AppContext.BaseDirectory` | 改由 `WebApplicationOptions` 帶入,語意不變 |
| `ClearProviders` + `AddSerilog`(`ReadFrom.Configuration`/`Services`) | 不變 |
| `AddWindowsService(ServiceName = "TEJ Importer")` | 不變,維持置於 `ClearProviders` 之後以保留 EventLog 安全網 |
| `Configure<DataFeedOptions>` + `AddSingleton<DataFeedBroker>` | 不變 |
| `TickerFunctionProvider.Build()` / `app.UseTickerQ()` | 不變(`UseTickerQ` 收 `IHost`,`WebApplication` 即 `IHost`) |

**csproj(`TEJimporter`):**
- SDK 維持 `Microsoft.NET.Sdk.Worker`,新增 `<FrameworkReference Include="Microsoft.AspNetCore.App" />`(`WebApplication` 與 Dashboard 的 SignalR 依賴所需)。
- 新增 `<PackageReference Include="TickerQ.Dashboard" Version="10.4.0" />`,與 `TickerQ` 主套件同版。

**Dashboard 設定(`AddTickerQ` 內):** 維持現有 `options.AddDashboard(config => { config.SetBasePath("/tickerq"); config.WithBasicAuth("admin", "tickerq"); })`。endpoint 由 `app.UseTickerQ()` 內部掛載,**不需**手動 `MapDashboardEndpoints`(經 probe 實測確認:`UseTickerQ()` 後 `/tickerq` UI 與 `/tickerq/dashboard/cron-tickers` API 即可用)。

**監聽位址:** `http://localhost:8080`,透過 `appsettings.json` 標準 `Kestrel:Endpoints` 區段設定(`WebApplication.CreateBuilder` 自動讀取,`Program.cs` 不寫死)。綁 `localhost` 收斂暴露面、且 loopback 流量不受防火牆管轄。

**Store:** in-memory(不掛 EF Core)。cron 作業由 source generator seed,Dashboard 讀得到並可手動觸發;不持久化執行歷史。

**Serilog 降噪:** `appsettings.json` 的 `Serilog.MinimumLevel.Override` 既有物件**新增一條** `"Microsoft.AspNetCore": "Warning"`,壓掉 Dashboard 日常 HTTP/SignalR 的 Information 級雜訊,同時保留其錯誤(如 Kestrel 綁定失敗、500)。

**啟動尾段形狀:**

```csharp
var app = builder.Build();
app.UseTickerQ();          // 啟動 scheduler + 掛 Dashboard endpoint
await app.RunAsync();
```

## Testing Decisions

**本次不新增測試。** 變更集中在宿主組裝層(`Program.cs` 為 top-level statements,無可單測的純
函式輸出)與設定檔(csproj / appsettings)。為 host 啟動硬寫測試屬過度工程,違反 MVP。

好的測試只驗證對外行為、不綁實作細節;宿主型別由 Worker host 換成 web host 屬實作層,
不應為此新增綁定實作的測試。既有測試(`DataFeedBrokerOrderingTests`、`HostKeyTests`、
`SftpSecretTests` 純函式/解密單元測試,`DataFeedBrokerTests` 整合測試)涵蓋的業務行為本次不變,
作為回歸即可。

**驗證(最高層 seam,手動真實執行):** `dotnet build` 整個 solution → `dotnet run --project TEJimporter`
→ 瀏覽器開 `http://localhost:8080/tickerq`,以 `admin`/`tickerq` 登入 → 確認看得到兩個作業 →
手動觸發 `health-check`,確認 log 出現對應執行記錄。此即 probe 已驗證可行的端到端路徑。

## Out of Scope

- **Dashboard 認證強化** —— 帳密維持寫死 `admin/tickerq`,移入 `appsecret` + SecretBox 的處置**留待後續 stage**(經探測:`SecretBox.Unbox<T>(secretFileName, entropyHex)` 支援指定機敏檔,屆時可開第二個機敏檔而不動現有 `appsecret`)。
- **EF Core 持久化 store** —— 不引入,故執行歷史不跨重啟保留。
- **HTTPS** —— 純內網 localhost,不上 TLS(避免憑證管理)。
- **非 loopback 對外存取** —— 若日後改綁 `0.0.0.0` 才需開 Windows 防火牆 inbound 規則,不在本次範圍。
- 任何 `DataFeedBroker` 業務流程、錯誤語意、優先序、DI 接線、SFTP 設定的變更。

## Further Notes

- **port 衝突會導致服務啟動失敗**:8080 被占時 Kestrel 拋例外,服務起不來 —— 此時 `AddWindowsService` 保留的 EventLog 安全網會記錄,不致無聲失敗。已確認部署機 8080 未被占用。
- **部署面不需額外程式碼**,僅需於 README/部署筆記提醒:① port 可於 `appsettings.json` 的 `Kestrel:Endpoints` 調整;② Dashboard 預設僅 `localhost` 可連,改綁非 loopback 才需開防火牆。
- **CLAUDE.md 待更新**:其「架構重點」目前載明宿主為 `Host.CreateApplicationBuilder`,本次改為 `WebApplication.CreateBuilder` 後須同步修訂該描述,並補一段 Dashboard 說明(localhost:8080、in-memory、暫用寫死帳密、port 可調)。
- **設計探測來源**:Dashboard API 形狀、`UseTickerQ(IHost)` 簽章、in-memory 可手動觸發、SignalR 依賴(`Microsoft.AspNetCore.SignalR.Core`)等,皆以反射讀取 10.4.0 套件公開型別 + 實際起 web host 打 HTTP 驗證,非推測。
- **發佈說明**:本專案尚未設定線上 issue tracker 與 triage label 詞彙(`docs/issues/NN-*.md` 為檔案式慣例),故本 PRD 以檔案形式存於 `docs/prd-tickerq-dashboard.md`,未發佈至 issue tracker、未套用 `ready-for-agent` label。需要發佈時請先執行 `/setup-matt-pocock-skills`。
