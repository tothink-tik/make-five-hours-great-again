# Make Five Hours Great Again

[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [Download for Windows](https://github.com/tothink-tik/make-five-hours-great-again/releases/latest) · [GPL-3.0-only](LICENSE)

A Windows tray app and local Codex plugin for monitoring usage and resuming selected conversations after a five-hour quota reset. It runs locally using the official Codex CLI. No additional agent is required. This independent project is unaffiliated with OpenAI.

| Quota and timer | Selected chats | Speed tests |
| :---: | :---: | :---: |
| ![Dashboard](docs/images/en-home.png) | ![Priority queue](docs/images/en-queue.png) | ![Speed test](docs/images/en-stats.png) |

The screenshots use synthetic data, including a bilingual user prompt.

## 30 display languages

简体中文 · 繁體中文 · English · 日本語 · 한국어 · Bahasa Indonesia · Bahasa Melayu · Deutsch · Español (España) · Español (Latinoamérica) · Filipino · Français · Italiano · Nederlands · O‘zbekcha · Polski · Português (Brasil) · Română · Suomi · Svenska · Tiếng Việt · Türkçe · Čeština · Русский · Українська · Қазақша · हिन्दी · বাংলা · සිංහල · ไทย

Select the globe in the title bar or go to **Settings → Display language**. Select a [supported language](docs/Languages.md) and save. The interface updates immediately. The system default follows the Windows display language, falling back to English. Language packs work offline. Changing the display language preserves saved prompts, chat content and past activity entries. MCP tool descriptions use the Windows language.

Run `.\让五小时再次伟大.exe --demo --lang=en` from the extracted folder to try English without signing in. Changes in the demo are temporary.

## Get started

1. On Windows 10 or 11, use .NET Framework 4.8 and the [official Codex CLI](https://developers.openai.com/codex/cli/). Run `codex login` and sign in with ChatGPT.
2. Download the **-Windows.zip** asset from [Releases](https://github.com/tothink-tik/make-five-hours-great-again/releases), extract the entire archive and run `让五小时再次伟大.exe`. Compatible clients can import the MCPB bundle. Binaries are unsigned.
3. Try `.\让五小时再次伟大.exe --demo` for an offline simulation. A fresh installation only checks usage. To enable recovery, choose the conversations you trust, set priorities and a shared prompt, save the queue, then explicitly enable recovery.
4. Keep the tray app running. Sleep, shutdown and quitting pause checks. The tray menu can stop automatic actions and phone notifications.

**Resuming a turn uses real quota and can run commands or modify files in the original project.** Only select trusted projects. A completed turn does not certify that the task is finished. Review results before relying on them.

## Optional Codex plugin

The portable app works on its own. To use tools inside Codex, extract everything to a permanent folder and inspect the manifests in market. Follow the [local marketplace guide](https://developers.openai.com/plugins/build/plugins). In that folder run the commands below in order, stopping on error. Then restart Codex and use a new chat. If the marketplace points to an older path, remove the old plugin and marketplace first as described below. Keep your settings.

~~~powershell
codex plugin marketplace add ./market
codex plugin add codex-autopilot@autopilot-local
~~~

> Kaspersky flagged the former self-extracting installer in a local test build. The cause remains unconfirmed. Current packages omit the installer. Leave quarantined files alone and keep protection enabled. Avoid running the old installer.

## How it works

- The app records an exhausted Plus five-hour window while weekly usage is still available. After the reported reset time it checks the account and both limits again. The server controls eligibility and timing.
- Only selected local main threads whose last turn failed with `usageLimitExceeded` in that window are eligible. The program rechecks the folder, account, permissions and last turn. It skips manual stops and ambiguous failures. It never approves commands on your behalf. Conversations run in priority order, one at a time.
- The other modes are hourly reminders and a single read-only check-in after an eligible reset. These modes are mutually exclusive. Check-ins consume quota.
- Local statistics cover observed windows only. A speed test uses one confirmed request and reports output tokens divided by total turn time, including reasoning and waiting. The model and effort apply only to the test. Model availability depends on the CLI and account.
- Telegram is optional and off by default. A bot token and a private chat ID are protected for the current Windows user using DPAPI. Test notifications send a real message. The local MCP tools report quota and interrupted tasks. Plugin mode also provides a control-panel shortcut.

## Privacy and removal

Settings, prompts, deduplication data and recent statistics live in `%LOCALAPPDATA%\CodexAutoPilot\state.json`. Prompts are stored in plain text. Never share this file or your Codex authentication data. Stop the app before upgrading or removing it. Deleting the state file discards duplicate-submission protection.

To unregister the optional local plugin, run both commands in PowerShell.

```powershell
codex plugin remove codex-autopilot@autopilot-local
codex plugin marketplace remove autopilot-local
```

## Build and test

Run `.\build.ps1 -Test -Package` in PowerShell on Windows from a fresh checkout. The build uses the .NET Framework compiler. The standard tests run against local fixtures. Use `.\build.ps1 -Smoke` for an interactive desktop smoke test. Never add the generated `build` directory to PATH. It contains a test double named `codex.exe`.

The test suite uses synthetic usage limits and Telegram responses. It does not exhaust a real Plus subscription or verify delivery to a real phone. See the [contribution guide](CONTRIBUTING.md). Report security issues [privately](https://github.com/tothink-tik/make-five-hours-great-again/security/advisories/new).

Copyright © 2026 tothink-tik and contributors. Licensed under [GNU GPL version 3 only](LICENSE), without warranty. Each release includes its corresponding source code.
