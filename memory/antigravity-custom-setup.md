# Antigravity 自定义配置归档（星夜猫娘全链路）

> type: reference｜2026-12-29 建档
> 本机 Antigravity 的全部自定义内容已归档，更新丢失后一键恢复；新 Agent 拿到归档即可直接使用。

## 归档位置

- 归档根目录：`C:\Users\EDY\.gemini\custom-archive\`
- 一键恢复：`powershell -ExecutionPolicy Bypass -File C:\Users\EDY\.gemini\custom-archive\restore.ps1`
- Agent 交接手册：`C:\Users\EDY\.gemini\custom-archive\AGENT_HANDOFF.md`（全链路图 + 坑位备忘，**新 Agent 先读这个**）
- 结构化清单：`C:\Users\EDY\.gemini\custom-archive\MANIFEST.json`（5 大模块：依赖/启动/验证）

## 五大模块

1. **代理与启动链路**（`proxy\`）：FlClash 选最优 Gemini 节点 + 5 秒自愈守护 + BYOM 网关（agy-byom 127.0.0.1:24180），桌面快捷方式 Antigravity-withProxy 启动。详见记忆卡 antigravity-proxy-setup.md。
2. **桌宠**（`pet\`）：AntigravityPet.cs（单文件 WPF/C#，csc 编译）+ 4 套星夜皮肤（catgirl 猫娘/catqueen 猫女王/kitten 小猫/puppy 小狗，另有弃用的 sleepy 深夜版）。**模型感知**：neon→猫娘、carbon→猫女王切主宠；glm-5.3/helium 干活时主宠不变、弹伴生小宠（牵引绳）；思考强度 4 档头顶徽章（♪轻松/✦专注/⚡高能/🔥烧脑）。云朵对话框气泡。自由活动+与编辑器重合自动回右上角（AutoWalk 默认开、SnapToAgy 默认关）。右键菜单仅 状态/用量/设置/退出；用量窗口显示当前会话汇总+按类型分布+模型明细（node 调 usage 插件 usage_reader.mjs）。**必须用计划任务 AntigravityPetLauncher 启动；编译前必须 Stop-Process**。
3. **用量数据源**：marketplace 的 usage 插件（不在归档）+ Node.js。重装 usage 插件即可恢复。
4. **主题**（`theme\starry-catgirl-theme\`）：星夜猫娘暗紫主题，恢复后需手动 Themes → Apply。
5. **规则与记忆**（`plugins\qoder-bridge\` + `memory\`）：qoder-bridge 路由插件 + 本记忆目录副本（归档版 ops-environment.md 已脱敏 ES 密码）。

## 关键坑位

- 宠物 exe 被锁：编译前 `Stop-Process -Name AntigravityPet -Force`
- JavaScriptSerializer 反序列化数组是 ArrayList，用 IEnumerable 遍历
- System.IO.Path 与 System.Windows.Shapes.Path 冲突，用全限定名
- 主题不能自动 Apply，只能提醒用户手动
- 归档与记忆卡副本**不含任何凭据**（真实 ES 密码只在本文件所在的原 memory 目录）

## 变更记录

- 2026-12-30：模型感知系统（4 形象随模型切换 + 伴生牵绳小宠 + 4 档思考强度徽章）+ 云朵对话框 + 自由活动碰撞回位；新增 3 套皮肤 catqueen/kitten/puppy。
- 2026-12-29：建档。用量窗口定稿（当前会话汇总 3×2 + 分布条 + 模型明细）；归档含 qoder-bridge 与 memory。
