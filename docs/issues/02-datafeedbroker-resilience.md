# Slice 2 — 失敗韌性(連線失敗拋例外 / 單檔失敗容錯)

> Type: AFK · Source PRD: `docs/prd-datafeedbroker-sftp.md`

## What to build

在 Slice 1 的 happy-path 流程上疊加失敗處理,使 `DataFeedBroker.RunAsync` 在真實環境的各種失敗下行為明確、可監控,且不會因單一檔案問題而漏掉其他檔。

兩種失敗語意刻意分層:

- **連線/認證失敗(整批致命)**:連不上 SFTP 伺服器或認證失敗時,`RunAsync` 拋例外冒出,讓 TickerQ/Serilog 記為 job 錯誤,觸發監控告警 —— 而非默默地「成功但沒取到檔」。
- **單檔失敗(可容錯)**:某個檔案下載或落地失敗時,記 log、清掉該檔殘留的 `.tmp`、保留該檔的遠端原檔(不刪)、跳過並繼續處理下一檔。整批結束回傳的 `DataFeedResult` 反映成功數、失敗數與失敗檔名清單,並在 log 摘要呈現。

## Acceptance criteria

- [x] SFTP 連線或認證失敗時 `RunAsync` 拋例外,job 在 TickerQ/Serilog 被記為失敗
- [x] 單一檔案下載/落地失敗時,不中斷整批,其餘檔案仍正常處理
- [x] 失敗檔的遠端原檔被保留(下次排程可重試)
- [x] 失敗檔殘留的 `.tmp` 被清除,不污染目的目錄
- [x] 失敗檔計入 `DataFeedResult` 的失敗數與失敗檔名清單
- [x] 執行結束於 log 可看到成功幾筆、失敗幾筆、哪些檔失敗
- [x] solution 可成功 build

## Blocked by

- Slice 1 — 端到端 happy-path SFTP 下載(`docs/issues/01-datafeedbroker-walking-skeleton.md`)
