# VPN / 代理配置指南（FlClash + 自动选节点）

> 启动器 `launch-antigravity-proxy.vbs` + `ensure-flclash-gemini.ps1` 的完整使用说明。
> 别人的电脑拿到本仓库后，按本文档装好 FlClash，双击桌面快捷方式即可享受「自动选最快可用节点 + 断线无感自愈」。

## 0. 为什么需要 VPN

Antigravity 需要访问 Google 服务。本仓库的启动链路**只给 Antigravity 进程挂代理**（注入进程级环境变量 + `--proxy-server` 启动参数），不污染系统全局网络，其他软件不受影响。

## 1. 需要什么 VPN：FlClash

- 开源 Clash/Mihomo GUI 客户端，Windows 版下载：https://github.com/chen08209/FlClash/releases
- 默认安装路径：`C:\Program Files\FlClash\FlClash.exe`（脚本按此路径自动拉起；装在别处见第 5 节）
- **需要自备订阅**，且节点里至少含一个非受限地区（日本/新加坡/美国/台湾等）。香港节点对 Gemini 不友好，会被自动降权。

## 2. FlClash 怎么设置（3 步）

1. **导入订阅**：FlClash →「配置」→ 粘贴你的订阅链接 → 更新，确保手动选个节点能正常上网。
2. **混合代理端口保持 7890**：FlClash →「设置 → 网络」，Mixed Port = `7890`，监听 `127.0.0.1`（默认即如此，无需开「系统代理」）。
3. **开启外部控制 9090**：FlClash →「设置 → 控制」，External Controller = `127.0.0.1:9090`（FlClash 默认开启；脚本靠它测速、切换节点）。

> 无需开系统全局代理。脚本是先「选出验证过的节点」再启动 Antigravity 的。

## 3. 节点怎么选：全自动 + 后台自愈（不用手动选）

**启动时**（`launch-antigravity-proxy.vbs` 自动调用 `ensure-flclash-gemini.ps1`）：

1. 确保 FlClash 已运行且 `127.0.0.1:7890` 在监听（没运行会自动拉起）；
2. 通过外部控制接口（9090）测全节点延迟；
3. 过滤信息类假节点（「剩余流量 / 过期 / 官网 / 套餐」等）；
4. **降权受限地区**：CN、HK、MO、RU、BY、IR、KP、SY、CU 排到后面，优先日/新/美/台；
5. **优先优质线路**：延迟 ≤600ms 的 `HY2 / Reality / 家宽 / 原生 / 住宅 / 主力 / Gemini` 节点排最前；
6. 按延迟从低到高逐个验证：地区合规 → Gemini 接口 → Cloud Code 接口，**第一个全通过的节点直接启用**；
7. 若当前订阅全挂，自动切换其他订阅 Profile（5 分钟冷却）再选。

**运行期**（后台 `-Watch` 进程，跟随 Antigravity 生命周期）：

- 每 60 秒巡检当前节点延迟；
- 延迟 >1200ms 或超时 → 触发 10 秒连续突发测速；
- 超过 80% 样本劣化 → **无感切换**到更快的验证节点（不重启 Antigravity，不掉会话）；
- Antigravity 关闭后 5 秒内自动退出，不留后台进程。

**黑名单机制**：地区封锁的节点拉黑 24 小时；网络报错的节点拉黑 10 分钟，避免反复踩坑。

## 4. 怎么验证代理生效

- 双击桌面快捷方式「Antigravity (星夜猫娘)」：先弹星夜猫娘启动窗 → 自动选节点 → Antigravity 打开，即为成功；
- 日志：`~\.gemini\antigravity\flclash-gemini.log`（含每次切换节点的原因）；
- 黑名单：`~\.gemini\antigravity\flclash-gemini-blacklist.json`；
- Antigravity 内模型能正常对话 = 链路通。

## 5. 自定义（非默认路径 / 其他 Clash 客户端）

改 `~\.gemini\antigravity\ensure-flclash-gemini.ps1` 顶部参数即可：

| 参数 | 默认值 | 说明 |
| --- | --- | --- |
| `$ProxyPort` | 7890 | 本地混合代理端口 |
| `$ControllerUrl` | http://127.0.0.1:9090 | Clash 外部控制接口 |
| `$FlClashExe` | `C:\Program Files\FlClash\FlClash.exe` | FlClash 程序路径 |
| `$BlockedLocs` | CN/HK/MO/RU/BY/IR/KP/SY/CU | 降权地区列表 |
| `$PreferNamePattern` | HY2/Reality/家宽/原生/住宅/主力/Gemini | 优先节点关键词 |

- 用 Clash Verge / Mihomo Party 等其他客户端：只要同样满足「混合端口 7890 + 外部控制 9090」即可复用整套脚本；
- Antigravity 装在非默认路径：改 `launch-antigravity-proxy.vbs` 顶部的 `EXE_PATH`（已是 `%LOCALAPPDATA%` 环境变量拼接，支持任意用户名）。
