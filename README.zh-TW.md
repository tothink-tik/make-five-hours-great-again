# 讓五小時再次偉大

[简体中文](README.zh-CN.md) · [English](README.md) · [下載 Windows 版](https://github.com/tothink-tik/make-five-hours-great-again/releases/latest) · [GPL-3.0-only](LICENSE)

這個非官方 Windows 系統匣工具會透過本機的 Codex CLI 檢查使用額度。當 Plus 的五小時額度恢復後，可以按優先順序，將自訂的提示詞傳回因額度耗盡而失敗的原對話。無須另外啟動其他 Agent。

| 額度與倒數計時 | 對話與優先順序 | 統計與測速 |
| :---: | :---: | :---: |
| ![主畫面](docs/images/zh-TW-home.png) | ![選取對話](docs/images/zh-TW-queue.png) | ![統計](docs/images/zh-TW-stats.png) |

以上畫面使用模擬資料。**自動續跑會消耗實際額度，也可能在原專案執行指令或修改檔案。** 請只選取你信任的專案，先用離線示範熟悉操作。

## 30 種介面語言

简体中文 · 繁體中文 · English · 日本語 · 한국어 · Bahasa Indonesia · Bahasa Melayu · Deutsch · Español (España) · Español (Latinoamérica) · Filipino · Français · Italiano · Nederlands · O‘zbekcha · Polski · Português (Brasil) · Română · Suomi · Svenska · Tiếng Việt · Türkçe · Čeština · Русский · Українська · Қазақша · हिन्दी · বাংলা · සිංහල · ไทย

## 開始使用

1. 準備 Windows 10 或 11、.NET Framework 4.8 與 [官方 Codex CLI](https://developers.openai.com/codex/cli/)。執行 `codex login`，使用 ChatGPT 登入。
2. 從版本頁下載檔名以 `-Windows.zip` 結尾的壓縮檔，完整解壓縮。按兩下 `MakeFiveHoursGreatAgain.exe` 啟動免安裝版。相容的用戶端也可以匯入 MCPB。發行檔尚未經程式碼簽署。
3. 按標題列的地球圖示，選擇「繁體中文」後按 **Save settings**。可從[語言清單](docs/Languages.md)中選擇。新版首次啟動預設使用英文。可選擇「跟隨系統」，未支援的語系會使用英文。升級會保留現有的語言偏好。切換語言不會改寫已儲存的提示詞、對話或既有記錄。
4. 在「額度續跑」選取對話，設定優先順序及共用的續跑提示詞，儲存後再開啟自動續跑。請保持電腦連線且不要進入睡眠。系統匣圖示的右鍵選單可停止自動操作與手機通知。

## 執行條件

程式必須先觀察到 Plus 的五小時額度耗盡且本週額度仍有剩餘。預計重設時間過後，會向伺服器重新確認帳號、五小時額度、每週額度和使用許可。倒數結束本身不會觸發傳送。

僅處理已勾選、未封存、最後一輪因 `usageLimitExceeded` 失敗的本機主要對話。傳送前會再次確認最新一輪、目錄及權限。手動停止、已重新執行或無法確認的對話會跳過。需要人工核准時不會代為核准。

自動續跑、重設後打卡與每小時提醒三者只能啟用其一。打卡會使用一次實際請求。每小時提醒只查詢和通知。統計僅涵蓋本機觀察到的額度週期。測速顯示整輪輸出均速，包含推理、等待與工具耗時，確認後才會傳送一次實際請求。測速模型與推理強度可自行調整。

## 選用的 Codex 外掛程式

免安裝版可以獨立使用。如要從 Codex 呼叫工具，請完整解壓縮到固定資料夾並檢查 market 下的清單。參閱[官方本機外掛程式說明](https://developers.openai.com/plugins/build/plugins)，在解壓縮目錄依序執行以下指令。若第一步失敗，請先排除問題。重新啟動 Codex 並開啟新對話。若舊版市集指向其他位置，請先依照下方指令移除舊外掛程式及市集，保留本機設定。

~~~powershell
codex plugin marketplace add ./market
codex plugin add codex-autopilot@autopilot-local
~~~

> 卡巴斯基曾在本機測試版攔截舊式自解壓縮安裝程式，原因尚未確認。本版已移除該安裝程式。請勿還原隔離檔案、設定排除項目或執行舊安裝程式。

## 隱私、驗證與移除

- Telegram 通知預設關閉。Bot Token 與私人對話 ID 會使用 Windows DPAPI 加密，以目前使用者身分儲存。測試通知會傳送實際訊息。通知僅代表一輪已結束，請自行確認工作成果。
- 本機狀態檔位於 `%LOCALAPPDATA%\CodexAutoPilot\state.json`，包含提示詞原文及防止重複送出的記錄。請勿公開狀態檔或登入資料。刪除狀態檔會清除去重記錄。
- 在 Windows 的 PowerShell 中執行 `.\build.ps1 -Test -Package`，可從原始碼建置並使用模擬資料測試。測試不會耗盡真實 Plus 帳號的額度，也不會向手機傳送訊息。
- 更新或移除前先停止並結束程式。若已安裝 Codex 外掛程式，依序執行以下指令。

```powershell
codex plugin remove codex-autopilot@autopilot-local
codex plugin marketplace remove autopilot-local
```

本專案由社群獨立開發，與 OpenAI 沒有隸屬關係。依 [GNU GPL 第 3 版](LICENSE)（`GPL-3.0-only`）發行，不提供擔保。
