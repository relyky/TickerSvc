# TickerSvc

**一個輕量、可觀測、可手動觸發的 .NET 10 排程服務。** 把資料檔從 SFTP 安全取回本機,交付下游處理——每日自動、零人工。

---

## 為什麼是 TickerSvc?

維運人員過去得手動登入 SFTP、逐檔下載資料,費時又容易漏檔。TickerSvc 把這條流程收斂成一個長駐服務,並在幾個關鍵點做對:

- 🕑 **排程即程式碼** — 作業以 `[TickerFunction]` 標註,source generator 自動探索註冊,新增排程不必碰宿主接線。cron 由設定檔解析,改時間不必重編譯。
- 🖥️ **內建 Dashboard,看得到也按得動** — web 介面即時觀測排程狀態,並可**手動觸發**任一作業,不必等下一個排程窗口。
- 🔒 **機敏與設定徹底分層** — SFTP 帳密/指紋走加密的 `appsecret.json`(SecretBox),**永不進版控、永不進 appsettings**;公開傳輸參數才放 appsettings。
- 🛡️ **傳檔有交易語意** — 單檔「下載暫存 → 原子換名 → 刪遠端」;單檔失敗只記錄並保留遠端原檔續傳,不會整批中斷,也不留半截檔。
- 🤝 **防 MITM** — 連線前驗證 SFTP 主機金鑰 SHA256 指紋,指紋不符即中止。
- ⚙️ **一份程式,兩種跑法** — 主控台直接跑開發除錯,或 `sc.exe` 一鍵裝成 Windows 服務上線(含 EventLog 啟動故障安全網)。

技術棧:.NET 10 · TickerQ(排程 + Dashboard)· SSH.NET(async SFTP)· Serilog · Vista.DbPanda(SecretBox)。

---

## 快速開始

```powershell
dotnet build                      # 建置整個 solution
dotnet run --project TickerSvc    # 以 Development 環境執行
dotnet test                       # 執行測試
```

啟動後開 **Dashboard**:`http://localhost:8080/tickerq`（Basic Auth `admin` / `tickerq`，僅本機可連）。
port 於 `appsettings.json` 的 `Kestrel:Endpoints` 調整，不必重編譯。

> ℹ️ Dashboard 預設綁 `localhost`（loopback），不暴露區網——要看請 RDP 登入伺服器再開瀏覽器。loopback 不受防火牆管轄，無需額外開規則。

---

## 部署為 Windows 服務

```bash
# 需系統管理員權限
> sc create TickerSvc binPath= "D:\PathTo\TickerSvc.exe" start= auto displayname= "Ticker Service"
> sc description TickerSvc "負責資料檔排程傳遞，交付下游處理使用。"
> sc start TickerSvc
> sc stop TickerSvc
> sc delete TickerSvc
```

> ⚠️ `binPath` 路徑請與現場實際發佈目錄核對。若先前已用舊名註冊服務，套新名前須先 `sc delete` 舊服務避免並存。
> ⚠️ Dashboard 的 port 被占會導致**服務啟動失敗**（Kestrel 綁定例外），失敗記入 **EventLog**。

---

## 排程作業

| 作業 | 預設排程 | 說明 |
| --- | --- | --- |
| `data-feed` | 每日 07:00 | 從 SFTP 下載資料檔到本機 |
| `health-check` | 每 30 分 | 記心跳 log，供確認服務與排程仍存活 |

兩者皆可在 Dashboard 手動觸發。排程時間於 `appsettings.json` 的 `CronTicker` 區段調整（**cron 為 6 段式：秒 分 時 日 月 週**）。
