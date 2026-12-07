# 众生游 MOD · ZhongShengMod / The Lives Mod — v0.1.2-alpha

> 纯原创玩法扩展，以托管 DLL 形式在玩家**自有的合法本地环境**（游戏 v1.1.26）中加载。
> An original gameplay extension loaded as a managed DLL into the player's **own legally obtained local copy** of the game (v1.1.26).

---

## 中文

### 这是什么

《众生游》的玩法扩展 MOD。发布物只有：一份纯原创 C# 源码、一份从该源码编译出的托管 DLL、两个加载脚本。它不修改、不替换、也不分发任何游戏本体文件。

### 功能

| 功能 | 说明 |
| --- | --- |
| **120 FPS 解锁** | 关闭 vSync 并锁定 120 帧；同时按调用点特征定向旁路系统动态帧率休眠（MIUI `libmigui` 的 `doDynamicFps`），避免系统把帧率压回 60。校验失败即放弃，不动系统库。 |
| **原生云朵社交** | 对话选项环绕主角，NPC 资料显示在左上角。NPC 可互相走近聊天，也会在主角空闲时搭话。接下 NPC 主动发出的邀请即可开始聊，自动赠礼关闭。 |
| **AI 对话** | 任何 **OpenAI 兼容**端点都能接：本地 llama.cpp / Ollama / vLLM，或云端服务。默认 `http://127.0.0.1:8081/v1`，默认模型 `qwen4-35b`。**默认 API Key 为空字符串**，首次使用请自行在游戏内配置面板填写。 |
| **跨场景同行与邀约** | 可跨场景同行，陪坐只找同层近处的空座，读书、玩耍、看电视和用餐会同步表现。 |
| **随身手机** | 满 8 岁或带有通讯电子物品时解锁。竖版手机可查看联系人状态与位置、收发邀约、请亲友过来或选已解锁的公共场所。电脑菜单中有同尺寸的邀约格。 |
| **多存档管理** | 多槽位暂存、读取、删除与清理，不影响原生存档格式。 |

### 安装（需要自己的合法游戏环境）

```sh
adb push dist/ZhongShengMod.dll   /data/local/tmp/zs_mod_cs.dll
adb push scripts/patch.js        /data/adb/zhongsheng/patch.js
adb push scripts/launch.sh       /data/adb/zhongsheng/launch.sh
su -c "sh /data/adb/zhongsheng/launch.sh"
```

- 运行日志：`/data/local/tmp/zs_alpha.log`
- 设备侧启动日志：`/data/adb/zhongsheng/last.log`
- 想换注入器路径，改 `launch.sh` 里的 `INJ=` 一行即可。

### 完整性校验

```sh
sha256sum -c SHA256SUMS.txt
```

### 这个仓库不包含什么

- ✗ 游戏本体与官方二进制文件（游戏主程序集、安装包与原生库，一律不分发）
- ✗ 游戏美术、音频、配置表等任何资源
- ✗ 反编译源码与开发过程草稿（反编译目录、备份目录、存档目录、临时目录、计划草稿）
- ✗ 任何在线验证沙箱、安全检测屏蔽或联网校验跳过的代码与工具

两个脚本只做两件事：把 MOD 加载进 Mono 运行时，以及解锁帧率。进游戏之后的玩法、帧率与交互钩子才是 MOD 本体。

### 从源码构建

`src/ZhongShengMod.cs` 是完整可编译源码（Mono / Unity，引用游戏程序集与 `LitJson`、`UnityEngine`）。用你自己的游戏程序集作为引用编译出 `ZhongShengMod.dll` 即可；编译产物不入库，只以 `dist/` 里的单一 DLL 发布。

### 许可

MIT，见 [LICENSE](LICENSE)。

---

## English

### What this is

A gameplay extension for **The Lives** (众生游). The release contains exactly: one original C# source file, one managed DLL compiled from it, and two loader scripts. No game files are modified, replaced, or redistributed.

### Features

- **120 FPS unlock** — vSync off, frame cap at 120, plus a call-site-verified bypass of the system's dynamic frame-rate sleep (MIUI `doDynamicFps` in `libmigui`) so the OS does not throttle back to 60. If the signature check fails, it backs off and leaves the system library untouched.
- **Native cloud social layer** — idle NPCs chat with each other or approach an idle player. Accepting their offer starts a conversation. Automatic gifts are disabled.
- **AI dialogue** — works with any **OpenAI-compatible** endpoint: local llama.cpp / Ollama / vLLM, or a cloud service. Default base `http://127.0.0.1:8081/v1`, default model `qwen4-35b`. The **default API key is an empty string** — set your own in the in-game settings panel on first use.
- **Cross-scene companionship & invitations** — talk and sit together nearby, with mirroring for reading, play, watching TV, or meals.
- **Handset** — unlocks at age 8 or with a matching electronic item. Browse contacts, invite visitors, or accept invitations to public places. Computer furniture offers another entry point.
- **Multi-slot save management** — save, load, delete and prune scratch slots without touching the vanilla save format.

### Install (bring your own legitimate game copy)

```sh
adb push dist/ZhongShengMod.dll   /data/local/tmp/zs_mod_cs.dll
adb push scripts/patch.js        /data/adb/zhongsheng/patch.js
adb push scripts/launch.sh       /data/adb/zhongsheng/launch.sh
su -c "sh /data/adb/zhongsheng/launch.sh"
```

- Runtime log: `/data/local/tmp/zs_alpha.log`
- Device launch log: `/data/adb/zhongsheng/last.log`
- Point `INJ=` in `launch.sh` at your own injector if the path differs.

### Verify

```sh
sha256sum -c SHA256SUMS.txt
```

### What this repository does NOT contain

- ✗ Official game binaries (main game assemblies, package formats, native libraries)
- ✗ Any game art, audio or configuration assets
- ✗ Decompiled sources or development scratch (decompiled trees, local copies, saves, temp, plans)
- ✗ Any tooling that skips online validation, suppresses security checks, or fakes network responses

The two scripts do exactly two things: load the mod into the Mono runtime and unlock the frame rate. Everything else — gameplay, frame pacing, interaction hooks — is the mod itself, and only activates after you are in the game.

### Build from source

`src/ZhongShengMod.cs` is complete, compilable source (Mono / Unity, referencing the game assemblies plus `LitJson` and `UnityEngine`). Compile it against your own game assemblies to produce `ZhongShengMod.dll`; build output is not versioned — only the single DLL under `dist/` is published.

### License

MIT — see [LICENSE](LICENSE).
