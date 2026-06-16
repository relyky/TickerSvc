using Microsoft.AspNetCore.Builder;
using Serilog;
using TEJimporter.Biz;
using TickerQ.Dashboard.DependencyInjection;
using TickerQ.DependencyInjection;
using TickerQ.Utilities;

// 初始化 source-generated 的 TickerFunction 註冊表
TickerFunctionProvider.Build();

// 宿主用 WebApplication 以承載 TickerQ Dashboard(需 Kestrel/HTTP pipeline)。
// 明設 ContentRootPath 為執行檔目錄:以 Windows 服務執行時工作目錄是 system32，
// 不設則載不到 appsettings.json 與 appsecret。
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

// 改用 Serilog，輸出對象完全由 appsettings 的 Serilog 區段決定
builder.Logging.ClearProviders();
builder.Services.AddSerilog((services, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services));

// 以 Windows 服務執行時套用 WindowsServiceLifetime（非服務環境為 no-op）。
// 置於 ClearProviders 之後以保留 AddWindowsService 預設的 EventLog provider，
// 作為服務啟動故障的安全網。
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "TEJ Importer";
});

// 傳輸設定(公開)綁定 appsettings 的 DataFeed 區段
builder.Services.Configure<DataFeedOptions>(builder.Configuration.GetSection("DataFeed"));
builder.Services.AddSingleton<DataFeedBroker>();

builder.Services.AddTickerQ(options =>
{
  options.AddDashboard((config) =>
  {
    config.SetBasePath("/tickerq");
    config.WithBasicAuth("admin", "tickerq");
  });
});

var app = builder.Build();

// UseTickerQ 啟動排程,並依 AddDashboard 設定掛上 Dashboard 的 UI/API endpoint。
app.UseTickerQ();

await app.RunAsync();
