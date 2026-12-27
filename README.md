# Make Five Hours Great Again

A portable Windows app for Codex. Watch your five-hour and weekly quotas, then resume selected conversations when your Plus quota returns. The tray app works on its own with the official Codex CLI. No extra agent is required.

**[Download for Windows](https://github.com/tothink-tik/make-five-hours-great-again/releases/download/v1.6.0/Make-Five-Hours-Great-Again-1.6.0-Windows.zip)** · [All releases](https://github.com/tothink-tik/make-five-hours-great-again/releases/latest) · [Plugin guide](docs/Plugin%20Guide.txt) · [30 languages](docs/Languages.md) · [Simplified Chinese](README.zh-CN.md) · [Traditional Chinese](README.zh-TW.md)

| Quota and countdown | Chat priorities | Usage and speed |
| :---: | :---: | :---: |
| [![Five-hour and weekly balances](docs/images/en-home.png)](docs/images/en-home.png) | [![Choose which chats can resume](docs/images/en-queue.png)](docs/images/en-queue.png) | [![Daily usage and speed settings](docs/images/en-stats.png)](docs/images/en-stats.png) |

The screenshots show sample data. This independent community project is unaffiliated with OpenAI.

## Quick start

1. On Windows 10 or 11 with .NET Framework 4.8, download the **-Windows.zip** release asset. Quit any previous version from the system tray and extract the entire ZIP into a new folder.
2. Double-click **`MakeFiveHoursGreatAgain.exe`**. For live usage, install the [official Codex CLI](https://developers.openai.com/codex/cli/) and run `codex login` with your ChatGPT account.
3. A fresh profile starts in English and only reads usage. Upgrades preserve existing settings, including any active modes. To change languages, select the globe in the title bar, choose a language and click **Save settings**.

### Try it offline

Open PowerShell in the extracted folder and run the following command. You can preview a simulated reset, a resumed task and the statistics page without signing in, using quota or sending phone alerts.

~~~powershell
.\MakeFiveHoursGreatAgain.exe --demo
~~~

Use `--demo --lang=fr` or another [language code](docs/Languages.md) to preview a different language. **Save language** in the demo only affects that session. All 30 language packs work offline. **System default** follows the Windows display language, with English as the fallback.

### Choose a mode

| Mode | What it does | Sends a Codex message? |
| --- | --- | --- |
| **Resume** | Continues selected conversations that stopped because of a confirmed quota failure. | Yes, in eligible original conversations. |
| **Hourly** | Checks remaining quota and optionally looks for interrupted or failed tasks in the 20 most recent local chats. | No. |
| **Check-in** | Sends a short message to a temporary read-only chat at most once after an eligible reset. Skips active windows. | Yes, once per eligible window. |

Only one of these modes can run at a time. Keep the app open and the computer awake. Right-click the tray icon to stop automatic actions and phone alerts, or to quit. A request that has already been submitted may continue.

## Resume selected conversations

1. In **Resume**, open **Prioritize**. Select up to 20 trusted conversations and set each priority to High, Medium or Low.
2. Edit the shared resume prompt. For example, *Finish the remaining work, then run all tests.* Save your selection and prompt.
3. Select **Enable auto-resume**. Disable this mode before changing your queue.

**Resuming uses real quota and can execute commands or edit files in the original project.** Review the selected conversations before enabling it. Local history may include conversations from other accounts. Avoid resuming the same task on multiple devices at once.

The app must observe an exhausted Plus five-hour window while weekly quota is available. After the reported reset time, it checks the account, both balances and server permission again. The server decides when usage is available.

Only the latest failed turn of an eligible local conversation can resume. It must have the error code `usageLimitExceeded` and a completion time within the recorded window. The app checks the original project folder, permissions and latest turn before submitting anything. It skips manual stops, archived chats, changed conversations and ambiguous failures. Higher priorities run first. Ties go to the most recent failure.

The app never grants approval on your behalf. It records an attempt before submitting the prompt and avoids repeating uncertain submissions. Check the original chat for the result. A completed turn does not guarantee that every task is finished.

## Stats, speed and alerts

- **Stats & speed** shows observed five-hour windows and activity for the last 31 local days. A window counts on the first day the app sees usage. Time spent offline can leave gaps.
- **Test speed** uses one confirmed request. The default model is `gpt-6.2-sol`. Choose a model and reasoning effort, or follow your Codex setting. This choice applies only to manual tests. Reported speed is output tokens divided by total turn time, including reasoning, waiting and tool calls.
- **Alerts** can notify you on Telegram when selected turns finish. Create a dedicated bot, start a private chat, enter the bot token in the local app and verify the chat ID. A test notification sends a real message. Alerts are off by default. Resumed turns trigger an immediate check. Other selected conversations are checked every two minutes.

## Optional Codex plugin

The portable app includes an inspectable local marketplace under `market`. Use the [plugin guide](docs/Plugin%20Guide.txt) for upgrades, MCPB bundles and other hosts. If an older marketplace points to a different folder, unregister it first using the commands below.

To add the plugin, open PowerShell in the extracted folder. Run each command in order and stop if a command fails.

~~~powershell
codex plugin marketplace add ./market
codex plugin add codex-autopilot@autopilot-local
~~~

Restart Codex and start a new chat. Try asking *How much of my five-hour quota is left?* The plugin provides `codex_quota`, `codex_interrupted_tasks` and `codex_open_autopilot`. The tools cannot submit resume prompts or grant permissions. Opening the panel restores already enabled modes.

To remove the plugin and local marketplace, run these commands in order.

~~~powershell
codex plugin remove codex-autopilot@autopilot-local
codex plugin marketplace remove autopilot-local
~~~

## Privacy and verification

Settings, prompts, recent statistics and duplicate protection are stored in `%LOCALAPPDATA%\CodexAutoPilot\state.json`. Prompts are stored in plain text. Telegram credentials are encrypted for the current Windows user. Keep your state file and Codex login data private. Removing the state file discards duplicate protection.

The Windows binaries are unsigned. Download the matching `SHA256SUMS.txt` from [Releases](https://github.com/tothink-tik/make-five-hours-great-again/releases/tag/v1.6.0) and compare the Windows archive's digest with the output of this command.

~~~powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Make-Five-Hours-Great-Again-1.6.0-Windows.zip
~~~

A matching digest verifies file consistency. A previous local build of the retired self-extracting installer triggered an antivirus warning. The cause remains unconfirmed. Current packages omit that installer. Leave quarantined files isolated, keep protection enabled and avoid earlier installers.

## Build and test

From a fresh checkout on Windows, run the following command in PowerShell.

~~~powershell
.\build.ps1 -Test -Package
~~~

The build uses the .NET Framework compiler. Run `.\build.ps1 -Smoke` to test the packaged offline window, or `python tests/marketplace.py` after packaging to test the plugin in a temporary Codex profile. Keep the generated `build` folder out of PATH. It contains a test double named `codex.exe`.

See [Contributing](CONTRIBUTING.md) for test coverage and translation instructions. Report sensitive issues [privately](https://github.com/tothink-tik/make-five-hours-great-again/security/advisories/new).

Copyright © 2026 tothink-tik and contributors. Released under [GPL-3.0-only](LICENSE), without warranty. Each release includes the corresponding source code.
