# 参与「让五小时再次伟大」

本项目使用 [GPL-3.0-only](LICENSE)。请用这一许可提交你有权贡献的代码、文档和测试。

## 报告问题

在 [Issues](https://github.com/tothink-tik/make-five-hours-great-again/issues) 里写明 Windows 版本、工具版本、`codex --version`、使用方式、最短复现步骤、期望和实际结果。能用「离线演示」复现时，请优先使用模拟数据。

**请勿公开** `state.json`、`auth.json`、原始会话、完整日志、令牌、个人邮箱、聊天 ID 或项目路径。截图前请遮盖私人内容。发现可能泄露凭据、绕过审批或误发请求的缺陷时，请使用 [GitHub 私下报告漏洞](https://github.com/tothink-tik/make-five-hours-great-again/security/advisories/new) 功能，不要在公开讨论中粘贴敏感数据。

## 在 Windows 上验证修改

在 Windows 10 或 11、.NET Framework 4.8 和 PowerShell 环境，从源码根目录执行以下命令。

```powershell
.\build.ps1 -Test -Package
```

测试使用模拟 CLI 和临时数据。不要把 `build` 加入 PATH。若改到窗口或托盘，可以关闭其他离线演示后再运行 `.\build.ps1 -Smoke`。测试和构建产物都留在本机。请勿在公开的复现步骤里要求提交者提供有效令牌、清空额度或开放真实项目权限。

## 添加界面语言

1. 复制 [英文资源](locales/en.json) 为新的语言文件，并把语言代码和当地名称追加到 [语言清单](locales/index.json)。每个文件都要和英文资源使用相同的键。不要翻译模型 ID、命令、CLI 字段、占位符或文件名。
2. 对照 [语言预览说明](docs/Languages.md) 更新文档。在 Windows 下运行构建和测试。构建会检查重复代码、空文案和格式占位符，应用测试还会逐项切换菜单、保存和重载配置、验证异常处理并输出合成截图。
3. 使用离线演示核对显示效果，尤其留意按钮宽度、数字单位、确认对话框和只读状态。界面语言不能改变已有提示词、协议参数或续跑资格。请勿把未经检查的截图加入仓库。

## 提交修改

- 一个 PR 解决一个问题，说明影响范围和已运行的测试。行为变更请先更新英文主说明，再同步中文说明。
- 额度恢复和续跑逻辑见 `src/Engine.cs`、`src/Recovery.cs` 和 `src/Original.cs`。检查账号、用户选择、失败轮次、原工作目录和审批边界。缺少证据时应跳过。
- 测速逻辑见 `src/SpeedModels.cs` 和 `src/Performance.cs`。请为模型或强度不匹配的情况保留不提交请求的测试。
- 请只提交源码、文档和必要的合成测试数据。不要将本机运行记录、构建目录或发行二进制文件放进 Git。
