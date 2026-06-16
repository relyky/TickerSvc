
# SecretBox
秘密盒子

### 暫時打開限制: 變更當前 PowerShell 工作階段的執行原則
Set-ExecutionPolicy -ExecutionPolicy Bypass -Scope Process
 
### 加密 
.\ProtectSecret.ps1 -Mode Encrypt -InputFile appsecret.json -OutputFile appsecret.b64

### 解密
.\ProtectSecret.ps1 -Mode Decrypt -InputFile appsecret.b64 -OutputFile appsecret_restored.json

------

# 使用 `sc.exe` 部署成 windows service 
```bash
# 必需是系統管理員權限
> sc create TEJimporter binPath= "D:\SVN_NOM_IRRIS\TEJ_data_feed\_publish\TEJimporter.exe" start= auto displayname= "TEJ Importer(test)"
> sc description TEJimporter "負責 TEJ 資料傳遞，交付給 FileAgent 送入 IRRIS 使用。"
> sc start TEJimporter
> sc stop TEJimporter
> sc delete TEJimporter
```

------

# TickerQ Dashboard

服務啟動後額外提供 web 介面,供觀測排程作業並手動觸發 `data-feed`/`health-check`。

- 位址:`http://localhost:8080/tickerq`,Basic Auth 帳密 `admin` / `tickerq`。
- **僅本機可連**:預設綁 `localhost`(loopback),不暴露區網。要看 Dashboard 請 RDP 登入伺服器再開瀏覽器。loopback 流量不受防火牆管轄,故無需額外開防火牆規則。
- **port 調整**:於 `appsettings.json` 的 `Kestrel:Endpoints` 區段修改,不必重編譯。
  - ⚠️ port 被占會導致**服務啟動失敗**(Kestrel 綁定例外);失敗會記入 **EventLog**(`AddWindowsService` 安全網)。
- 若日後改綁非 loopback(如 `0.0.0.0`)讓他機連線,**才需**開 Windows 防火牆 inbound 規則。
