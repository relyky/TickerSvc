---
description: 分析 SVN 變更，建議 commit message 並執行簽入（token 精簡版：摘要式 diff、按需取單檔）
allowed-tools: >-
  Bash(svn status:*)
  Bash(svn diff:*)
  Bash(svn info:*)
  Bash(svn log:*)
  Bash(svn list:*)
  Bash(svn cat:*)
  Bash(svn blame:*)
  Bash(svn update:*)
  Bash(svn add:*)
  Bash(svn delete:*)
  Bash(svn rm:*)
  Bash(svn move:*)
  Bash(svn mv:*)
  Bash(svn copy:*)
  Bash(svn cp:*)
  Bash(svn commit:*)
---

根據以下 SVN 變更資訊，建議一個簡潔的 commit message，經確認後執行 SVN 簽入。

## SVN Status（變更檔清單與類型）

```
!`svn status`
```

> 上方僅注入 `svn status`（檔名 + 變更類型 M/A/D），**未載入任何逐行 diff** 以節省 token。
> `svn status` 對多數情況已足以判斷主題與切分；需要判斷某檔的變更語意時，再針對該檔
> 執行 `svn diff <檔案>` 取全文（按需、單檔，由 Bash 工具執行）。

## 執行環境（強制）

- **所有 `svn` 指令一律用 Bash 工具（UTF-8）執行，禁止 PowerShell** —— 否則中文 commit message 會變亂碼（PowerShell 以 CP950 做 narrow-argv 轉換所致，與 `chcp` 無關）。

## 規則

1. 使用繁體中文撰寫 commit message
2. 使用 conventional commit 前綴：`feat:` 新功能、`fix:` 修復、`refactor:` 重構、`chore:` 雜項、`docs:` 文件
3. 第一行為摘要（重點描述「為何」而非「做了什麼」），不超過 72 字元
4. 視變更幅度補上「變更摘要」區塊，列出各檔案說明（格式：`- 檔案名稱 (變更說明)`）
5. 如果變更涉及多個不相關的修改，建議分開 commit 並列出各自的 message
6. 若沒有任何變更，回報「目前沒有待 commit 的變更」並結束

## 流程

1. 依上方注入的 **SVN Status**分析變更，產生建議的 commit message。
   - 多數情況下 status（檔案+類型）即足以判斷主題與切分；**不需逐行 diff**。
   - 僅當需要判斷某檔的變更語意（例如分辨 `feat`/`fix`/`refactor`、或評估是否含機敏資料/非預期改動）時，才針對**該特定檔案**執行 `svn diff <檔案>` 取全文。**勿一次全量 `svn diff`**。
   - 上方注入的 status 即為事實依據，簽入前**不需重新全量 diff** 確認。
2. 使用 AskUserQuestion 向使用者展示建議的 message，詢問是否同意簽入
3. 若使用者同意，**用 Bash 工具**執行 `svn commit -m "message"` 簽入所有已變更的檔案（不含 `?` 未版控檔案）
4. 若使用者提供修改意見，調整 message 後再次確認
5. 簽入完成後回報 revision 編號
