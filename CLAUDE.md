# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 專案概觀

TickerSvc 是 .NET 10 的排程服務,核心任務是把資料檔從 SFTP 伺服器排程取回本機,交付下游處理。可在主控台執行,亦可部署為 Windows 服務(ServiceName「TickerSvc」)。

Solution(`TickerSvc.slnx`,新版 `.slnx` 格式)分三個專案:

- **`TickerSvc`** — 宿主(`Microsoft.NET.Sdk.Worker`)。`Program.cs` 組裝 + 排程作業 `DataFeedJob`/`HealthCheckJob`。
- **`TickerSvc.Biz`** — 業務邏輯。核心 `DataFeedBroker`(SFTP 下載流程),搭配 `DataFeedOptions`、`SftpConnectionOptions`、`DataFeedResult`。
- **`TickerSvc.Tests`** — xUnit v3 測試。

## 常用指令

於 repository 根目錄(含 `.slnx`)執行:

```powershell
dotnet build                                  # 建置整個 solution
dotnet run --project TickerSvc                # 以 Development 環境執行(見 launchSettings.json)
dotnet test                                   # 執行所有測試
dotnet test --filter "FullyQualifiedName~DataFeedBrokerOrderingTests"   # 單一測試類別
```

## 架構重點

### Host 組裝(`Program.cs`)— Worker 為主、web 為輔
以 `WebApplication.CreateBuilder` 承載(TickerQ Dashboard 需 Kestrel/HTTP pipeline),但 csproj 維持 `Microsoft.NET.Sdk.Worker`,僅加 `<FrameworkReference Include="Microsoft.AspNetCore.App" />` 借用 ASP.NET Core 能力。三個關鍵設定缺一不可:

1. **`ContentRootPath = AppContext.BaseDirectory`**(經 `WebApplicationOptions` 帶入)—— 以 Windows 服務執行時工作目錄是 `system32`,不設此項會載不到 `appsettings.json` 與 `appsecret`。
2. **Serilog 取代預設 logging**(`ClearProviders` + `AddSerilog` + `ReadFrom.Configuration`),輸出對象完全由 appsettings 的 `Serilog` 區段決定(預設寫 `D:/Log/TickerSvc.log`,每日輪替)。`MinimumLevel.Override` 將 `Microsoft.AspNetCore` 壓到 `Warning`,避免 Dashboard 的 HTTP/SignalR 流量灌入 log。
3. **`AddWindowsService`** 置於 `ClearProviders` **之後**,以保留其預設 EventLog provider 作為服務啟動故障的安全網(含 Kestrel 綁定失敗,如 port 被占)。`ServiceName` 在此設(目前 `"TickerSvc"`,須與 README 的 `sc create` 名一致)。

### TickerQ 排程(source-generated 探索)
作業方法以 `[TickerFunction(name, cronExpression: "%CronTicker:Key%")]` 標註,接收 `TickerFunctionContext` 與 `CancellationToken`。`Program.cs` 開頭呼叫 **`TickerFunctionProvider.Build()`** 初始化 source generator 產生的註冊表——有此標註的類別會**自動探索註冊,不需在 `Program.cs` 手動註冊作業類別**。cron 的 `%Config:Key%` 由 IConfiguration 於執行期解析。

目前兩個作業:`data-feed`(`CronTicker:DataFeed`,每日 07:00)、`health-check`(`CronTicker:HealthCheck`,每 30 分)。`DataFeedJob` 注入 `DataFeedBroker` 執行傳檔;`HealthCheckJob` 僅記心跳 log。

- ⚠️ **cron 必須 6 段式(秒 分 時 日 月 週)**:標準 5 段式會被 parser 拒絕,且**不拋例外**——job 靜默地完全不執行,極難察覺。

### TickerQ Dashboard
web 介面供維運觀測排程作業並**手動觸發** `data-feed`/`health-check`。`AddTickerQ(...).AddDashboard(...)` 設定、`app.UseTickerQ()` 掛載 endpoint(不需手動 `MapDashboardEndpoints`)。
- 位址:`http://localhost:8080/tickerq`,僅本機可連(port 由 appsettings 的 `Kestrel:Endpoints` 設定)。
- 認證:Basic Auth,**目前帳密寫死 `admin`/`tickerq`**(於 `Program.cs` 的 `WithBasicAuth`)。
- 運作 **in-memory**(不引入 EF Core):cron 作業由 source generator seed,可觀測與觸發,但**執行歷史不跨服務重啟保留**。

### 設定 vs 機敏分層(關鍵架構決策)
- **公開傳輸設定** → `DataFeedOptions`,Options pattern 綁 appsettings 的 `DataFeed` 區段(`RemoteSourceDir`、`LocalDestDir`),`DataFeedBroker` 注入 `IOptions<DataFeedOptions>`。

### `DataFeedBroker`(深模組)
封裝整條 SFTP 下載流程,對外只暴露 `RunAsync(CancellationToken)`,回傳 `DataFeedResult`(成功/失敗數、失敗檔名)。直接用 SSH.NET 2025.1.0 的 **async API**(`ConnectAsync`/`ListDirectoryAsync`/`DownloadFileAsync`/`DeleteFileAsync`;`Disconnect` 無 async 版,維持同步)。要點:
- **單檔流程**:下載暫存 `.tmp` → `File.Move` 原子換名(覆寫) → 刪遠端原檔。
- **錯誤語意分層**:連線/認證失敗整批拋例外(機敏取值失敗拋 `SftpConfigurationException`);單檔失敗記 log、清 `.tmp`、保留遠端原檔、繼續下一檔。
- **主機金鑰驗證**:連線前以 `HostKeyReceived` 比對 SHA256 指紋防 MITM。`EvaluateHostKey` 為純函式(未設指紋 fail-open 僅記警告;不符則中止連線)。
- **`_del` 優先**:主檔名(去副檔名)以字面 `_del` 結尾者穩定排序提前傳送(`OrderByDelPriority`/`IsDelPriority`,純函式)。

## 測試(xUnit v3)
`TickerSvc.Biz` 以 `InternalsVisibleTo` 對 `TickerSvc.Tests`/`TickerSvc` 開放 internal 型別(如 `SftpConnectionOptions`)。多數為純函式/單元測試:`DataFeedBrokerOrderingTests`(`_del` 排序)、`DataFeedBrokerHostKeyTests`(`EvaluateHostKey` 指紋判定)、`SftpSecretTests`(SecretBox 解密)。

- ⚠️ **`DataFeedBrokerTests` 是整合測試**,需本機 SFTP server 執行中(`127.0.0.1:22`、`sa/12345678`、存在測試所用的來源目錄),無 server 時會失敗。
- Tests csproj 以 `None Include` 連結 `..\TickerSvc\appsecret.json` 到測試輸出目錄,使 `SecretBox.Unbox` 於執行期讀得到機敏檔。

## 注意事項
- TargetFramework `net10.0`,啟用 `Nullable` 與 `ImplicitUsings`。
- 機敏資料一律走 `appsecret.json` + SecretBox,**不要寫入 appsettings**。
- 部署為 Windows 服務用 `sc.exe`(指令見 README)。改用新 ServiceName 前須先 `sc delete` 舊服務,避免新舊並存。
