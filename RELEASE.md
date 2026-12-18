# 发布流程 / Release Runbook

面向维护者的标准流程：**改源码 → 重编 → 生成校验清单 → 打 tag → 发 Release**。每一步都给可直接复制的命令，跳过任何一步都会让 `SHA256SUMS.txt` 与产物对不上。

## 0. 前置条件

| 项 | 要求 |
|---|---|
| 环境 | Windows + .NET Framework 4.x 编译器（`csc.exe`）或 Mono `mcs`；Git；可选 `gh` CLI |
| 分支 | 从最新 `main` 拉出 `release/<version>`，不要在脏工作区上直接发布 |
| 权限 | 对 `dist/`、`SHA256SUMS.txt`、`.github/workflows/` 的改动需 CODEOWNERS 中的维护者 review |
| 门禁 | CI `repo-guard` 必须绿（体积 / 类型 / 受限模式 / 校验清单四项） |

```bash
git switch main && git pull --ff-only
git switch -c release/v0.1.1
```

## 1. 改源码

1. 编辑要更新的插件源码（`src/ZhongShengMod.cs` 或 `src/ZhongShengFurniture.cs`）。
2. 发布新版本时，同步源码内的版本常量、`README.md` 顶部标题及本文末尾的版本表。
3. 只做玩法 / 帧率 / 交互层改动。任何与在线身份校验、安全检测、联网鉴权相关的东西都不属于本仓库（见 `CONTRIBUTING.md`）。

## 2. 重编

```bash
# 输出目录按 <build-id> 隔离，避免旧产物混入
BUILD=out/alpha-$(date +%Y%m%d)
mkdir -p "$BUILD"

# .NET Framework 编译器（路径按本机安装调整）
csc.exe /target:library /out:"$BUILD/ZhongShengMod.dll" src/ZhongShengMod.cs
# 家具插件单独编译，加入本地的游戏及 Unity 程序集引用，包含 UnityEngine.AudioModule.dll
csc.exe /target:library /out:"$BUILD/ZhongShengFurniture.dll" src/ZhongShengFurniture.cs
csc.exe /target:library /out:"$BUILD/ZhongShengWorldEvents.dll" src/ZhongShengWorldEvents.cs
```

编译后立刻做一次冒烟验证：把 DLL 推到设备、跑加载脚本、确认 `Loader.Init` 与 Hook 安装成功（详见仓库外部的测试清单）。

**记录构建信息**，写进 Release 正文：编译器版本、构建时间、源提交 SHA。

## 3. 更新发布物

```bash
# 只复制本次重编的插件
cp "$BUILD/ZhongShengMod.dll" dist/ZhongShengMod.dll
cp "$BUILD/ZhongShengFurniture.dll" dist/ZhongShengFurniture.dll
cp "$BUILD/ZhongShengWorldEvents.dll" dist/ZhongShengWorldEvents.dll
# 加载脚本有改动时同步
cp <新脚本> scripts/patch.js
cp <新脚本> scripts/launch.sh
```

## 4. 生成 SHA256SUMS.txt

校验清单覆盖三份 DLL、三份脚本和三份源码。每行格式为 `<hash>  <path>`，中间留两个空格。

```bash
cd release-github-alpha   # 仓库根
sha256sum dist/ZhongShengMod.dll dist/ZhongShengFurniture.dll dist/ZhongShengWorldEvents.dll scripts/patch.js scripts/launch.sh scripts/check-local-llm-lan.ps1 src/ZhongShengMod.cs src/ZhongShengFurniture.cs src/ZhongShengWorldEvents.cs > SHA256SUMS.txt
```

写完后运行自校验，确认九项全部通过。

```bash
sha256sum -c SHA256SUMS.txt
```

## 5. 提交并推送

```bash
git add -A ':!out' ':!tmp'
git commit -m "release: v0.1.1 — <一句话>"
git push -u origin release/v0.1.1
```

开 PR 合入 `main`，等 `repo-guard` 绿 + CODEOWNERS review 通过再合并。

## 6. 打 tag

tag 必须是 **annotated**，且打在合入后的 `main` 提交上：

```bash
git switch main && git pull --ff-only
git tag -a v0.1.1 -m "v0.1.1 — <一句话>"
git push origin v0.1.1
```

## 7. 发 Release

### 方式 A：gh CLI

```bash
gh release create v0.1.1 \
  --title "v0.1.1 — <标题>" \
  --notes-file notes/v0.1.1.md \
  --verify-tag \
  dist/ZhongShengMod.dll#ZhongShengMod-v0.1.1.dll
```

### 方式 B：REST API

```bash
curl -X POST https://api.github.com/repos/<owner>/<repo>/releases \
  -H "Authorization: Bearer $TOKEN" \
  -H "Accept: application/vnd.github+json" \
  -d '{"tag_name":"v0.1.1","name":"v0.1.1 — <标题>","body":"<正文>","draft":false,"prerelease":false}'
```

### 方式 C：网页

Releases → Draft a new release → 选 tag `v0.1.1` → 填标题/正文 → 上传 `dist/ZhongShengMod.dll` → Publish release。

正文模板：

```markdown
## 变更 / Changes
- …

## 校验 / Verification
```
<粘贴本次 SHA256SUMS.txt 内容>
```

## 构建信息 / Build
- 编译器: <version>
- 源提交: <sha>
- 构建时间: <timestamp>
```

## 8. 发布后验证

1. Release 页面能下载 DLL，且与本地 `dist/ZhongShengMod.dll` 的 sha256 一致：
   ```bash
   sha256sum dist/ZhongShengMod.dll
   ```
2. tag 指向的提交与 `main` 一致：`git rev-parse v0.1.1^{commit}`。
3. CI 在 tag 对应的提交上为 success。

## 9. 回滚

- **发错了版本**：Release 页面 Edit → 勾 `Set as a pre-release`（保留下载链接但降级），或 Delete 后重发。
- **产物有问题**：`git revert` 对应提交 → 重新走第 2–7 步，发补丁版本（如 v0.1.2），不要移动已发布的 tag。
- **误把不该进仓库的文件提交了**：立刻 revert 并删除 Release 资产；若已推送到远端历史，按 GitHub 支持流程申请清理缓存。

## 版本记录 / Changelog

| 版本 | 日期 | 要点 |
|---|---|---|
| v0.1.0-alpha | 2026-12-06 | 首个 Alpha：120FPS 解锁、原生云朵社交、OpenAI 兼容 AI 对话、跨场景同行与邀约、多存档管理 |
| v0.1.1-alpha | 2026-12-07 | 同层陪坐与动作同步、双通道主动聊天、手机与电脑远程邀约 |
| v0.1.2-alpha | 2026-12-07 | 环绕主角的社交云朵、手绘档案卡及手机、可选公共邀约地点、对齐原生电脑邀约格 |
| v0.1.3-alpha | 2026-12-08 | 核对赠礼到账与槽位喜好记忆、NPC 日程仲裁、手机课表与返程窗口、卡农围观驻足 |
| v0.1.4-alpha | 2026-12-09 | 双向第一印象、四阶雷达、友善与心动双轴、NPC 八卦及图谱调试 |
| v0.1.5-alpha | 2026-12-10 | 众生市地名、情绪印记、约会与信物、情敌与撮合、世界事件目击反应 |
| v0.1.6-alpha | 2026-12-10 | 本地 Qwen 双路由、独立 JSON 事件插件、公开互动目击与 NPC 自主演出 |
| v0.1.7-alpha | 2026-12-18 | 三层人物记忆、原生状态栏、跨日约定、校园与互助分支故事、可选本地生成 |
