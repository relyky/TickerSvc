# Issue 05: 宿主切換為 Web App 並掛上 TickerQ Dashboard

## Parent

`docs/prd-tickerq-dashboard.md`

## What to build

一條端到端切片:把 TEJimporter 的宿主從純 Worker host 換成 web host,讓 TickerQ Dashboard
掛得起來,維運人員可在本機瀏覽器觀測排程作業並手動觸發。

完成後,服務仍以 Windows 服務(ServiceName「TEJ Importer」)部署、排程行為不變,額外在
`http://localhost:8080/tickerq` 提供 Dashboard。Dashboard 採 in-memory 運作(不引入 EF Core)。

包含的整合層:

- **csproj(`TEJimporter`)**:SDK 維持 `Microsoft.NET.Sdk.Worker`,新增
  `<FrameworkReference Include="Microsoft.AspNetCore.App" />`,新增
  `<PackageReference Include="TickerQ.Dashboard" Version="10.4.0" />`(與 `TickerQ` 主套件同版)。
- **宿主(`Program.cs`)**:`Host.CreateApplicationBuilder` 換成
  `WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory })`。
  `ContentRootPath` **必須保留**(Windows 服務工作目錄為 `system32`,不設則載不到 appsettings/appsecret)。
  既有的 `ClearProviders`+`AddSerilog`、`AddWindowsService("TEJ Importer")`(置於 ClearProviders 之後)、
  `Configure<DataFeedOptions>`+`AddSingleton<DataFeedBroker>`、`TickerFunctionProvider.Build()`、
  `AddTickerQ(...AddDashboard(SetBasePath("/tickerq").WithBasicAuth("admin","tickerq")))` 全部原樣保留。
- **監聽位址(`appsettings.json`)**:新增 `Kestrel:Endpoints` 區段綁 `http://localhost:8080`
  (`WebApplication.CreateBuilder` 自動讀取,`Program.cs` 不寫死)。
- **Serilog 降噪(`appsettings.json`)**:`Serilog.MinimumLevel.Override` 既有物件新增一條
  `"Microsoft.AspNetCore": "Warning"`,壓掉 Dashboard 日常 HTTP/SignalR 的 Information 級雜訊,
  保留其錯誤(Kestrel 綁定失敗、500 等)。
- **啟動尾段**:`var app = builder.Build(); app.UseTickerQ(); await app.RunAsync();`
  (endpoint 由 `UseTickerQ()` 內部掛載,**不需**手動 `MapDashboardEndpoints` —— 經 probe 實測確認)。

## Acceptance criteria

- [x] `dotnet build` 整個 solution 通過。
- [x] `dotnet run --project TEJimporter` 後,服務在 `http://localhost:8080` 監聽。
- [x] 瀏覽器開 `http://localhost:8080/tickerq`,以 `admin`/`tickerq` 登入,看得到 `data-feed`、`health-check` 兩個作業。
- [x] 在 Dashboard 手動觸發 `health-check`,log 出現對應執行記錄。
- [x] 既有排程作業(每日 07:00 `data-feed`、每 30 分 `health-check`)行為不變。
- [x] 既有測試(`dotnet test`)維持通過(整合測試 `DataFeedBrokerTests` 需 SFTP server,無 server 時依現況略過/失敗)。
- [ ] Dashboard 開著操作時,`D:/Log/TEJimport.log` 不被 HTTP/SignalR 的 Information 級記錄灌入;Kestrel 綁定失敗等錯誤仍記。
  - 待驗:設定已就位(`Serilog.MinimumLevel.Override` 含 `Microsoft.AspNetCore: Warning`),但尚無今日新版組建產生的 log 可比對。需以本次 build 的新版乾淨重跑、開 Dashboard 操作後,翻當日 `D:/Log/TEJimportYYYYMMDD.log` 確認無 `Microsoft.AspNetCore [INF]` 行。

## Blocked by

None - can start immediately
