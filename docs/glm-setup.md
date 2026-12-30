# GLM-5.3 接入指南（agy-byom 网关）

> 在 Antigravity 中使用智谱 GLM-5.3 作为自定义模型（执行模型）。配置完成后，桌宠检测到 glm-5.3 会自动牵出**星夜柴犬**伴生小宠。

## 0. 链路说明

```
Antigravity ──> agy-byom 本地网关 (127.0.0.1:24180) ──> 智谱开放平台 (open.bigmodel.cn)
```

- 依赖插件：**agy-byom**（BYOM = Bring Your Own Model，把任意 OpenAI 兼容模型接进 Antigravity 的本地网关）
- 模型来源：智谱 AI **GLM Coding Plan**（https://open.bigmodel.cn ，OpenAI 兼容协议）

## 1. 安装 agy-byom 插件

- 方式 A：Antigravity 内 → Agent Marketplace / 插件管理 → 搜索 `agy-byom` → 安装；
- 方式 B：`git clone https://github.com/minhdevtry/agy-byom.git "$env:USERPROFILE\.gemini\config\plugins\agy-byom"` 后重启 Antigravity。

装好后终端里应有 `agy-byom` 命令（首次可能需重开终端）。

## 2. 准备 API Key

到 https://open.bigmodel.cn 开通 GLM Coding Plan，拿到 API Key。

> ⚠️ API Key 只保存在本机（BYOM Studio 或系统环境变量），**本仓库不含也不会收录任何真实密钥**——仓库里的 `byom\glm-5.3-config.template.json` 是脱敏模板（`apiKey` 为空）。

## 3. 导入配置（推荐：一键导入脱敏模板）

在仓库根目录执行：

```powershell
agy-byom import-config --file .\byom\glm-5.3-config.template.json --mode merge --sync
```

模板已按智谱 Coding Plan 调好全部参数：

| 参数 | 值 |
| --- | --- |
| provider | `openai`（`api: openai-compatible`） |
| baseUrl | `https://open.bigmodel.cn/api/coding/paas/v4` |
| 模型 | `glm-5.3`（200K 上下文 / 32K 输出 / 支持工具调用） |
| 思考档位 | `low / high / max`，默认 `high` |

然后填入你自己的 Key（二选一）：

- **BYOM Studio**：Antigravity 侧边栏打开 BYOM Studio → Providers → zhipu-glm → 粘贴 API Key → Sync；
- **命令行**：
  ```powershell
  $env:ZHIPU_API_KEY="你的Key"
  agy-byom add-provider --id openai --api openai-compatible --base-url https://open.bigmodel.cn/api/coding/paas/v4 --api-key-env ZHIPU_API_KEY --sync --json
  ```

## 4.（可选）手动添加等效配置

若不用模板，在 BYOM Studio 手动添加 Provider 时按第 3 节表格填即可；模型务必勾选「Reasoning」并开启 Thinking 档位。

## 5. 验证

```powershell
agy-byom doctor --json          # 网关健康检查
agy-byom test-tools --provider openai --json   # 工具调用连通性
```

- 打开 Antigravity 模型选择器，能看到 **glm-5.3（Low / High / Max）** 即接入成功；
- 切到 glm-5.3 干活：桌宠会牵出星夜柴犬伴生小宠，头顶云朵气泡显示它正在执行的任务；
- 详细排障见 agy-byom 插件内 `LLM_GUIDE.md`。

## 常见问题

- **模型列表里没有 glm-5.3**：确认执行了 `--sync`；`agy-byom byom_models` 查看网关当前暴露的模型；
- **请求 401/403**：API Key 未填或未生效，回 BYOM Studio 重新保存并 Sync；
- **国内直连还是走代理**：bigmodel.cn 是国内接口，不经 FlClash 也通；若你的 Clash 全局模式导致异常，给 FlClash 加直连规则 `open.bigmodel.cn`。
