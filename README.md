# Antigravity 星夜猫娘自定义配置套件

> 新电脑 / 全新 Antigravity，**克隆本仓库跑一条命令**，即可完整复制整套自定义配置：模型感知桌宠（4 套皮肤）、星夜猫娘 UI 主题、FlClash 自动选节点启动器、GLM-5.3 接入模板。

[![Windows](https://img.shields.io/badge/platform-Windows-blue)]() [![Antigravity](https://img.shields.io/badge/for-Antigravity-8b5cf6)]()

## ✨ 包含内容与依赖插件

| 模块 | 内容 | 依赖插件 / 来源 |
| --- | --- | --- |
| 🐾 模型感知桌宠 | 魔改版 `AntigravityPet`：默认主宠星夜猫娘（含深夜版）；执行模型干活时牵出伴生小宠（GLM-5.3 → 星夜柴犬、Helium → 星夜小猫）+ 贝塞尔牵引绳 + 头顶云朵气泡实时显示任务；自由活动、碰到编辑器自动吸附右上角、编辑器最小化桌宠常驻 | 基于开源 [antigravity-pet](https://github.com/Wlaeg/antigravity-pet) 魔改，源码+皮肤+音效全在本仓库 `pet/` |
| 📊 用量窗口 | 右键桌宠「📊 用量」查看 Token 用量 / 缓存命中 / 花费（星夜紫自绘界面） | 依赖 [agy-usage](https://github.com/ahmetdotsh/agy-usage) 插件（`install.ps1` 自动装，需 Node.js） |
| 🎨 UI 主题 | 星夜猫娘暗紫主题 + Home/Chat 壁纸 | 本仓库自带 `theme/`，独立主题插件 |
| 🌐 VPN 自动选节点 | FlClash 启动器：启动前自动选出验证过 Gemini 的最快节点，运行期断线无感自愈 | 本仓库自带 `proxy/`，需 [FlClash](docs/vpn-setup.md) + 自备订阅 |
| 🤖 GLM-5.3 接入 | 智谱 GLM-5.3 经本地 BYOM 网关接入 Antigravity（含思考档位） | 依赖 [agy-byom](https://github.com/minhdevtry/agy-byom) 插件，配置模板 `byom/` |
| 🖼️ 原始设计图 & 生成脚本 | 4 个角色的原始设计图、皮肤/音效/图标生成脚本 | `assets/characters/`、`scripts/` |

`install.ps1` 会自动克隆缺失的依赖插件（antigravity-pet、agy-usage），agy-byom 需按 [docs/glm-setup.md](docs/glm-setup.md) 安装（涉及你的 API Key）。

## 🚀 快速开始（Windows）

### 1. 前置准备

- **VPN（走启动器才需要）**：安装 [FlClash](https://github.com/chen08209/FlClash/releases) → 导入含日/新/美/台节点的订阅 → 确认混合端口 `7890`、外部控制 `9090`。详细图文：[docs/vpn-setup.md](docs/vpn-setup.md)
- **Node.js**（桌宠用量窗口需要）：https://nodejs.org

### 2. 一键同步配置

```powershell
git clone https://github.com/tamgchuan/customAntigravity.git
cd customAntigravity
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

脚本会自动完成：克隆缺失插件 → 部署魔改桌宠与 4 套皮肤 → 安装主题 → 部署代理启动器并创建桌面快捷方式「Antigravity (星夜猫娘)」→ 编译启动桌宠并应用默认设置。

可选开关：

| 开关 | 作用 |
| --- | --- |
| `-NoProxy` | 跳过启动器/快捷方式（自己开 Antigravity，不走代理链路） |
| `-SkipCompile` | 跳过重编译，直接用仓库预编译 `AntigravityPet.exe` |
| `-SkipPluginInstall` | 跳过依赖插件自动克隆（本机已装好） |

### 3. 启用主题

Antigravity 设置 → Themes → **星夜猫娘** → Apply（只需一次）。

之后日常使用：双击桌面快捷方式「**Antigravity (星夜猫娘)**」启动（自动选节点 + 唤醒桌宠）。

### 4. 接入 GLM-5.3 模型（可选）

配置好后模型选择器会出现 `glm-5.3 (Low/High/Max)`，切换干活时桌宠会牵出星夜柴犬 🐶。
完整流程：[docs/glm-setup.md](docs/glm-setup.md)

## 📁 目录结构

```
customAntigravity/
├── install.ps1                  # 一键同步脚本（新电脑跑这个）
├── restore.ps1                  # 旧入口，转发到 install.ps1
├── pet/
│   ├── app/                     # 魔改桌宠源码 + 预编译 exe + build.ps1
│   └── pets/                    # 4 套皮肤（猫娘/猫娘·深夜/小猫/柴犬，均含多动作雪碧图）
├── theme/starry-catgirl-theme/  # 星夜猫娘 UI 主题插件（含壁纸）
├── proxy/                       # FlClash 自动选节点启动器（vbs + ps1 + 图标）
├── byom/glm-5.3-config.template.json  # GLM-5.3 网关配置模板（脱敏，无 Key）
├── assets/characters/           # 3 个角色的原始设计图（含多套动作原图）
├── scripts/                     # 皮肤/音效/图标生成脚本（重新生成用）
└── docs/
    ├── vpn-setup.md             # VPN 安装、端口设置、节点选择与自愈机制详解
    └── glm-setup.md             # GLM-5.3 接入流程（agy-byom 网关）
```

## ⚠️ 注意事项

- Windows 10/11 + .NET Framework 4.x（系统自带）；无 csc 编译环境时自动改用仓库预编译 exe；
- 本仓库**不含任何账号凭据 / API Key / 订阅链接**（配置模板已脱敏），每人需自备 FlClash 订阅与智谱 API Key；
- 更新本仓库定制后，重跑 `install.ps1` 即可覆盖同步；
- 桌宠控制接口 `http://127.0.0.1:47821`，右键桌宠可见「状态 / 📊 用量 / ⚙ 设置 / 🚪 退出」。
