# PRD:TEJimporter SFTP 安全性修補(機密移出版控 + 主機金鑰驗證)

## Problem Statement

維運人員需要 TEJimporter 安全地透過 SFTP(密碼認證)排程下載 TEJ 資料檔。
目前有兩個安全缺口:

1. 明文 SFTP 帳密檔 `appsecret.json` 與部署用 `appsecret.b64` 都被簽入 SVN,
   任何有 repo 讀取權者皆可取得連線資訊。
2. SFTP 連線未驗證伺服器主機金鑰,SSH.NET 預設不驗證,使密碼帳密可能被同網段
   偽冒主機(MITM)竊取。

## Solution

把兩個機密檔移出版控並加入 `svn:ignore`(本機保留、部署期於目標機產生);
為 SFTP 連線加上主機金鑰 SHA256 指紋驗證——比對 appsecret 內預存的指紋,
不符即中止連線。未設定指紋時採 fail-open(記警告仍連線)以維持向後相容,
待維運填入指紋並重新封箱後即自動轉為強制驗證。

## User Stories

1. 身為資安稽核者,我希望 SFTP 帳密不出現在 SVN 版控與歷史中,以免憑證外洩。
2. 身為維運人員,我希望機密檔被 `svn:ignore`,以免日後不小心又把它加回版控。
3. 身為維運人員,我希望移出版控後本機仍保留機密檔,讓本機 build/run/測試不中斷。
4. 身為部署負責人,我希望 `appsecret.b64` 於部署期在目標機產生(DPAPI 機器綁定),
   而非隨原始碼散佈。
5. 身為服務維運者,我希望 SFTP 連線會驗證伺服器主機金鑰指紋,以防 MITM 偽冒主機。
6. 身為服務維運者,我希望主機金鑰指紋不符時連線立即中止並記錯誤,以利即時告警。
7. 身為維運人員,我希望把預期指紋(SHA256)存在 SFTP 連線設定中集中管理。
8. 身為維運人員,我希望設定指紋時可帶或不帶 `SHA256:` 前綴皆能正確比對,降低填寫錯誤。
9. 身為現役服務擁有者,我希望在尚未設定指紋前服務不被立刻中斷,而是記警告後續連,
   以便平滑導入。
10. 身為開發者,我希望指紋比對邏輯抽成純函式並有單元測試,免依賴實機 SFTP server。
11. 身為值班人員,我希望「未設定指紋」會出現明確警告與實際指紋值,方便我補上設定。

## Implementation Decisions

- **模組一:`SftpConnectionOptions`(`TEJimporter.Biz`)** — 機密連線設定。新增
  `HostKeyFingerprintSha256`(string,預設空)。空值代表不驗證(fail-open)。
  指紋雖屬公開資訊,依決定置於連線設定以集中管理;故現有 `appsecret.b64` 需重新
  封箱(re-box)才會帶入此欄位。
- **模組二:`DataFeedBroker`(`TEJimporter.Biz`)— 深模組** — 在 `Connect()` 前訂閱
  SSH.NET `HostKeyReceived` 事件(官方查證:宣告於 `BaseClient`,須先訂閱;設
  `e.CanTrust=false` 會使 `KeyExchange` 拋 `SshConnectionException`,符合 `RunAsync`
  既有「連線失敗拋例外」契約)。比對採 `e.FingerPrintSHA256`(OpenSSH 非填充 base64、
  無前綴)。
- **指紋判定純函式介面**:`EvaluateHostKey(string? expected, string actualSha256)
  → HostKeyDecision { NotConfigured, Match, Mismatch }`。規則:trim、容許並剝除
  `SHA256:` 前綴、空值回 `NotConfigured`、其餘以 Ordinal 比對。事件 handler 依結果
  設 `CanTrust` 並記 log(`NotConfigured`→Warning 且 CanTrust=true;`Mismatch`→Error
  且 CanTrust=false)。沿用本檔既有 `IsDelPriority`/`OrderByDelPriority` 的可測接縫慣例。
- **版控變更(非程式模組)**:`svn delete --keep-local` 兩機密檔 + 於 `TEJimporter`
  目錄 `svn propset svn:ignore`(含兩檔名)。不 commit,交由維運以正常簽入流程處理。
  csproj 不動。

## Testing Decisions

- 好測試只驗外部行為,不綁實作細節。指紋驗證的可觀察行為集中在純函式 `EvaluateHostKey`
  的回傳值,故對它做表格式測試,**不需 SFTP server**。
- 受測模組:`DataFeedBroker.EvaluateHostKey`。案例:未設定→`NotConfigured`;
  完全相符→`Match`;帶 `SHA256:` 前綴仍相符→`Match`;大小寫/內容不符→`Mismatch`;
  前後空白可容忍。
- 既有 prior art:`DataFeedBrokerOrderingTests`(對 `IsDelPriority`/`OrderByDelPriority`
  的純函式 `[Theory]`/`[Fact]` 測試)即同型樣板,新測試比照撰寫。
- 事件 handler 與 `Connect()` 串接屬整合層,由既有需實機的 `DataFeedBrokerTests` 覆蓋,
  本次不新增整合測試。

## Out of Scope

- 路徑穿越強化(遠端檔名驗證)、弱密碼/改金鑰認證、DPAPI 範圍確認。
- 既有測試 `SftpSecretTests`/`DataFeedBrokerTests` 對機密與實機 SFTP 的依賴調整
  (CI 佈建機密)——僅列為已知連帶影響。
- 實際輪換現行帳密、產生/封箱新的 `appsecret.b64`(需維運操作與真實憑證)。

## Further Notes

- ⚠️ 連帶影響:全新 checkout / CI 不再有 `appsecret.json`,`SftpSecretTests` 與
  `DataFeedBrokerTests` 在未佈建機密時會失敗;`appsecret.b64` 須改由部署期產生。
- 啟用強制驗證的操作:於明文 `appsecret.json` 補 `HostKeyFingerprintSha256`(可用
  `ssh-keyscan -t <type> <host> | ssh-keygen -lf -` 取得 SHA256 指紋),再重新封箱成
  `appsecret.b64`。完成前維持 fail-open(僅警告)。
