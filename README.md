# 星夜猫娘自定义配置归档

> 目的：Antigravity 或 antigravity-pet 插件更新后，自定义内容不丢失，一键恢复。
> 归档时间：2026-12-29

## 内容清单

| 目录 | 内容 | 恢复到哪里 |
| --- | --- | --- |
| `pet/app/` | `AntigravityPet.cs`（定制源码）、`AntigravityPet.exe`、`build.ps1` | `~\.gemini\config\plugins\antigravity-pet\app\` |
| `pet/pets/starry-catgirl/` | 主皮肤：`pet.json`、`idle.png`、`spritesheet.png`（8×11 动画：呼吸/眨眼/走路/挥手/跳跃/敲全息键盘/庆祝金星等）、`sounds/*.wav`（星光八音盒提示音×3） | `~\.gemini\config\plugins\antigravity-pet\pets\` |
| `pet/pets/starry-catgirl-sleepy/` | 深夜版皮肤（夜色滤镜配色） | 同上 |
| `plugins/qoder-bridge/` | 规则桥接插件（把全局记忆与 SK 规则路由进 Antigravity） | `~\.gemini\config\plugins\qoder-bridge\` |
| `memory/` | 全局记忆卡副本（ops-environment.md 已脱敏，不含凭据） | `C:\Users\EDY\.qoder-cn\memory\`（仅目标不存在时恢复） |
| `proxy/` | `ensure-flclash-gemini.ps1`（含猫娘启动弹窗）、`launch-antigravity-proxy.vbs`、`starry-catgirl.ico` | `~\.gemini\antigravity\` |
| `theme/starry-catgirl-theme/` | 星夜猫娘 UI 主题插件（暗色星夜紫，含 Home/Chat 壁纸） | `~\.gemini\config\plugins\starry-catgirl-theme\` |
| `scripts/` | 各资源生成脚本（可重新生成皮肤/音效/图标） | 仅供参考，不需复制 |
| `MANIFEST.json` | 5 大模块结构化清单（依赖/启动/验证方式） | — |
| `AGENT_HANDOFF.md` | 下一个 Agent 交接手册（全链路+坑位备忘） | — |
| `restore.ps1` | 一键恢复脚本 | — |

## 定制功能清单（都写死在 `AntigravityPet.cs` 里）

1. **双击宠物** = 唤起 Antigravity 主窗口（不再是快捷输入框；快捷派活仍可从右键菜单外用 Win+Alt+P 快捷键打开）。
2. **窗口跟随**（默认开启）：宠物贴着 Antigravity 窗口右上角 —— 普通窗口时贴右上外侧；最大化时贴右上内侧（标题栏按钮下方）；窗口最小化/关闭时宠物原地独立展示；已关闭乱跑。
3. **右键菜单精简**：仅保留 状态、📊 用量、⚙ 设置、🚪 退出桌宠。
4. **📊 用量窗口**：星夜紫自绘窗口（460×500，数据来自 Usage 插件的 usage_reader.mjs，需 Node.js）。展示当前会话：汇总 5 项（已处理 Token / 缓存输入+命中率徽章 / 未缓存输入 / 输出 / 缓存节省）+ 按类型分布分段条 + 模型明细列表。
5. **开机自启**（`AutoStartOnBoot`）、**星光提示音**（`SoundAlert`）默认开启。

## 更新后如何恢复

```powershell
powershell -ExecutionPolicy Bypass -File C:\Users\EDY\.gemini\custom-archive\restore.ps1
```

恢复后：
- 主题需手动应用一次：Antigravity 设置 → Themes → 星夜猫娘 → Apply
- 桌面快捷方式图标若被重置：右键 `Antigravity-withProxy` → 属性 → 更改图标 → `C:\Users\EDY\.gemini\antigravity\starry-catgirl.ico`

## 注意

- 恢复脚本会停止并重新编译、重启桌宠，运行前请保存手头工作。
- `restore.ps1` 里写死了用户目录 `C:\Users\EDY\`，换机器需自行调整路径。
- 归档的 `AntigravityPet.cs` 与 `AntigravityPet.exe` 是同一版本，理论上直接复制 exe 也能用；但插件更新可能带新配置字段，建议总是走"复制源码 → csc 重编译"路径（restore.ps1 已如此处理）。
