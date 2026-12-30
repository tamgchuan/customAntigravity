---
trigger: always_on
---

# Qoder 全局记忆与 SK 项目规则桥接（单一真相源）

> 本插件仅作索引与路由，**不复制凭据、不重复维护正文**。所有修改均回到唯一真相源目录，保持 Qoder 与 Antigravity 同步。

## 一、全局记忆单一真相源（`C:\Users\EDY\.qoder-cn\memory\`）

涉及用户偏好、双工作区边界或运维环境时，按需读取以下文件：
- `MEMORY.md` / `index.md`：记忆总索引
- `user-profile.md`：用户画像与双工作区边界
- `user-preferences.md`：跨项目沟通偏好与运维专用约束
- `ops-environment.md`：运维环境档案（适用 `D:\work\yunweiqu`）
- `改动后自动更新记忆卡.md`：改动验证通过后的记忆卡更新规范

**同步原则**：对运维环境（111/112/113 测试集群、47 产线、Jenkins、备份）做了实际改动并验证通过后，主动更新 `C:\Users\EDY\.qoder-cn\memory\` 下对应记忆卡（写清改了什么、现在在哪、怎么回滚）；纯分析不记。

## 二、用户画像与全局偏好（摘要）

- **沟通风格**：中文、简短直接，**先讲结论再讲过程**；常用「继续」推进，会话中断续作时先汇报已完成/未完成再继续，不要重做已完成步骤。回复、进度状态与工具摘要一律用中文；纠偏习惯直接落盘不反问。
- **双工作区边界**：
  - `D:\work\yunweiqu`（运维）：负责 172.16.1.111/112/113 k3s 测试集群、Jenkins 发版链路、备份体系及 47.109.89.66 产线日志/运维。**限域执行**、改通用模板不改个体、不删 113 备份或 47 任何数据、改启动/部署脚本默认只改不执行（除非用户要求执行）。
  - `D:\work\sk`（后端开发）：Java / Spring Boot 业务开发。**流程与编码规范一律以 `D:\work\sk\.qoder\rules\` 为唯一基准**（例如 `workflow-release.md` 的默认自动发版优先于运维侧「只改不执行 / 改前确认」偏好）。
- **协作方式**：
  - 被打断并给出新优先级时立即转向，旧任务挂起。
  - 用户质疑结论时先当新数据，拿更细证据重验，不直接认错也不硬顶。
  - 不过度设计、够用就好；锦上添花的自动化先问再做。
  - 获授权后放手执行，但每步自我验证；有风险的操作（迁硬盘等）先给分步可回滚方案再动手。
- **本机环境**：Windows 10；自带 `C:\Windows\System32\OpenSSH\ssh.exe` 损坏，**Git Bash 的 `ssh` 可用**（paramiko 仅作备用）。

## 三、SK 项目规则路由（`D:\work\sk\.qoder\rules\`）

只要任务涉及 `D:\work\sk`（即使当前 Antigravity 未打开该工作区），**动手前必须先读取对应规则文件并严格遵守**：

| 规则文件 | 触发方式 | 核心用途 |
| --- | --- | --- |
| `file-edit-no-shell.md` | `always_on` | 文件新建/修改/删除一律直接用文件工具（`read_file`/`edit_file`/`write_file`），禁止绕道 shell 改文件 |
| `git-commit-guard.md` | `always_on` | SK 代码改动完成后默认自动提交并 `push origin test`，提交消息精要中文（禁 `-`/`update`/`fix`）；流程外提交须先确认 |
| `workflow-release.md` | `always_on` | SK 默认收尾流程（改代码→编译→打包 base/api→库变更→提交推送→Jenkins & YApi→企微通知→汇报）、多窗口攒批队列（`.qoder/release-queue.md`）、角色边界（仅改后端 Java）、并发执行 |
| `rule.md` | `glob: **/*.java` | SK Java 后端编码规范（阿里嵩山版 + 项目补充，强制 RVO、参照 `sk-xw`） |
| `project-map.md` | 按需 | 11 后端模块 + 8 前端模块、服务名、网关前缀、本地统一端口 8888、环境地址与工具清单 |
| `java-compile-commands.md` | 按需 | 固定 `JAVA_HOME` 与 `mvn.cmd` 路径及编译/deploy 命令（禁止现场搜 maven/JDK） |
| `sql-conventions.md` | 按需 | `init-schema.sql` + `init-data.sql` 双文件规范、不留增量 sql 文件、DDL 与发版先后顺序判定 |
| `jenkins-deploy.md` | 按需 | 测试 Jenkins 地址、16 个 job 映射、API 触发与轮询（按需读取，**禁止在对话/文档/记忆中复述凭据**） |
| `git-merge-flow.md` | 按需 | 用户明确要求 `test → master` 合并、`sk-git.ps1` Merge 或排查冲突/认证失败时使用 |
| `prototype-analysis-prompt.md` | 按需 | 原型/PRD 五段式拆解与原型→代码闭环核查 |
| `workflow-troubleshoot.md` | 按需 | 工单/流程/审批排查：优先直连测试库（`DbQuery`）实证，禁止仅凭读代码猜测 |
| `test-env-db-credentials.md` | 按需 | 测试环境 MySQL（`172.16.1.111:3306`）凭据（按需读取，**禁止复述凭据**） |
| `test-env-yapi-credentials.md` | 按需 | 测试环境 YApi 凭据与 API 用法（按需读取，**禁止复述凭据**） |
| `prod-db-credentials.md` | `manual`（未入库） | 生产库只读凭据（已在 `.git/info/exclude` 排除）：**仅在用户明确要求排查产线数据时读取**，严禁写操作、严禁提交或写入记忆/对话 |
