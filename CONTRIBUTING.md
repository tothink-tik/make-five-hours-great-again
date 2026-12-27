# Contributing to Make Five Hours Great Again

[Project overview](README.md) · [Simplified Chinese](CONTRIBUTING.zh-CN.md)

Contribute code, tests and documentation that you have the right to share under [GPL-3.0-only](LICENSE).

## Report a problem

Open an [issue](https://github.com/tothink-tik/make-five-hours-great-again/issues) with the app version, Windows version, `codex --version`, the selected language, steps to reproduce, the expected result and what actually happened. Use `.\MakeFiveHoursGreatAgain.exe --demo` when you can reproduce the issue offline.

Keep account details, email addresses, tokens, chat IDs, project paths, unredacted screenshots, logs, conversation history, `auth.json` and `state.json` private. Report credential exposure, unexpected sends or permission issues through [private security reporting](https://github.com/tothink-tik/make-five-hours-great-again/security/advisories/new).

## Build on Windows

Use Windows 10 or 11, .NET Framework 4.8 and PowerShell. From a fresh checkout, run the following command.

~~~powershell
.\build.ps1 -Test -Package
~~~

The build compiles the desktop app and MCP bridge, runs synthetic tests and creates the Windows ZIP, source ZIP and MCPB. The source archive should contain all tracked source, tests, documentation and translation files. Update the allowlist in `pack.ps1` when adding a new file outside the existing groups.

- Close other offline demos before running `.\build.ps1 -Smoke`. It briefly opens the demo, switches languages, checks the tray and closes the window.
- After packaging, use `python tests/marketplace.py` with Python 3.10 or newer and the official Codex CLI on PATH. This uses a temporary Codex profile and checks the portable filenames, plugin installation, tool discovery and removal.
- Keep `build` out of PATH. It contains a test double named `codex.exe`. Never share this directory. Use isolated sample data and leave real accounts, projects and Telegram credentials out of the test suite.

## Translate the interface

1. Copy [locales/en.json](locales/en.json) to a new locale file. Add its language code and native name to [locales/index.json](locales/index.json). Keep English first.
2. Translate the user-facing text. Keep every key, placeholder, CLI command, product identifier, model ID, protocol field and filename intact. The Windows executable is always `MakeFiveHoursGreatAgain.exe`.
3. Add the localized launch command to [Languages.txt](docs/Languages.txt) and add the menu labels to [Languages.md](docs/Languages.md). Check the language mapping and Windows font selection.
4. Run the tests and inspect `build/ui-<code>-*.png` for clipping, missing glyphs and legibility. Review confirmation dialogs and notification text too. A language change must preserve saved prompts, settings, task selection, permissions and history.

## Submit a change

Keep pull requests focused. Explain the user-visible effect and which tests you ran. Write the primary documentation in English and keep localized guides in sync where applicable.

- Recovery logic lives in `src/Engine.cs`, `src/Recovery.cs` and `src/Original.cs`. Recheck the account, latest failed turn, selected conversation, original folder and permissions. Skip ambiguous cases.
- Speed tests use `src/SpeedModels.cs` and `src/Performance.cs`. Test unsupported model and effort combinations, including the case where a request must be cancelled before submission.
- Do not commit generated binaries, subscriptions, local history, personal data, machine-specific build reports or credentials.
