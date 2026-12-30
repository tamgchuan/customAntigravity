---
name: antigravity-proxy-setup
description: 本机 Antigravity + FlClash 代理启动器/自愈守护与 iPhone Clash Mi Gemini 分流归档（2026-12-27 验证）
metadata:
  type: project
  category: others
  source: user
  keywords: FlClash, Gemini, Antigravity, 黑名单, 代理
---

# Antigravity 代理启动、自愈守护与 iPhone Gemini 分流

> 更新日期：2026-12-28（新增「六」agy-byom BYOM 网关层并实测修复；2026-12-27 代理/守护方案见「一~五」；本文件不含任何节点密码、UUID 或控制器密钥）。

## 一、本机核心文件与架构

| 文件 | 作用 |
| --- | --- |
| `C:\Users\EDY\.gemini\antigravity\launch-antigravity-proxy.vbs` | 快捷方式启动器。检测到 `Antigravity.exe` 主进程（排除 `--type=` 和 `--import=`）已在运行时，直接走单实例机制秒唤回托盘窗口、不再 `taskkill`；冷启动时**同步**先等 FlClash 与可用节点就绪再开窗口（避免白屏）；仅对 Antigravity 注入 `127.0.0.1:7890` 代理（`NO_PROXY=localhost,127.0.0.1,::1`），不污染系统代理或内网；传 `--restart` / `-restart` 可强制杀进程冷重启。 |
| `C:\Users\EDY\.gemini\antigravity\ensure-flclash-gemini.ps1` | **纯全局模式**选节点与自愈守护脚本（纯 ASCII 编码 + `[char]0xXXXX`/`\uXXXX` 以兼容 PowerShell 5.1）。 |
| `C:\Users\EDY\.gemini\antigravity\flclash-gemini-blacklist.json` | 持久化节点黑名单（UTF-8 JSON，`节点名 -> 过期时间`）。被 Antigravity 实锤地区拦截拉黑 **24 小时**，网络错误拉黑 **10 分钟**；重启不丢，启动快速路径也会跳过黑名单节点。 |
| `C:\Users\EDY\.gemini\antigravity\flclash-gemini.log` | 选节点、切换、黑名单与守护运行日志。 |
| `C:\Users\EDY\.gemini\antigravity\flclash-gemini-watch.pid` | 当前后台 `-Watch` 守护进程 PID。 |

## 二、FlClash 与守护策略（2026-12-27 定稿）

- **FlClash 基础设置**：保持 **系统代理 = 关**、**虚拟网卡 = 关**、**全局模式（`global`）**（脚本也会自动确保 `mode=global` 并直接切换 `GLOBAL` 分组，彻底规避规则模式多分组/空壳分组/直连测速误判）。
- **节点优先级**：优先 `HY2 / Reality / 家宽 / 原生 / 住宅 / 主力 / Gemini`（已移除易假解锁的 `-GPT` 与 `-A` 提档）；香港/澳门/俄罗斯/白俄/伊朗等受限地区始终先降级为 Tier 2。
- **校验流水线**：
  1. **YouTube `GL` 国家码（硬门槛）**：必须返回非空且非受限地区码，直接过滤假解锁节点。
  2. `https://gemini.google.com/app` 返回 HTTP `200` 且无跳 `/faq` 或不支持提示。
  3. `generativelanguage.googleapis.com` 带无效测试 Key 返回 `API_KEY_INVALID`（非 `FAILED_PRECONDITION`）。
  4. `daily-cloudcode-pa.googleapis.com` 可达且 `antigravity.google` HEAD 返回 `200`/`3x`。
- **切后必清长连接**：选中新节点后调用 Clash `/connections` DELETE 掉旧的 Google / Antigravity HTTP/2 长连接，避免继续往老节点发请求触发连环误切。
- **启动体验**：
  - 原生中文 WinForms 进度窗（`Antigravity 启动中`，marquee 动画进度条 + 实时步骤 + `取消` 按钮，仅冷启动显示，`-Watch` / `-DryRun` / `-NoUi` 不显示）。
  - 快速路径：当前节点不在黑名单且校验通过时直接放行，跳过全量测速（约 8 秒内完成）。
  - 无可用节点/控制器未响应时弹出中文提示框：点「是」强行启动（后台继续尝试切换），点「否」取消启动并**自动弹出 FlClash 主窗口**方便换订阅或更新节点。
- **5 秒实时自愈守护（`-Watch`）**：
  - FlClash `7890`/`9090` 断开时自动拉起 FlClash 并重选节点（30 秒冷却）。
  - 实时监听 `C:\Users\EDY\AppData\Roaming\Antigravity\logs\language_server.log`：捕获 `FAILED_PRECONDITION` / `User location is not supported` / `PERMISSION_DENIED ... Your location is not eligible`（拉黑 24h）或网络 `EOF` / 超时（校验失败拉黑 10m），含 **20 秒切后宽限期** 防残留报错连环拉黑。
  - 每 60 秒定期延迟检测（已放宽阈值）：`HighDelayMs=1200`、`BurstBadRatio=0.80`、`BurstPingTimeoutMs=3500`、`MinImproveMs=300`、`DelayTimeoutMs=5000`、`PreferMaxDelayMs=600`。
- **双订阅自动容灾切换（`魔戒.net` ↔ `Luckeve-`）**：启动或运行中若当前订阅没有任何可用/可达节点（慢但可用时不切订阅），自动备份 `shared_preferences.json` 至 `flclash-prefs.bak`、切换至 `profiles\*.yaml` 中的另一订阅并强制 `global` 模式重选节点；重启失败自动回滚配置。守护模式带 **5 分钟冷却**防断网时反复横跳。

## 三、Antigravity 桌面端备忘

- **关窗口收起到托盘**：「设置 > 常规 > 应用 > 保留在菜单栏中」（底层 `app_storage.json` 的 `runInBackground: true`）在 Windows 上对应右下角系统托盘图标；任务栏最小化仍用右上角 `—`。
- **上下文进度环**：「设置 > 外观 > 高级设置 > 聊天布局 > 上下文和配额指示器」（默认关闭）；接近上限会自动压缩，也可手动 `/compact` 或用 `/btw` 临时插问。
- **Claude / GPT 独立额度**：与 Gemini 额度池分开计费，直接切模型即可使用（需正式付费订阅且未填个人 Gemini API Key）。

## 四、iPhone 端（Clash 蓝猫 / Clash Mi）

- 在 **配置中心 → 覆写库** 新增 JS 覆写 `Gemini` 并绑定当前订阅，保持 **规则模式**：
  - 创建 `Gemini-Auto`（`url-test`，`include-all: true`，`filter: "(?i)新加坡|SG|日本|JP|台湾|TW|美国|US"`，`exclude-filter` 排除香港/澳门/俄罗斯及流量提示，`url: "https://gemini.google.com/app"`，`expected-status: 200`，`interval: 180`，`tolerance: 80`）。
  - 前置规则将 `GEOSITE,google`、`google.com`、`googleapis.com`、`gstatic.com`、`googleusercontent.com`、`ai.google.dev` 指向 `Gemini-Auto`。
- 无需手动在 `Gemini-Auto` 内选节点（保持「自动选最快」即可）。

## 五、常用排障与回滚

- **清空黑名单**：将 `flclash-gemini-blacklist.json` 内容改为 `{}` 或删除该文件。
- **强制冷重启**：运行 `wscript.exe "C:\Users\EDY\.gemini\antigravity\launch-antigravity-proxy.vbs" --restart`。
- **查看日志**：`flclash-gemini.log` 与 `C:\Users\EDY\AppData\Roaming\Antigravity\logs\language_server.log`。
- **已知踩坑节点（魔戒）**：`日本-优化2`、`日本JP-A` 曾未登录 `gl=US` 通过但发消息报 `FAILED_PRECONDITION`，已写入 24h 黑名单；`日本JP-HY2` 实测最稳。
- **已修复：冷启动静默失败（2026-12-27 下午，已验证）**：症状=点桌面图标毫无反应/进度窗一闪即逝、`flclash-gemini.log` 停在 `skipping fast-path and scanning...` 再无下文、`Antigravity.exe` 不出现。根因=`Select-NodeWithProfileFailover` 的参数 `[ref]$LastFailoverTime = $null` 带了 `$null` 默认值，PowerShell 5.1 在主流程（约 1402 行）不传该参数时会对默认值做 [ref] 转换并直接抛参数绑定错误，脚本以非 0 退出，而 VBS 用 `-WindowStyle Hidden` 运行把报错吞掉；只有走全量扫描（当前节点在黑名单/不健康）才触发，快速路径不经过所以此前没暴露。修复=删掉该默认值（`[ref]$LastFailoverTime`），`-Watch` 各调用点本就显式传 `[ref]$lastProfileFailoverTime` 不受影响。排查此类静默失败的通用手法：在**可见控制台**手动跑 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Users\EDY\.gemini\antigravity\ensure-flclash-gemini.ps1" -DryRun`（或去掉 -DryRun）看真实报错和退出码，`-DryRun` 只测速不切节点。回滚=把该参数改回带默认值前的完整函数签名即可（不推荐，必复现）。
- **后续永久加固（2026-12-27 15:34，已实测）**：在快速修复基础上进一步对 `ensure-flclash-gemini.ps1` 完成 4 项加固并重启守护进程（PID 7228）：
  1. 彻底移除 `[ref]$LastFailoverTime` 参数，改用脚本级 `$script:LastProfileFailoverTime`（全文件已无任何 `LastFailoverTime` `[ref]` 引用）。
  2. Startup Mode 与 Watch Mode 均补齐顶层 `catch`：启动异常记录 `FATAL Startup error (line ...)` 并弹中文 `YesNo` 错误框（支持「强行启动 Antigravity」或「取消」），杜绝隐藏 VBS 静默吞错；守护异常记录 `FATAL Watch error`。
  3. 开机后 FlClash 控制器 `127.0.0.1:9090` 等待窗口由 `1.5s`（`6×250ms`）放宽至 `15s`（`30×500ms`，支持中途取消）。
  4. 新增 `-ForceScan` 开关跳过快速路径以真实覆盖全量扫描；已实测 `-NoUi -ForceScan` 返回 `EXIT_CODE=0`（加载并排除 2 条黑名单 → 选中 `日本JP-HY2` 197ms `loc=JP` `gl=JP`），AST 解析 `PARSE_ERRORS=0`、正文 `NON_ASCII_BODY_CHARS=0`。
  - **回滚**：如新加固异常，可在 `ensure-flclash-gemini.ps1` 中将 `catch`、`$script:LastProfileFailoverTime` 及控制器等待循环按需还原（不建议恢复 `[ref]` 默认值写法）。
- **已修复：双订阅自动切换未重拉 FlClash.exe + 脱离式拉起 + 断连正则补全（2026-12-27 15:44–15:50，已实测）**：
  - **根因 1（双订阅切换 bug）**：`FlClashCore.exe` 由系统服务 `FlClashHelperService.exe` 托管（非 `FlClash.exe` 子进程），`Switch-FlClashProfile` 杀掉 `FlClash.exe` 后端口 `7890`/`9090` 仍通，旧版调用 `Ensure-FlClashReady` 命中端口通直接短路返回 `$true`，既不重启 `FlClash.exe` 也未让内核重载新订阅。
  - **根因 2（15:46–15:47 重试未切节点空窗期）**：15:44:09 往返测试先停了旧 `-Watch`（PID 12960），且测试里 `Switch-FlClashProfile` 用 `Start-Process` 拉起的 `FlClash.exe` 在 15:44:20 命令退出时被 Job Object 连带回收，造成 15:44:20–15:47:28 无守护进程在线、且 15:45:31 手动拉起 FlClash 时连到了受限出口；同时 `$isNetErr` 漏了 Windows Go 的 `wsarecv` / `forcibly closed` / `actively refused`。
  - **修复内容**：
    1. `Ensure-FlClashReady` 增加 `FlClash` 进程存在性校验（`$portOk -and $ctrlOk -and $uiUp`）。
    2. `Switch-FlClashProfile` 写完 `shared_preferences.json` 后**无条件拉起 `FlClash.exe`**，解析目标订阅 YAML 独有节点名并轮询 `GET /proxies`（最长 25s）确认内核已重载；超时/异常回滚先停 `FlClash.exe` 再覆盖恢复 `flclash-prefs.bak`。
    3. 新增 `Start-FlClashDetached`（WMI `Win32_Process.Create` + `ShowWindow=7` 最小化不抢焦点，失败回退 `Start-Process`），替换 `Ensure-FlClashReady`、`Switch-FlClashProfile`（含回滚）和 Startup Mode Step 1 共 5 处调用（弹窗点「否」打开界面的 3 处保留前台启动）。
    4. Watch Mode `$isNetErr` 正则追加 `|wsarecv|forcibly closed|actively refused`。
  - **实测验证**：`魔戒.net (362150461534375936, 41 节点)` → `Luckeve- (389417403534774272, 18 节点, 含美国01等)` → `魔戒.net (41 节点, 日本JP-HY2, Ok=True, loc=JP, gl=JP)` 往返通过；`PARSE_ERRORS=0`、`NON_ASCII_BODY_CHARS=0`；4 条真实日志报错正则自测全 `PASS=True`；新版 `-Watch` 已通过 WMI 接管（`PID=8296`，保留当前 `Luckeve-` / `美国01（主力节点）` 与 `FlClash.exe PID=6452`、`Antigravity.exe PID=12052`）。
  - **回滚**：按需还原 `Start-FlClashDetached`、`Ensure-FlClashReady`、`Switch-FlClashProfile` 与 `$isNetErr` 正则即可（不建议还原双订阅切换旧逻辑）。

## 六、agy-byom BYOM 网关层（2026-12-28 安装并实测修复）

- **安装**：agy-byom v1.5.13（Antigravity 的 BYOM 本地网关+插件），二进制 `C:\Users\EDY\AppData\Local\agy-byom\bin\agy-byom.exe`，配置 `C:\Users\EDY\AppData\Roaming\agy-byom\config.json`，网关 `http://127.0.0.1:24180`。CLI：`fix / status / verify / settings / add-provider / uninstall` 等。
- **接管机制（装完“原生模型消失”的根因）**：安装向 `HKCU\Environment` 写入 `CLOUD_CODE_URL`、`GOOGLE_GEMINI_BASE_URL`、`AICODE_ENDPOINT_URL` = `http://127.0.0.1:24180` 和假 `GEMINI_API_KEY=agy-byom-local`（另有标记 `AGY_BYOM_USER_ENV`）。Antigravity 的模型目录/配额/账号接口（`/v1internal:loadCodeAssist` 等）全部改从本地网关拉取；原生目录靠网关**回转发** `cloudcode-pa.googleapis.com` 实现。
- **关键依赖（2026-12-28 15:06 恢复确认）**：网关必须保持出站代理 `http://127.0.0.1:7890`（`agy-byom` 仅支持全局 `proxyUrl`，无单 provider 开关）。网关负责把 Antigravity 的目录/配额/认证（`/v1internal:loadCodeAssist`）及原生 Gemini 请求回转发至 `cloudcode-pa.googleapis.com`，若清空代理会导致 Google 回转发直连卡死（即便聊天全用 GLM 也会影响启动/刷新目录与原生模型）。
- **自启与已知坑**：登录自启 = `Startup\agy-byom.vbs` → `agy-byom.exe serve`。安装会话拉起的网关进程约 5 分钟后被 Job Object 回收（同 FlClash 教训），且无守护；网关掉线时 `agy-byom fix` 可一键拉起并自检（vault/gateway/sync/plugin/routing 全过）。
- **修复链（2026-12-28 14:03–14:09 实测）**：`agy-byom fix`（拉起网关）→ （曾设 `--proxy-url http://127.0.0.1:7890`，2026-12-28 14:59 已 `--clear-proxy`，智谱国内直连更快更稳，网关出站不再走 FlClash）→ Antigravity 语言服务器 `loadCodeAssist` 返回 200，目录 3 个模型（2 原生 + 1 BYOM `glm-5.3`），`agy-byom verify` 全 PASS。
- **冷启动进度条集成（2026-12-28 实测）**：`ensure-flclash-gemini.ps1` 新增 `Ensure-ByomGatewayBestEffort`，在 Step 1（FlClash 7890 就绪）之后、Step 2（控制器与选节点）之前执行，进度条显示「正在检查/启动 BYOM 模型网关...」。已监听 `127.0.0.1:24180` 则直接跳过；未监听则通过 WMI `Win32_Process.Create`（`ShowWindow=0` 隐藏无黑窗、脱离 Job Object，失败回退 `Start-Process -WindowStyle Hidden`）拉起 `agy-byom.exe serve` 并最多等待 5 秒。全程 `try/catch` 兜底（fail-open），无论文件缺失、拉起报错或超时均只记 `WARN` 日志、不弹窗不阻断主业务启动。回滚：删除 `Ensure-ByomGatewayBestEffort` 函数及 Step 1.5 调用即可。
- **智谱 provider 现状（2026-12-28 15:11 定稿）**：已在 BYOM Studio 配置 `zhipu-test`（id `openai`，`auth: bearer`、Coding Plan 专属地址 `https://open.bigmodel.cn/api/coding/paas/v4`、模型 `glm-5.3`、`reasoning: true`、Thinking `enabled`、efforts `low / high / max`、默认 `high`、Context window `200000`、maxTokens `32768`、默认输出 `16384`），`agy-byom test-tools --provider openai --model glm-5.3 --json` 通过（`toolCalled: true`）。GLM-5.x 为常驻思考模型，不能发 `thinking: disabled`（会 400 code 1210），强度靠 `reasoning_effort` 控制。当前用法：`glm-5.3` 只做执行器（默认 `high`）；`glm-5.4` 已于 2026-12-28 15:11 从网关配置移除（实测当大脑效果不佳），大脑改用原生 Gemini 模型。
- **出站代理（2026-12-28 15:06 恢复）**：已执行 `agy-byom settings --proxy-url http://127.0.0.1:7890 --sync` 恢复全局出站代理；`agy-byom verify` 全 PASS，`test-tools` glm-5.3 返回 `ok: true` / `toolCalled: true`（2.09s）。如需临时排查直连：`agy-byom settings --clear-proxy --sync`（不建议常驻）。
- **回滚（恢复纯原生）**：`agy-byom uninstall --purge`；再手动删 `HKCU\Environment` 的 `CLOUD_CODE_URL` / `GOOGLE_GEMINI_BASE_URL` / `AICODE_ENDPOINT_URL` / `GEMINI_API_KEY` / `AGY_BYOM_USER_ENV` 和 `Startup\agy-byom.vbs`，完全退出并重启 Antigravity 即回到安装前状态。
