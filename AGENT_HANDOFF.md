# AGENT_HANDOFF — 星夜猫娘自定义全链路交接手册

> 写给下一个 Agent：用户 Antigravity 的全部自定义配置都在本归档，拿走即用。
> 一键恢复：`powershell -ExecutionPolicy Bypass -File C:\Users\EDY\.gemini\custom-archive\restore.ps1`
> 结构化清单见同目录 `MANIFEST.json`。用户偏好：中文、简短直接、先结论后过程。

## 一、全链路一览（从开机到对话）

```mermaid
flowchart LR
    A[桌面 Antigravity-withProxy 快捷方式] --> B[launch-antigravity-proxy.vbs]
    B --> C[ensure-flclash-gemini.ps1<br/>FlClash 就绪+选最优 Gemini 节点+BYOM 网关]
    C --> D[Antigravity.exe 启动<br/>原生 Gemini + BYOM glm-5.3]
    D --> E[星夜猫娘主题]
    D --> F[AntigravityPet 桌宠<br/>计划任务 AntigravityPetLauncher]
    F --> G[右键 📊 用量<br/>node 调 usage_reader.mjs]
    D --> H[qoder-bridge 插件<br/>路由 C:\Users\EDY\.qoder-cn\memory\]
```

## 二、五大模块速查

| 模块 | 归档位置 | 恢复到 | 关键点 |
| --- | --- | --- | --- |
| 代理/启动链路 | `proxy\` | `C:\Users\EDY\.gemini\antigravity\` | vbs→ps1 选节点；-Watch 5 秒自愈；agy-byom 网关 127.0.0.1:24180 |
| 桌宠 | `pet\` | `~\.gemini\config\plugins\antigravity-pet\` | 单文件 WPF C#；窗口跟随；右键菜单精简；用量窗口（汇总+分布+模型明细） |
| 用量数据源 | 不在归档（marketplace 装的 usage 插件） | `~\.gemini\config\plugins\usage\` | `usage_reader.mjs` + Node.js；详见 MANIFEST "usage-data" |
| 主题 | `theme\starry-catgirl-theme\` | `~\.gemini\config\plugins\starry-catgirl-theme\` | 恢复后需用户手动 Themes → Apply |
| 规则/记忆 | `plugins\qoder-bridge\` + `memory\` | `~\.gemini\config\plugins\qoder-bridge\` + `C:\Users\EDY\.qoder-cn\memory\` | memory 只在目标不存在时恢复；归档版 ops-environment.md 已脱敏 |

## 三、模型感知桌宠系统（2026-12-30 新增）

- **4 形象随模型切换**：每 2 秒扫 `%USERPROFILE%\.gemini\antigravity\brain\*\.system_generated\logs\transcript.jsonl`（10 分钟内最新，读末尾 8KB，正则取最后一个 `"model"`）。
  - 主管模型：neon→`starry-catgirl` 猫娘、carbon→`starry-catqueen` 猫女王（切主宠形象）；
  - 执行器：glm-5.3→`starry-puppy` 小狗、helium→`starry-kitten` 小猫（**主宠形象不变**，右侧弹伴生小宠，贝塞尔牵引绳 220×130 透明穿透窗口，主管回来 6 秒后收起防闪烁）；
- **思考强度徽章**：model 后缀 low/medium/high/xhigh|max → 头顶 ♪ 轻松 / ✦ 专注 / ⚡ 高能 / 🔥 烧脑（右上角徽章，紫→粉渐变）；
- **云朵对话框**：主气泡 CornerRadius(18)+紫色柔光阴影，下方两颗渐小圆点尾巴（SetBinding 绑主气泡 Background/BorderBrush/Visibility，hover 变色自动同步）；
- **自由活动+碰撞回位**：默认 AutoWalk=true、SnapToAgy=false；宠物中心点落入 Antigravity 窗口矩形时 0.28 平滑回右上角+CancelWalk（<24px 视为到位），拖出编辑器外则完全放任；
- **新控制 API**：`POST /control {"effort":"low|medium|high|max"}`、`{"companion":"puppy|kitten|none"}`、`{"autoSwitchByModel":true}`。

## 四、用量窗口实现要点（2026-12-29 定稿）

- 源码：`pet\app\AntigravityPet.cs`（单文件，`RunNodeUsageQuery()` 起约 5245 行）
- 数据流：`node --no-warnings -e` 动态 `import()` usage 插件 `usage_reader.mjs` → 先 `queryUsage({period:'30d',scope:'all'})` 取 `breakdown.sessions[0].sessionId` 当"当前会话" → 再 `queryUsage({period:'30d',scope:'current',currentConversationId})` → 返回 `{totals, breakdown:{models,...}, currentConversationTitle}`
- UI（480×460 星夜紫）：标题行（📊 模型用量 + 当前会话 + ⟳/✕）→ 汇总 5 列（已处理/缓存输入+命中率徽章/未缓存/输出/缓存节省，绿色）→ 按类型分布分段条+图例（输入/缓存读取/输出）→ 模型明细（序号+模型名+Token 总量+次行 命中率·输入·输出·费用+紫色进度条）
- `totals` 字段：`processedTokens / cachedInputTokens / uncachedInputTokens / outputTokens / cacheHitRate(0~1) / cacheSavingsUsd / costUsd`

## 四、坑位备忘（改 .cs 必读）

1. **编译**：`Stop-Process -Name AntigravityPet -Force` 等 2 秒再 `csc.exe`，否则 CS0016 exe 被锁。
2. **启动**：只认 `schtasks /Run /TN "AntigravityPetLauncher"`（build.ps1 注册的 Interactive 按需任务）。
3. **JSON 数组**：`JavaScriptSerializer` 反序列化数组是 `ArrayList`，`as object[]` 恒 null，用 `System.Collections.IEnumerable` 遍历。
4. **Path 冲突**：文件同时 using `System.IO` 与 `System.Windows.Shapes`，用全限定 `System.IO.Path.Combine`。
5. **编译命令**（完整）：见 `restore.ps1` 第 [4/7] 步（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` + WPF 引用集）。
6. **控制 API**：`POST http://127.0.0.1:47821/control`（action: autoWalk/snapToAgy/soundAlert/autoStartOnBoot/show/quit；另有 effort:low|medium|high|max、companion:puppy|kitten|none、autoSwitchByModel 布尔）；皮肤 `POST /skin {"skin":"starry-catgirl|starry-catqueen|starry-kitten|starry-puppy"}`。
7. **正常警告**：CS0618 FormattedText、CS0414 _pendingSingleConvId/_pendingSingleTitle 为无害残留。

## 五、恢复后验收清单（2026-12-30 更新）

- [ ] 进程 `AntigravityPet` 存在，右键菜单只有 4 项，📊 用量能显示当前会话数据
- [ ] 切换模型/思考强度后 2 秒内：主宠形象或头顶徽章变化；执行器干活时出现牵绳小宠
- [ ] 拖宠物到编辑器外松手 → 自由活动；拖回编辑器内 → 自动回右上角
- [ ] 双击 Antigravity-withProxy 能启动（FlClash 日志有选中节点）
- [ ] 设置 → Themes 有「星夜猫娘」并手动 Apply
- [ ] 新会话问 Agent「记忆卡在哪」，能答出 `C:\Users\EDY\.qoder-cn\memory\`
- [ ] `agy-byom status` 网关在线（127.0.0.1:24180）

## 六、凭据纪律

- 本归档与 `memory\ops-environment.md`（归档副本）**不含任何真实凭据**；ES 密码只存在原记忆文件 `C:\Users\EDY\.qoder-cn\memory\ops-environment.md`。
- SK 项目规则 `D:\work\sk\.qoder\rules\` 的凭据文件（test-env-db / yapi / prod-db）从未进入归档，恢复也不涉及。
