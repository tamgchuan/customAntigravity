---
trigger: model_decision
description: 运维环境档案与限域约束（适用 D:\work\yunweiqu、172.16.1.111/112/113 k3s、47.109.89.66 产线、Jenkins、ES、备份体系）
---

# 运维环境记忆路由（`D:\work\yunweiqu`）

在执行任何服务器运维、k3s/Docker、Jenkins job 配置、ES/日志链路、备份或 47 产线相关任务前，**必须先读取以下单一真相源文件**：

1. `C:\Users\EDY\.qoder-cn\memory\ops-environment.md`（服务器/SSH/47 产线栈/ES/日志/备份/排查速查）
2. `C:\Users\EDY\.qoder-cn\memory\user-preferences.md`（重点遵守「运维专用」一节：改通用模板不改个体、47 限域、禁删数据、备份 10% 阈值、`TZ=Asia/Shanghai`、停 Jenkins 再改配置并备份、运维脚本只改不执行）
3. `C:\Users\EDY\.qoder-cn\memory\改动后自动更新记忆卡.md`（改动并验证通过后同步更新对应记忆卡）

> **作用域提醒**：上述「只改不执行 / 改前确认」仅限运维脚本与服务器配置；`D:\work\sk` 业务代码发版一律以 `D:\work\sk\.qoder\rules\workflow-release.md` 为准。
