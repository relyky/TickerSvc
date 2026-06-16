# Issue 06: 更新 CLAUDE.md 與部署筆記(Dashboard)

## Parent

`docs/prd-tickerq-dashboard.md`

## What to build

把加入 Dashboard 後過時的文件補正,讓「文件先行」的描述與實際架構一致。

- **CLAUDE.md**:
  - 「架構重點」目前載明宿主為 `Host.CreateApplicationBuilder`,改為 `WebApplication.CreateBuilder`,
    並說明「此服務以 Worker 為主、web 為輔:維持 `Sdk.Worker` + `FrameworkReference Microsoft.AspNetCore.App`」。
  - 補一段 TickerQ Dashboard 說明:本機 `http://localhost:8080/tickerq`、Basic Auth 暫用寫死
    `admin`/`tickerq`(認證強化留待後續 stage)、in-memory 運作(執行歷史不跨重啟保留)、
    port 可於 `appsettings.json` 的 `Kestrel:Endpoints` 調整。
- **部署筆記(README 或部署章節)**:
  - port 可於 `appsettings.json` 的 `Kestrel:Endpoints` 調整。
  - Dashboard 預設僅 `localhost` 可連;若改綁非 loopback(如 `0.0.0.0`)才需開 Windows 防火牆 inbound 規則。
  - port 被占會導致服務啟動失敗,失敗會記入 EventLog(`AddWindowsService` 安全網)。

## Acceptance criteria

- [x] CLAUDE.md 的宿主描述更新為 `WebApplication.CreateBuilder`,且不再殘留 `Host.CreateApplicationBuilder` 的舊描述。
- [x] CLAUDE.md 含 Dashboard 段落(位址、認證現況、in-memory、port 可調)。
- [x] 部署筆記含 port 調整、localhost-only(改非 loopback 才需防火牆)、port 衝突→EventLog 三點提醒。
- [x] 文件描述與 Issue 05 實作後的實際行為一致。

## Blocked by

- Issue 05(宿主切換為 Web App 並掛上 TickerQ Dashboard)—— 須待實作定案後文件才能準確描述。
