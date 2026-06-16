---
description: 分析 SVN 變更，建議 commit message 並執行簽入（完整 diff 版：注入全量 svn diff）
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

## SVN Status

```
!`svn status`
```

## SVN Diff

```
!`svn diff`
```

## 執行環境（強制）

- **所有 `svn` 指令一律使用 Bash 工具執行，禁止使用 PowerShell。**
- 原因：PowerShell 在傳遞中文參數給原生 `svn.exe` 時，會以系統 ANSI 碼頁（本機為 CP950/Big5）做 narrow-argv 轉換，而 svn 未以 CP950 解讀，導致中文 commit message 被存成亂碼（mojibake）。此問題與 console 的 `chcp` 無關，改用 Bash（UTF-8 環境）即可正常。

## 規則

1. 使用繁體中文撰寫 commit message
2. 使用 conventional commit 前綴：`feat:` 新功能、`fix:` 修復、`refactor:` 重構、`chore:` 雜項、`docs:` 文件
3. 第一行為摘要（重點描述「為何」而非「做了什麼」），不超過 72 字元
4. 視變更幅度補上「變更摘要」區塊，列出各檔案說明（格式：`- 檔案名稱 (變更說明)`）
5. 如果變更涉及多個不相關的修改，建議分開 commit 並列出各自的 message
6. 若沒有任何變更，回報「目前沒有待 commit 的變更」並結束

## 流程

1. 分析變更，產生建議的 commit message
2. 使用 AskUserQuestion 向使用者展示建議的 message，詢問是否同意簽入
3. 若使用者同意，**用 Bash 工具**執行 `svn commit -m "message"` 簽入所有已變更的檔案（不含 `?` 未版控檔案）
4. 若使用者提供修改意見，調整 message 後再次確認
5. 簽入完成後回報 revision 編號
