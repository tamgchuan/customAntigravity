---
type: reference
updated: 2026-12-27
---

# 运维环境档案（源自 AutoClaw 运维文档 + Qoder 会话轨迹）

> **作用域**：本档案适用于 `D:\work\yunweiqu` 运维项目（111/112/113 k3s + 47 产线）。`D:\work\sk` 业务模块 / 端口 / 最新 16 个 Jenkins job 清单请以 `D:\work\sk\.qoder\rules\project-map.md` 与 `jenkins-deploy.md` 为唯一基准。
> 文中提到的项目记忆卡（`autoclaw-migration`、`113固态盘迁移`、`Jenkins发版模板单一来源`、`es-logging-architecture`、`logback-ignore-bug`、`deploy-script-lock-bug`）均位于 `C:\Users\EDY\.qoder-cn\projects\D--work-yunweiqu\memory\`，仅在 `yunweiqu` 工作区自动加载。
> 完整原文：AutoClaw 账号目录 `projects\Default\` 下三份 md（k3s运维档案 / admin-management日志接入诊断 / Jenkins发版通知改造记录），见 `D--work-yunweiqu\memory\autoclaw-migration.md`。

## 服务器与集群

| 主机 | 角色 |
|---|---|
| 172.16.1.111 | k3s agent（hostname k3s-master-9fd15531），跑多数业务 Pod + Kuboard + Kibana（宿主机 docker，http://172.16.1.111:5601） |
| 172.16.1.112 | k3s agent（k3s-node1） |
| 172.16.1.113 | k3s server（control-plane）；宿主机跑 Jenkins 容器、registry(5000)、部分业务 Pod |
| 47.109.89.66 | **产线**（云端，docker-compose 部署，非 k3s）；frpc 隧道 47:18888 → 172 内网 8888（frpc_djdc 容器在 111 上） |

- k3s v1.35.5，containerd 2.2.3；kubeconfig 在 113：`export KUBECONFIG=/etc/rancher/k3s/k3s.yaml`
- **113 磁盘布局**：`/`（70G）在 NVMe 固态；`/home`（1.1T）逻辑卷大部分落在 1TB 机械盘。2026-12-09 已把 Docker 镜像层（containerd）、Jenkins 目录、`/home/tmp` 迁到系统盘 `/var/lib/fastdata`（后两者 bind mount 挂回原路径）；镜像仓库 `/home/registry`、k3s 数据仍在机械盘；系统盘 ≥80% 有企微告警。详见 `D--work-yunweiqu\memory\113固态盘迁移.md`
- 业务命名空间：admin/clinic/core/doctor/pay/pharmacist/platform/tcm/xw-management、admin-web、platform-web、xw-app、his-admin-management、his-management、logging、jenkins、kuboard、minio-tenant 等（`skywalking` 已于 2026-12-27 备份并彻底移除）

## 本机远程执行（Qoder Git Bash，2026-12-06 实测）

- Qoder 桌面端自带 Git Bash 的 `ssh` **直接可用**（当日会话全程用它连 111/112/113/47 均成功）
- 111/112/113：`ssh root@172.16.1.11x`，默认密钥 `~/.ssh/id_rsa`，无需 -i
- 47：`ssh -i "D:\work\47.109.89.66_id_ed25519" -p 2288 root@47.109.89.66`（`~/.ssh/config` 里有 Host 条目但 IdentityFile 指向旧的 C:\work 路径；D:\work 的 key 实测可用；`D:\work\172.16.1.111_id_ed25519` 对 111 **不**生效）
- Windows 自带 `C:\Windows\System32\OpenSSH\ssh.exe` 仍是坏的；AutoClaw 时代 paramiko 方案（tools/ssh_run.py）可作备用
- Git Bash / cmd 里 `python`/`node` 均不在 PATH

## 产线 47 栈（docker-compose）

- compose 目录：`/www/dk_project/dk_app/elasticsearch/elasticsearch_z3Ma/`（ES + Kibana + filebeat 同目录，含 filebeat.yml）
- 容器：ES 9.2.3 单节点 + Kibana 9.2.3 + filebeat 9.2.3 + zipkin + gitea（zipkin/gitea 等非日志容器不许动）
- 应用是**宿主机 java 进程**（非容器）：admin-management×2、core-management×2、xw-management×2、nacos；日志目录 `/data/app/<项目>/logs/`
- 宿主机有宝塔面板 cron（加 crontab 必须先 `crontab -l` 保留存量再追加）

## ES 凭据与访问

- 113 测试：ES 8.19.26 三节点（logging ns，StatefulSet elasticsearch-0/1/2），NodePort 30920；账号 elastic，密码已脱敏（见原记忆文件 C:\Users\EDY\.qoder-cn\memory\ops-environment.md）
- 47 产线：ES 9.2.3，账号 elastic，密码已脱敏（见原记忆文件）；节点直连 service DNS 不通，要在容器/宿主机 curl localhost:9200
- 两集群 ES 8+/9+ 默认禁通配符删除索引（action.destructive_requires_name），删除须逐个点名

## 日志链路（2026-12-06 分类改造后）

```
logback → /data/app(47) 或 /home/app(113) 的 <服务名>/logs/<服务名>[-request/-error/-slow].log
  → Filebeat 单输入（dissect 按目录提取 project_name + 文件名后缀分类 log_category）
  → ES 索引 sk-<服务名>-<类型>-yyyy.MM.dd（类型 app/request/error/slow；ILM 保留 365 天）
```

- 113：filebeat 7.17.21 DaemonSet（logging ns），glob `/home/app/*/logs/*.log`，registry 持久化宿主机 `/var/lib/filebeat/data`（属主必须 uid 1000）
- 47：filebeat 9.2.3 容器，glob `/data/app/*/logs/*.log`，输入 id 固定 `app-log`（registry 连续性关键），docker restart 保留 registry
- 应用日志挂载：k8s applogs hostPath `/home/app/<服务名>/logs`（DirectoryOrCreate）→ 容器 `/data/app/<服务名>/logs` 与 `/app/logs` 双路径
- **113 测试 ES 链路（2026-12-27 升级完毕）**：索引改按月 `sk-<项目>-<类型>-yyyy.MM`、0 副本、90 天 ILM（`sk-logs-90days`），已删 `sw_*` 残留（分片 **862→454**、磁盘 **6.5GB→1.58GB**）；模板挂 `sk-log-pipeline` 结构化拆出 `trace_id`/`log_level`/`client_ip`/`http_url`/`http_status`/`cost_ms`/`api_method` 并以日志北京时间覆盖 `@timestamp`；Filebeat 去无效 `add_kubernetes_metadata` 并收紧 `exclude_lines: ['\] DEBUG ']`；111 Kibana 补齐 `sk-pay*`；备份在 `113:/root/es-backup-20261227/`。`sk-base` 已改 `logback-spring.xml`、修单行格式并将 `GlobalControllerAspect` 响应日志截断上限收紧为 `1000`（`f159733`/`5db2004`，已发 `his-management` #127 验证 36.2s SUCCESS），`sk-xw` 已降级 `TenantBaseJob` 高频日志。
- **47 产线 ES 链路（2026-12-27 升级完毕）**：同步 `sk-log-pipeline` + `sk-project-template`（维持 `priority: 5000 < 9999`）；ES 堆 `1g → 2g`（保留 `MEMORY_LIMIT=0MB`），`green` / `active_shards 271` / `heap.percent 31%`；Filebeat 加 `fingerprint.length: 64`、`ignore_older: 24h`、`exclude_files: ['\.gz$', '/ignore/']`、按月索引；47 Kibana 补齐 `sk-core*` 与 `sk-*`；备份在 `47:/www/dk_project/dk_app/elasticsearch/elasticsearch_z3Ma/backup-20261227/`。
- **113 私有镜像仓库与 k3s mirror（2026-12-27 优化完毕）**：已镜像 `172.16.1.113:5000/rancher/mirrored-pause:3.6`，三节点（111/112/113）`/etc/rancher/k3s/registries.yaml` 均已将 `http://172.16.1.113:5000` 置为 `docker.io` 首选并顺序重启生效（备份 `.bak-20261227`）；113 registry GC 后磁盘 **`83G → 5.1G`（-94%）**。
- 详细设计与坑见 `D--work-yunweiqu\memory\es-logging-architecture.md`；应用侧 logback 写错 ignore 路径事故见 `D--work-yunweiqu\memory\logback-ignore-bug.md`

## Jenkins（113 宿主机 docker 容器 `jenkins`）

- 数据目录 `/home/docker/jenkins/data` → 容器 `/var/jenkins_home`；UI **http://172.16.1.113:18080**（容器 8080 → 宿主 18080）
- **容器时区为 UTC**：任何时间相关脚本必须 `TZ=Asia/Shanghai`
- **job 模式（2026-12-27 升级）**：10 个 Java freestyle job 统一一行调用 `bash /var/jenkins_home/deploy/build-and-deploy-java.sh <nodePort> [replicas]`（构建+三层拆包+推送+调用 `deploy-java.sh`）；6 个前端 job 调用 `deploy-web.sh`；**job 名 = 服务名 = namespace 名**，复制 job 改名即适配。参数改 `/home/docker/jenkins/data/deploy/` 及 `Dockerfile`（立即生效，无需重启 Jenkins）。
- **现行 Java 构建/部署参数（2026-12-27 起）**：持久化 `mvnd 1.0.6`（`/home/docker/jenkins/data/tools/mvnd`，`dontKillMe` 保活）；`sk-base-jre:8` 已彻底移除 SkyWalking（384MB）并默认加 JDK 8 启动加速参数（`-XX:TieredStopAtLevel=1 -noverify -Djava.security.egd=file:/dev/./urandom`）；镜像三层拆分（`dependencies`/`snapshot-dependencies`/`application`）+ `JarLauncher` 解压运行；测试环境默认 **1 副本**（`maxSurge 100% / maxUnavailable 0` 零停机，如需多副本传第 2 参数或设 `REPLICAS`），软亲和优先 `k3s-master`（8 核 113），仅多副本时挂 `podAntiAffinity`；Java `limits.cpu` 4 核、`requests 200m/1Gi`、`limits.memory 3Gi`、就绪探针 `5s/1s`（`failureThreshold 10`）。`his-management` 实测全流程 **74.2s→37.4s**、部署 **41s→15s**、JVM 启动 **28.2~35.7s→10.5s**。详见 `D--work-yunweiqu\memory\Jenkins发版模板单一来源.md`。
- **回滚备份（2026-12-27）**：`/home/jenkins-config-backup-20261227-091045/`（含 `Dockerfile`、`deploy-java.sh`、`kdeploy`、10 job `config.xml`、`skywalking-ns.yaml`）；基础镜像 `172.16.1.113:5000/sk-base-jre:8-bak-20261227`。
- 发版 job 清单（2026-12-23 最新 16 个请以 `D:\work\sk\.qoder\rules\jenkins-deploy.md` 为准）：历史列表中的 `pharmacist-management`（已并入 `doctor-management`）与 `tcm-management`（`sk-tcm` 已移出 `sk` 工作区）为遗留项，勿再当作现行活跃模块
- 改 job config.xml 必须先停 Jenkins 再改再启（防内存回写）；改前备份到 `/home/jenkins-config-backup-*/`
- 统一脚本（113 宿主机 /usr/local/bin/）：`deploy-svc.sh`（**已退役**，被 `deploy-java.sh` 取代，仅保留未删）、`kdeploy`（企微通知+rollout 等待+健康检查；副本保底 1、通知带超时、滚动超时判失败、末尾 `dontKillMe` 异步 `flock -n` 执行 `docker image prune -f --filter "until=24h"`；原地 `cat >` 覆盖防 Docker 单文件 bind-mount inode 失配）、`kscale`/`kwatch`（副本变更、异常事件企微通知）

## Jenkins（47 产线，宿主机 java 进程，独立于 113 那套）

- UI **http://47.109.89.66:12180**（/opt/jenkins/jenkins.war）；JENKINS_HOME=/var/lib/jenkins；构建日志 `/var/lib/jenkins/jobs/<job>/builds/<n>/log`；job 名 = 服务名
- **47 发版流（2026-12-27 升级）**：3 个 Java job（`admin`/`core`/`xw`）已切 `jdk17` 单遍 `clean package`（消除了重复构建与 `rm -rf .m2/com/sk`），`<postbuilders>` 加 `set -euo pipefail` 防假绿并在 `rsync` 前归档旧 jar 到 `releases/` + `previous.jar` 软链；部署脚本统一收口至 `/data/app/deploy-common.sh` + `/data/app/.deploy.env`（600），包含 `9>&-` 防锁继承、Nginx `down` + Nacos 主动 `enabled=false` 下线、`.pid` 定位优雅停、1s 探活、失败同打主日志。已新增参数化回滚 Job **`rollback-java`**（已装 `uno-choice 2.8.9` 实现 `SERVICE` → `JAR_FILE` 实时联动下拉与关键字过滤，无多余 `ACTION` 参数、点构建即调用 `/data/app/rollback-java.sh <svc> rollback <jar>` 执行零停机滚动回滚，强制 `jenkins` 用户、防路径穿越、回滚前自动备份 `pre-rollback-*.jar` + sha256 校验；脚本仍保留 `list` 子命令供命令行用）。`admin-web`/`xw-app` 已切零白屏发布（增量 rsync → 原子 `mv index.html` → 清理旧资源）；Nginx `proxy.conf` 已收紧 `proxy_next_upstream`（`http_502/503/504`）且 3 个 upstream 补 `keepalive 32;`；备用 `mvnd 1.0.6` 已装至 `/var/lib/jenkins/tools/mvnd`。`/etc/systemd/system/jenkins.service` 已补 **`KillMode=process`**（修复 2026-12-27 重启 Jenkins 误杀业务进程 502 事故，备份 `.bak-20261227`）。备份：`/data/app/deploy-backup-20261227-095017/` 与 `/data/app/deploy-backup-20261227-part2/`。详见 `D--work-yunweiqu\memory\deploy-script-lock-bug.md`
- 部署锁 `/tmp/sk-nginx-deploy.lock` 全服务共用，注意启动 java 必须带 `9>&-`
- 47 应用 java 进程以 jenkins 用户跑（sentinel/nacos 客户端日志落 /var/lib/jenkins/logs/）；**`$WEBHOOK_URL` 按用户要求保持未动**（len 90，末尾 `24570de2`）

## 备份体系（113 拉取，2026-11 建设）

- 113 上脚本把 47 的 /data 备份到 `113:/data/bak/47.109.89.66/`；111 备份到 `113:/data/172.16.1.111/`；脚本本体在 113 `/data/bak/`
- 备份内容约定：`/data/all_file`、`/data/www`（后排除）、nginx.conf、MySQL（每库只保留/同步最新一份）、47 加 `/data/minio`
- 定时：111 和 47 备份 2、8、13、19、23 点整点执行；113 拉取定时错开在下一个整点
- 企业微信通知（开始/结束/进度），webhook：`https://qyapi.weixin.qq.com/cgi-bin/webhook/send?key=817f0b90-2ac1-4343-b803-85889c097eda`
- 防呆：备份量比上次突降超 10% 即发告警并中止；113 上的备份数据**永不删除**；47 上只允许 copy 禁止删除

## 新建服务检查清单

1. 复制任一 management job（如 xw-management）→ 改 job 名（=服务名）→ 改 git 仓库地址 → 选新 nodePort（30801-30811、30901-30906 已占用）并改调用行 `deploy-java.sh`/`deploy-web.sh` 后面的端口
2. 项目 `spring.application.name` = 服务名；logback 路径必须是 `/data/app/<服务名>/logs`（别复制 ignore 的配置，见 logback-ignore-bug 卡）
3. 发版 → 验证：宿主机 `/home/app/xxx-management/logs/` 有文件、ES 出现 `sk-xxx-management-<类型>-*` 索引

## 已知噪音（无需处理）

- Jenkins 启动日志 `Failed to load: Maven Integration plugin`（历史问题，job 全是 Shell 构建不受影响）
- Filebeat 日志 `Failed to watch *v1.Node`（SA 无 RBAC，177 天老毛病，不影响采集）
- 113 clinic-management/pay-management 每日索引文档数完全相同（历史 registry 丢失导致的全量重读假象，已修持久化）

## 排查速查

```bash
export KUBECONFIG=/etc/rancher/k3s/k3s.yaml
kubectl get pods -A | grep <服务名>; kubectl -n <服务名> logs deploy/<服务名> --tail=100
ls -la /home/app/<服务名>/logs/                       # 目录冻结时间即应用停止写文件日志的时间
lsof +D /data/app/ignore/logs                        # 47 查谁在写 ignore（logback 写错路径）
kubectl -n logging exec elasticsearch-0 -- curl -s -u elastic:<密码> "http://localhost:9200/_cat/indices/sk-<服务名>-*?v"
docker logs jenkins --tail 50                        # 113
tail -30 /var/lib/jenkins/jobs/<job>/builds/<n>/log # 47 Jenkins 构建日志
lsof /tmp/sk-nginx-deploy.lock                       # 47 发版卡住先查：java 持锁 = 锁继承 bug
ssh -i D:\\work\\47.109.89.66_id_ed25519 -p 2288 root@47.109.89.66 "..."   # 47 产线
```
