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

## 提交修改

- 一个 PR 解决一个问题，说明影响范围和已运行的测试。行为变更请同时更新中文说明。
- 额度恢复和续跑逻辑见 `src/Engine.cs`、`src/Recovery.cs` 和 `src/Original.cs`。检查账号、用户选择、失败轮次、原工作目录和审批边界。缺少证据时应跳过。
- 测速逻辑见 `src/SpeedModels.cs` 和 `src/Performance.cs`。请为模型或强度不匹配的情况保留不提交请求的测试。
- 请只提交源码、文档和必要的合成测试数据。不要将本机运行记录、构建目录或发行二进制文件放进 Git。
