# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 專案概觀

TEJimporter 是 .NET 10 的 Worker Service,排程把 TEJ(台灣經濟新報)資料檔從 SFTP 伺服器取回本機,交付給下游 FileAgent 送入 IRRIS。可在主控台執行,亦可部署為 Windows 服務(ServiceName「TEJ Importer」)。

Solution(`TEJimporter.slnx`,新版 `.slnx` 格式)分三個專案:

- **`TEJimporter`** — Worker Service 宿主。`Program.cs` 組裝、排程作業(`DataFeedJob`、`HealthCheckJob`)、appsettings、appsecret。
- **`TEJimporter.Biz`** — 業務邏輯。核心是 `DataFeedBroker`(SFTP 下載流程),搭配 `DataFeedOptions`、`SftpConnectionOptions`、`DataFeedResult`。
- **`TEJimporter.Tests`** — xUnit v3 測試。

## 常用指令

於 repository 根目錄(含 `.slnx`)執行:

```powershell
dotnet build                                  # 建置整個 solution
dotnet run --project TEJimporter              # 以 Development 環境執行(見 launchSettings.json)
dotnet test                                   # 執行所有測試
dotnet test --filter "FullyQualifiedName~DataFeedBrokerOrderingTests"   # 執行單一測試類別
```

## 架構重點

- **Host 組裝(`Program.cs`)**:`WebApplication.CreateBuilder`(以 web host 承載 TickerQ Dashboard,需 Kestrel/HTTP pipeline)。此服務**以 Worker 為主、web 為輔**:csproj 維持 `Microsoft.NET.Sdk.Worker`,僅加 `<FrameworkReference Include="Microsoft.AspNetCore.App" />` 借用 ASP.NET Core 能力(`WebApplication` + Dashboard 的 SignalR 所需)。`ContentRootPath` 經 `WebApplicationOptions` 帶入;DI、Serilog、`AddWindowsService` 在 web host 上的 API 與一般 generic host 相同。三個關鍵設定:
  1. **`ContentRootPath = AppContext.BaseDirectory`**(經 `WebApplicationOptions` 帶入)—— 以 Windows 服務執行時工作目錄是 `system32`,不設此項會載不到 `appsettings.json` 與 `appsecret`。
  2. **Serilog 取代預設 logging**(`ClearProviders` + `AddSerilog`),輸出對象完全由 appsettings 的 `Serilog` 區段決定(預設寫 `D:/Log/TEJimport.log`,每日輪替)。`Serilog.MinimumLevel.Override` 將 `Microsoft.AspNetCore` 壓到 `Warning`,避免 Dashboard 的 HTTP/SignalR 日常流量灌入 log。
  3. **`AddWindowsService`** 置於 `ClearProviders` 之後,以保留其預設 EventLog provider 作為服務啟動故障的安全網(含 Kestrel 綁定失敗,如 port 被占)。

- **TickerQ Dashboard**:web 介面供維運觀測排程作業並**手動觸發** `data-feed`/`health-check`。`AddTickerQ(...).AddDashboard(...)` 設定、`app.UseTickerQ()` 掛載 endpoint(不需手動 `MapDashboardEndpoints`)。
  - 位址:`http://localhost:8080/tickerq`,僅本機可連(綁 `localhost`)。port 由 appsettings 的 `Kestrel:Endpoints` 區段設定,可調而不必重編譯。
  - 認證:Basic Auth,**目前帳密寫死 `admin`/`tickerq`**(移入 `appsecret` + SecretBox 的強化留待後續 stage)。
  - 運作:**in-memory**(不引入 EF Core),cron 作業由 source generator seed,可觀測與觸發,但**執行歷史不跨服務重啟保留**。

- **TickerQ 排程**:作業方法以 `[TickerFunction(name, cronExpression: "%CronTicker:Key%")]` 標註,接收 `TickerFunctionContext` 與 `CancellationToken`。有此標註的類別會被 source generator 自動探索註冊(`TickerFunctionProvider.Build()`),**不需在 `Program.cs` 手動註冊作業類別**。cron 的 `%Config:Key%` 由 IConfiguration 於執行期解析。目前兩個作業:`data-feed`(每日 07:00)、`health-check`(每 30 分)。
  - ⚠️ **cron 必須 6 段式(秒 分 時 日 月 週)**:填標準 5 段式會被 parser 拒絕,且**不拋例外**——job 靜默地完全不執行,極難察覺。例:每分鐘 `0 * * * * *`。

- **設定 vs 機敏分層(關鍵架構決策)**:
  - **公開傳輸設定** → `DataFeedOptions`,Options pattern 綁定 appsettings 的 `DataFeed` 區段(`RemoteSourceDir`、`LocalDestDir`),`DataFeedBroker` 注入 `IOptions<DataFeedOptions>`。
  - **機敏連線設定** → `SftpConnectionOptions`(host/port/帳密/指紋),**不進 appsettings**。存於 `appsecret.json`,執行期由 `SecretBox.Unbox<SftpConnectionOptions>()`(`Vista.DbPanda` 套件)讀取。加解密流程見 README(`ProtectSecret.ps1` 在 `appsecret.json` ↔ `appsecret.b64` 間轉換)。`appsecret.sample.json` 為範本。

- **`DataFeedBroker`(深模組)**:封裝整條 SFTP 下載流程,對外只暴露 `RunAsync(CancellationToken)`,回傳 `DataFeedResult`(成功/失敗數、失敗檔名)。直接用 SSH.NET 2025.1.0 的 **async API**(`ConnectAsync`/`ListDirectoryAsync`/`DownloadFileAsync`/`DeleteFileAsync`;`Disconnect` 無 async 版,維持同步)。單檔流程:下載暫存檔 → 原子換名 → 刪遠端原檔。錯誤語意分層:連線/認證失敗整批拋例外;單檔失敗記 log、清 `.tmp`、保留遠端、繼續。連線前以 `HostKeyReceived` 驗證主機金鑰指紋防 MITM。主檔名以 `_del` 結尾者穩定排序提前傳送。

- **測試(xUnit v3)**:`TEJimporter.Biz` 以 `InternalsVisibleTo` 對 Tests/TEJimporter 開放 internal 型別。多數為純函式/單元測試(`DataFeedBrokerOrderingTests` 測 `_del` 排序、`DataFeedBrokerHostKeyTests` 測指紋判定、`SftpSecretTests` 測 SecretBox 解密)。⚠️ **`DataFeedBrokerTests` 是整合測試**,需本機 SFTP server 執行中(`127.0.0.1:22`、`sa/12345678`、存在 `/TEJ/` 目錄),無 server 時會失敗。

## 注意事項

- TargetFramework `net10.0`,啟用 `Nullable` 與 `ImplicitUsings`。
- 機敏資料一律走 `appsecret.json` + SecretBox,**不要寫入 appsettings**。
- 部署為 Windows 服務用 `sc.exe`(指令見 README)。

## 文件工作流程

`docs/` 採「文件先行」慣例:重大變更先寫 PRD(`docs/prd-*.md`),再拆成 issue(`docs/issues/NN-*.md`,序號命名)。皆以 markdown 檔形式存放。
