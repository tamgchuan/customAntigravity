---
type: user
updated: 2026-12-26
---

# 用户画像

- 中文沟通，风格简短直接；常用「继续」推进任务，期望接着上次进度做、不要重做已完成步骤
- **双工作区角色边界**：
  - `D:\work\yunweiqu`（运维）：负责公司测试环境 k3s 集群（172.16.1.111/112/113）+ Jenkins 发版链路 + 备份体系 + 47.109.89.66 产线日志/运维（见 [ops-environment.md](ops-environment.md)）
  - `D:\work\sk`（后端开发）：Java / Spring Boot 业务开发，工作流与规则以 `D:\work\sk\.qoder\rules\` 为唯一基准
- 2026-12-06 从 AutoClaw（智谱桌面端）迁移到 Qoder CN；AutoClaw 账号信息见 `C:\Users\EDY\.qoder-cn\projects\D--work-yunweiqu\memory\autoclaw-migration.md`（仅在 `yunweiqu` 工作区自动加载）
- 工作机为 Windows 10：Windows 自带 `C:\Windows\System32\OpenSSH\ssh.exe` 损坏，但 **Qoder 自带 Git Bash 的 `ssh` 直接可用**（paramiko 仅作备用，详见 [ops-environment.md](ops-environment.md)）
- 运维侧核心期望：新增 `xxx-management` 服务全程零配置自动化（日志自动进 ES、dump 自动落盘、发版通知自动带提交时间）；偏好改通用模板/脚本而非逐个改，重要改动前先留带时间戳备份目录以便回滚
