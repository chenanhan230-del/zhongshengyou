# 众生游 MOD · ZhongShengMod / The Lives Mod — v0.1.5-alpha

> 纯原创玩法扩展，以托管 DLL 形式在玩家**自有的合法本地环境**（游戏 v1.1.26）中加载。
> An original gameplay extension loaded as a managed DLL into the player's **own legally obtained local copy** of the game (v1.1.26).

---

## 中文

**[自愿赞助开发（微信支付）](SUPPORT.md)**

### 这是什么

《众生游》的玩法扩展 MOD。仓库提供各插件的原创 C# 源码、托管 DLL 和加载脚本。

### 功能

| 功能 | 说明 |
| --- | --- |
| **120 FPS 解锁** | 关闭 vSync 并锁定 120 帧；同时按调用点特征定向旁路系统动态帧率休眠（MIUI `libmigui` 的 `doDynamicFps`），避免系统把帧率压回 60。校验失败即放弃，不动系统库。 |
| **原生云朵社交** | 对话选项环绕主角，NPC 资料显示在左上角。NPC 可互相走近聊天，也会在主角空闲时搭话。接下 NPC 主动发出的邀请即可开始聊，自动赠礼关闭。 |
| **AI 对话** | 任何 **OpenAI 兼容**端点都能接：本地 llama.cpp / Ollama / vLLM，或云端服务。默认 `http://127.0.0.1:8081/v1`，默认模型 `qwen4-35b`。**默认 API Key 为空字符串**，首次使用请自行在游戏内配置面板填写。 |
| **跨场景同行与邀约** | 可跨场景同行，陪坐只找同层近处的空座，读书、玩耍、看电视和用餐会同步表现。 |
| **赠礼与喜好记忆** | 用原版选物框送礼，双方背包到账后才结算。同日连送的增益递减，已发现的礼物喜好显示在 NPC 档案，并随槽位保存。 |
| **好恶与心动图谱** | 角色按面板特征形成各自的直觉和喜恶。随着熟悉，档案逐步显示理想型线索与性情。朋友可打听真实生成的暗恋或反感，GM 有图谱透视、阶数切换和 AI 画像预览。 |
| **约会与恋人关系** | 双方满 12 岁且符合关系门槛时，可在众生市已解锁的公共景点约会。两次约会后，友情与双向心动达标即可送出信物，纪念日随槽位保存。听到暗恋八卦后，可按自己的关系选择较劲或撮合。 |
| **情绪印记与目击事件** | 迟到、晚归、低卫生及才艺表现会引起附近 NPC 的反应。情绪印记按游戏时间过期，并影响后续社交判断和对话。GM 提供约会、信物、情敌及事件测试入口。 |
| **日程与空闲窗口** | 手机联系人显示课间、放学、休息日或下课时间，邀约预留返程。上课、工作、睡眠和用餐优先于同行、做客、围观和闲聊。 |
| **随身手机** | 满 8 岁或带有通讯电子物品时解锁。竖版手机可查看联系人状态与位置、收发邀约、请亲友过来或选已解锁的公共场所。电脑菜单中有同尺寸的邀约格。 |
| **多存档管理** | 多槽位暂存、读取、删除与清理，不影响原生存档格式。 |
| **钢琴家具扩展** | 独立家具插件。可多指合奏、按音乐等级自动演奏，或导入本地简谱和 MIDI。《卡农》吸引附近空闲角色驻足至曲终或 20 秒，硬日程可提前接管。 |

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

### 钢琴扩展

使用本仓库新版加载脚本时，将家具 DLL 推到下面的位置，再冷启动游戏。

```sh
adb push dist/ZhongShengFurniture.dll /data/local/tmp/zs_furniture_cs.dll
```

在钢琴的原版动作菜单选「弹奏钢琴」。自由弹奏可在三组八度间切换。曲库每档收录两段经典主题，伴奏与音色由插件生成。自动演奏按角色音乐星级开放。手弹卡农时，可按 `F# E D C# B A B C#` 或 `D A B F# G D G A` 的顺序弹，同一音名可用任意八度。

将 `.txt` 或 `.mid` 放进游戏的 `files/ModMusic/`，然后在曲库点「重扫曲谱」。下面是一份 UTF-8 编码的两手练习简谱。

```text
title=二重奏练习
bpm=96
key=D
level=1
R: 1 2 3:2 | 3+5 2 1:2
L: 1+5:4 | 4+6:2 1+5:2
```

`R:` 和 `L:` 分别是右手和左手，独立计时。冒号后的数字是拍数，`+` 连接和弦，`0` 休止。`#4` 和 `b3` 表示升降音，撇号与逗号分别升降八度，也可直接写 `C#4`。MIDI 支持 SMF 0、1、2 及速度变化和延音踏板，旋律通道用同一钢琴音色，超出三组八度的音按八度折回。[MIDI Association 标准](https://midi.org/standard-midi-files)

家具源码单独编译，只引用玩家本地的游戏和 Unity 程序集。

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

`src/ZhongShengMod.cs` 与 `src/ZhongShengFurniture.cs` 各自编译为同名 DLL。构建使用游戏自带的 Mono / Unity 程序集，家具 DLL 还需引用 `UnityEngine.AudioModule.dll`。

### 许可

MIT，见 [LICENSE](LICENSE)。

---

## English

**[Support development (optional, WeChat Pay)](SUPPORT.md#english)**

### What this is

A gameplay extension for **The Lives** (众生游). The release includes the original C# sources, two managed plug-ins and their loader scripts.

### Features

- **120 FPS unlock** — vSync off, frame cap at 120, plus a call-site-verified bypass of the system's dynamic frame-rate sleep (MIUI `doDynamicFps` in `libmigui`) so the OS does not throttle back to 60. If the signature check fails, it backs off and leaves the system library untouched.
- **Native cloud social layer** — idle NPCs chat with each other or approach an idle player. Accepting their offer starts a conversation. Automatic gifts are disabled.
- **AI dialogue** — works with any **OpenAI-compatible** endpoint: local llama.cpp / Ollama / vLLM, or a cloud service. Default base `http://127.0.0.1:8081/v1`, default model `qwen4-35b`. The **default API key is an empty string** — set your own in the in-game settings panel on first use.
- **Cross-scene companionship & invitations** — talk and sit together nearby, with mirroring for reading, play, watching TV, or meals.
- **Gift preferences and schedules** — confirmed transfers unlock a record in the NPC profile, and repeated gifts earn less favor on the same day. The phone shows school and free periods and reserves return time for invitations. Piano listeners yield to work, school, sleep, and meals.
- **Emergent affinity** — first impressions, friendship and crushes are directional and saved per life. Get to know someone to discover what they value, or ask a friend about relationships that have actually formed in Zhongsheng City.
- **Dates and keepsakes** — eligible characters aged 12 or older can meet at unlocked venues. Two completed dates and mutual fondness can unlock a keepsake confession. Relationships and anniversaries follow the save slot.
- **Moodlets and eyewitness reactions** — lateness, curfews, low hygiene and talent can leave temporary impressions that shape later dialogue.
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
