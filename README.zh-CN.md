# 让五小时再次伟大

**Make Five Hours Great Again** · Windows 10 / 11 · Codex CLI · [GPL-3.0-only](LICENSE)

[下载 Windows 版](https://github.com/tothink-tik/make-five-hours-great-again/releases/latest)　[使用指南](docs/User%20Guide.zh-CN.txt)　[插件接入](docs/Plugin%20Guide.zh-CN.txt)　[繁體中文](README.zh-TW.md)　[English](README.md)　[参与贡献](CONTRIBUTING.zh-CN.md)

Windows 非官方 Codex 本地插件与免安装托盘程序。可在 Plus 五小时额度恢复后，向你勾选且明确因额度耗尽失败的原对话自动发送自定义提示词。不需要额外的 Agent。托盘程序负责轮询，Codex CLI 负责执行。

| 额度与倒计时 | 指定对话与优先级 | 统计与测速 |
| :---: | :---: | :---: |
| [![主面板](docs/images/dashboard.png)](docs/images/dashboard.png) | [![选择要继续的对话](docs/images/queue.png)](docs/images/queue.png) | [![统计和测速设置](docs/images/speed.png)](docs/images/speed.png) |

以上界面使用模拟数据。**自动续跑会消耗真实额度，可能修改原项目中的文件。** 默认只查询，建议先使用离线演示，只勾选你信任的对话。

## 30 种界面语言

首次运行时点击地球图标，选择「简体中文」，再点 **Save settings**。离线演示中请点 **Save language**。

简体中文 · 繁體中文 · English · 日本語 · 한국어 · Bahasa Indonesia · Bahasa Melayu · Deutsch · Español (España) · Español (Latinoamérica) · Filipino · Français · Italiano · Nederlands · O‘zbekcha · Polski · Português (Brasil) · Română · Suomi · Svenska · Tiếng Việt · Türkçe · Čeština · Русский · Українська · Қазақша · हिन्दी · বাংলা · සිංහල · ไทย

点击标题栏的地球图标，或打开「设置 → 界面语言」，选择[支持的显示语言](docs/Languages.md)，保存后立即生效。新用户默认使用英文。需要时可选择「跟随系统」，未匹配时显示英文。升级会保留已保存的语言偏好。语言包都内置在程序中，离线可用。旧的活动记录、已保存的提示词和对话原文保持不变。MCP 工具说明使用英文。

无需登录即可预览。请先关闭其他离线演示，再从解压目录运行以下任一命令。演示中的语言变动不会写入日常配置。

~~~powershell
.\MakeFiveHoursGreatAgain.exe --demo --lang=zh-CN
.\MakeFiveHoursGreatAgain.exe --demo --lang=zh-TW
.\MakeFiveHoursGreatAgain.exe --demo --lang=en
~~~

## 快速上手

从 [Releases](https://github.com/tothink-tik/make-five-hours-great-again/releases) 下载文件名以 `-Windows.zip` 结尾的包。请完整解压到新文件夹，避免与旧版文件混用。GitHub 的「Source code」压缩包仅用于自行编译。

如需核对下载文件，可在下载目录的 PowerShell 中运行以下命令，对照同一版本发布页的 `SHA256SUMS.txt`。校验值相同只说明文件内容一致。遇到安全软件拦截时，请保留告警，不要恢复被隔离的文件或设置排除项。

~~~powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Make-Five-Hours-Great-Again-1.6.0-Windows.zip
~~~

1. 使用 Windows 10 / 11、.NET Framework 4.8 和官方 Codex CLI。尚未登录时先执行 codex login，选择 ChatGPT 账号。升级前请先退出旧版。
2. 直接运行「MakeFiveHoursGreatAgain.exe」。首次运行只查询额度。
3. 在「额度续跑 → 选择与排序」勾选对话、选择优先级和续跑提示词，保存后再点击「开启自动续跑」。修改队列前请先关闭续跑。升级会保留旧版设置与去重记录，并停用过去没有限定对话范围的续跑。其他已开启模式保留。
4. 只想试用时，点「离线演示」或运行 MakeFiveHoursGreatAgain.exe --demo。演示不发送网络请求。无五小时窗口的 Pro 用户可以体验演示、设置任务通知，也可以在普通用量可用时手动测速。

更多用法见 [中文使用指南](docs/User%20Guide.zh-CN.txt) 和 [Agent 接入](docs/Plugin%20Guide.zh-CN.txt)。MCPB 适用于支持 Windows 本地二进制扩展的客户端。版本包未做代码签名，不附带 Codex、证书或登录数据。

## 可选的 Codex 插件

日常使用只需打开免安装版。需要在 Codex 中调用工具时，可按[官方本地插件说明](https://developers.openai.com/plugins/build/plugins)安装。请完整解压到固定目录，检查 market 下的清单，在解压目录依次运行以下命令。第一条成功后再执行第二条。重新打开 Codex，在新对话里试「查看五小时额度」。如果同名市场指向旧路径，先按照下文的卸载步骤移除旧插件和旧市场，保留本机设置。

~~~powershell
codex plugin marketplace add ./market
codex plugin add codex-autopilot@autopilot-local
~~~

> 安全提示：卡巴斯基曾在本地测试构建中拦截旧式自解压安装器。原因尚未确认。本版不提供该安装器。请勿恢复隔离文件、添加排除项或运行旧安装器。遇到拦截时请停止使用相关文件并保留告警。

## 指定对话与优先级

- 可按名称、目录、会话 ID 或通知中的短编号过滤。本机默认列出最近 20 个对话及已有选择。「更多对话」最多查阅近期 200 条记录，较早的非选中记录只取目录、标题等元数据。最多勾选 20 个，筛选不会取消未显示的选择。选中后才能设置优先级。可提前选择正在执行的对话。
- 所有已选对话共用一条多行续跑提示词，默认「继续」，最多 1500 个字符。内置示例为「继续完成剩余任务，完成后运行全部测试」。它与打卡用的单行短消息分别保存。
- 保持托盘程序运行。通过 Codex app-server 读取账号和额度。观察到 Plus 五小时已用 100% 且周额度仍有剩余后，记录原窗口的结束时间。原窗口结束至少 5 秒后重新读取，必须确认账号相同、五小时及周余额可用且服务端允许普通使用。错过完整的下一轮后放弃旧记录。
- 仅检查已选、未归档、可见的本地 OpenAI 主会话。最后一轮须同时满足 failed、usageLimitExceeded 和完成时间在原窗口内。错误码本身未指明哪个窗口。手动停止、普通限速、网络错误、已有新轮次、缺少确认信息的会话会跳过。网页、云端或其他设备的对话可能不可见。
- 依次处理高、中、低优先级，同级按失败时间从新到旧。对每个会话先用 thread/resume 重开，核对原目录、账号、余额、沙箱、归档及轮次。只接受 readOnly 或 workspaceWrite。按账号、会话与失败轮次做本地去重，登记成功后才用 turn/start 提交提示词。遇到人工审批或结果不明确时不代为授权或重复提交。每项完成后再处理下一项。
- 续跑消耗真实额度，可能在原项目执行命令和修改文件。请只选择自己信任的项目。本机历史可能跨账号共享，当前登录校验不能证明旧对话的初始所有者。请避免在其他客户端同时继续同一对话，或在多台设备启用同一账号的自动操作。
- 「重置后打卡」「每小时提醒」与「额度续跑」互斥。打卡每个合格窗口最多向只读临时对话发送一条短消息，实际计时由服务端决定。每小时提醒只查询和提醒，可以附带中断或失败任务检查。

## 每日统计与 Token 速度

1.6.0 的手动测速默认使用 GPT-6.2 Sol（gpt-6.2-sol）。打开「统计与测速」，可直接编辑「测速模型」，也可点「可用模型」从当前 CLI 读取列表。输入 6.2sol 可识别为默认 ID。gpt-6-sol 会作为独立的型号使用。点「默认」会填回原值，点「保存」记住选择，不发送模型请求。确认测速也会保存当前选择。改变选择会取消此前的待确认请求。

「推理强度」默认为「跟随 Codex」，兼容旧版已有设置。GPT-6.2 Sol 提供 Low、Medium、High、XHigh、Max 和 Ultra。点击「可用模型」可按当前 CLI 的列表更新各模型的档位。若切换模型后不支持原档位，界面会提示并回到「跟随 Codex」。点「保存」同时保存模型与强度。点「默认」填入 GPT-6.2 Sol 和「跟随 Codex」。改变任意一项后都要重新确认测速。

选择独立强度时，程序在临时会话的 config 中设置 model_reasoning_effort，核对 CLI 返回的 reasoningEffort，然后将对应 effort 用于测速轮次。CLI 没有确认指定强度时，不会提交本轮模型请求。选择「跟随 Codex」时省略这两项覆盖，在结果中显示 CLI 实际报告的档位。该选择不修改全局配置。

注意，界面记录的是 CLI 确认的强度。桌面 CLI 0.180.0-alpha.5.1 将 Ultra 描述为带自动分工的模式。在隔离的 GPT-6.2 Sol 单请求测试中，CLI 确认 Ultra，发往本机模拟服务的 reasoning.effort 是 xhigh。其他五档的字段与所选值一致。具体行为可能随 CLI 和模型变化。

仅测速会话将所选 ID 传给 thread/start，原对话、续跑、打卡和全局配置均不变。测速尊重手动指定的 CLI 路径。自动发现时优先使用当前 Windows 用户安装的 Codex 桌面端自带 CLI，如未找到则使用原有查找逻辑。CLI 版本不同，可选模型可能不同。返回的模型 ID 与请求不符或无法确认时，程序会在 turn/start 之前停止。收到切换模型事件时不将该次结果归给原型号。

新测速样本会保留模型 ID 和 CLI 确认的推理强度，新的选择不会更改旧样本。旧记录没有的字段保持空白。每日均速可能包含不同模型、强度和任务类型。

- 按本机自然日和账号保留近 31 天记录。仅在观察到五小时窗口确有使用且重置时间有效时计入轮数，同一窗口跨日记在首次观测当天。显示的统计仅覆盖本机读取到的窗口。离线、读数被取整或服务端未提供重置时间时可能漏记。「—」表示无对应数据。另列成功续跑、打卡、测速次数。
- 从 thread/tokenUsage/updated 匹配 threadId 及 turnId，通过输出 token 增量排除旧轮次及重复通知。使用 turn/completed 的 durationMs，必要时用本机经过时间。整轮输出均速包含推理、等待和工具调用。每日均速按有效样本的输出总数除以总耗时。缺少数据时不按文字长度猜测速度。
- 续跑与打卡自动记录可测的速度。手动测速需先关闭三种模式，点击「统计与测速 → 测一次速度」并二次确认。它会检查两次账号与可用额度，用只读临时对话请求输出 001 至 120，消耗一次真实请求。程序不监控其他应用的逐 token 输出。

## Telegram 完成通知

默认关闭。先选好对话，打开「通知」。用 [BotFather](https://t.me/BotFather) 创建专用机器人，只在本机输入 Token。启动机器人私聊，向它发送窗口上的绑定码，再点「识别私聊 ID」。也可以直接填数字私聊 ID。核对后可先发送测试通知，最后勾选并保存。测试按钮会立刻向 Telegram 发消息。机器人启用了 webhook 或已有其他接收程序时可手填 ID。

- 程序直接调用 Telegram Bot API。只有用户点识别按钮才会用 getUpdates 查找当前绑定码，匹配唯一私聊。sendMessage 仅发送工具名、事件类型、短编号、完成时间与可用的速度数据。清除配置可删除本机保存的凭据。
- 自动续跑收到完成事件后立即尝试通知。手动操作的已选对话约每两分钟核对最新一轮，关闭自动续跑后也可独立运行。仅提醒启用且选中之后的新完成轮次。短时间连续完成多轮、程序未运行或最后状态变化时可能漏报。本轮完成仅代表 Codex 返回该轮结束事件，无法认定项目已验收。
- 按账号、对话与轮次先登记再通知。Telegram 未确认时写入本机记录，不重发任务或该条通知。请先确认本机可以访问 Telegram。参考 [机器人使用教程](https://core.telegram.org/bots/tutorial)、[Telegram Bot API](https://core.telegram.org/bots/api#sendmessage) 和 [Windows 数据保护](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata?view=netframework-4.8.1)。

## 数据、退出与卸载

- 普通 MCP 模式只公开 codex_quota 和 codex_interrupted_tasks。插件模式多一个 codex_open_autopilot，只能打开面板。工具均不接受参数，默认隐藏正文、标题、原始 ID、邮箱和路径。宿主可能将结果传给模型。插件未开放保存设置、选择对话、发信、读取机器人凭据等命令。
- %LOCALAPPDATA%\CodexAutoPilot\state.json 保存设置、两类提示词原文、账号和对话的匹配摘要、优先级、日统计、近期记录和去重信息。Bot Token 及私聊 ID 使用 Windows DPAPI 的 CurrentUser 范围一起加密。请不要分享配置文件或将密钥放在提示词里。删除配置会失去本机去重记录。Codex 仍管理自己的历史和登录。
- 已启用任一模式或手机通知时，关闭窗口会收至托盘。右键托盘可以停止全部自动操作和手机通知。退出、休眠或关机时停止检查。重开会加载保存的模式。程序没有安装服务、计划任务或开机启动项。
- 卸载前先停用并退出。本地市场位于解压目录的 market 文件夹。MCPB 用户从宿主卸载。Codex 本地插件可运行以下命令。

~~~powershell
codex plugin remove codex-autopilot@autopilot-local
codex plugin marketplace remove autopilot-local
~~~

## 构建与测试

在 Windows 10 / 11 的 PowerShell 中从源码根目录运行以下命令。构建使用 .NET Framework 4.8 自带编译器。

~~~powershell
.\build.ps1 -Test -Package
~~~

- release/1.6.0 包含免安装版、插件目录、桥接程序、MCPB、英文快速入门、插件指南、30 种语言的演示命令、GPL 许可和 SHA256SUMS.txt。-Package 会在根目录生成 Windows 包和源码包。编译时间、程序集标识和归档时间可能使重新构建后的哈希不同。
- -Test 使用离线模拟检查账号、额度、队列、轮次、去重、审批、迁移、统计、测速、Telegram、界面和 MCP 协议。不要将 build 目录加入 PATH 或在面板选择其中的模拟 codex.exe。测试截图可能包含本机路径，请勿分发 build 目录。
- 可选的 .\build.ps1 -Smoke 会短暂打开离线演示，验证托盘、唤起、模拟续跑、队列、速度和历史后退出。运行前请关闭其他离线演示。
- 可选的 python tests/marketplace.py 需要 Python 3.10+ 和官方 Codex CLI。它在隔离目录从 Windows 压缩包验证安装、重复安装、三个工具发现和卸载。tests/synthetic_history.py 和 tests/HistoryTest.cs 使用合成历史只核对末轮和恢复条件。tests/CheckCli.cs 需登录，仅供手动核对真实接口，默认测试不会运行。
- 构建测试使用隔离账号数据和本地模拟的限额与模型响应，覆盖新旧设置、模型选择、强度匹配、拒绝、切换与结果标注。未让真实 Plus 账号耗尽五小时额度，未使用真实 Telegram 凭据测试手机送达，也未逐个验证第三方宿主。

相关资料见 [Codex CLI](https://developers.openai.com/codex/cli/)、[Codex 插件](https://developers.openai.com/plugins/build/plugins) 和 [MCP Bundles](https://github.com/modelcontextprotocol/mcpb)。

## 开源许可

Copyright © 2026 tothink-tik and contributors. 本项目按 [GNU GPL 第 3 版](LICENSE)（`GPL-3.0-only`）发布，不提供担保。对应源码可在 [GitHub 版本页](https://github.com/tothink-tik/make-five-hours-great-again/releases) 获取。本项目由社区独立开发，与 OpenAI 没有隶属关系。Codex CLI 由用户另行安装。
