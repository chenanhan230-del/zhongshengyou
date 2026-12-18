# 众生游 MOD · ZhongShengMod / The Lives Mod — v0.1.7-alpha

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
| **AI 对话** | 任何 **OpenAI 兼容**端点都能接：本地 llama.cpp / Ollama / vLLM，或云端服务。默认 `http://127.0.0.1:8081/v1`，默认模型 `qwen4-35b-a3b`。**默认 API Key 为空字符串**，首次使用请自行在游戏内配置面板填写。 |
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
adb push dist/ZhongShengWorldEvents.dll /data/local/tmp/zs_world_events.dll
adb push scripts/patch.js        /data/adb/zhongsheng/patch.js
adb push scripts/launch.sh       /data/adb/zhongsheng/launch.sh
su -c "sh /data/adb/zhongsheng/launch.sh"
```

- 运行日志：`/data/local/tmp/zs_alpha.log`
- 设备侧启动日志：`/data/adb/zhongsheng/last.log`
- 想换注入器路径，改 `launch.sh` 里的 `INJ=` 一行即可。

### 本地 Qwen 与无线连接

在 GM → AI 设置选择「一键切换本地 Qwen4-35B-A3B」。已有自定义配置保留到手动切换为止，切换时会覆盖当前端点并清空密钥，请自行保管旧配置。预设使用 30 秒超时，服务端自行加载 128K 上下文。客户端识别唯一的同系列量化后缀。回复长度仍按对话类型限制。

- USB 模式使用 `adb reverse tcp:8081 tcp:8081`。每次请求前最多探测回环端点 800 ms，失败后尝试电脑局域网地址。未配置局域网地址时只使用 USB。
- Wi-Fi 模式需要手机能访问电脑的私网 IPv4。填写电脑 IP 或带端口和路径的完整 URL，点「测试本地模型连通」查看路由与耗时。配置文件 `ai_config.json` 中的 `localMode`、`LocalUsbUrl`、`LocalLanUrl` 对应本地模式和两条路由。无线传输使用明文 HTTP，仅在可信网络使用。
- 在 Windows 上运行 `./scripts/check-local-llm-lan.ps1` 查看地址、监听范围和专用网络规则示例。若模型只监听回环，可在可信家庭网络运行 `./scripts/check-local-llm-lan.ps1 -LocalAddress <电脑IPv4> -RelayPhone <手机IPv4>`。需要 Python 3，仅转发这台手机的模型列表与对话请求，关闭进程后停止。电脑和模型服务必须保持运行。IP 变化时请更新配置。

### 世界事件引擎

将 `dist/ZhongShengWorldEvents.dll` 推送至 `/data/local/tmp/zs_world_events.dll`，更新主插件和加载脚本，冷启动读档。启动器若从其他目录复制旧主插件，请同时更新它的来源文件。独立事件 DLL 缺失时主插件继续工作。

首次启动在游戏持久化目录 `files/ModEvents` 生成 `city.json`，提供十条原创规则。每 5 秒检查文件时间和大小，也可用 GM → 世界事件引擎调试手动重载、翻页或模拟。建议先备份，模拟会写入本局关系与情绪，不推进自然事件的冷却或解锁链。场内须有足够清醒且日程允许的 NPC。

规则包采用 UTF-8，根对象包含整数 `schemaVersion` 1 和 `events` 数组。每包最多 128 KiB，总计最多 48 包、256 条。重复 ID、越界参数、未知字段或无效链会保留上次成功载入的整组规则。正在演出的事件沿用开始时的版本。

- `id` 以英文字母开头，可用字母、数字、下划线、点、短横线，最长 40 字符。优先级 `priority` 为 −100 到 100，同级按 ID 排序。`cooldown` 为每个人生独立的游戏分钟数，范围 1–10080。
- `conditions` 支持区域 `area`（school、neighborhood、any）、`sceneIds` 整数数组、双方 `minAge/maxAge` 和 `window`（BeforeSchool、Recess、AfterSchool、RestDay、Free）。区域依据本地化名称与主角住宅识别，精确选址请用 ID。
- 关系条件按第一位说话者对第二位计算。可填 `minFriendship/maxFriendship`、`minHeart/maxHeart`、`minHostility/maxHostility` 以及布尔 `crush`。`rival` 表示第一位与主角是情敌。`moodlet` 取有效印记来源或类型，`skill` 为技能名或键，`stars` 为最低星级。
- `outcomes.lines` 为双方交替说出的 2–6 句话，每句最多 42 字。`friendship`、`heart`、`hostility` 向双方结算，心动仍受原有资格限制。`moodlet` 是印记内容，`mood` 为修正量，`minutes` 为持续时间。A 的 `outcomes.unlock` 写 B 的 ID，B 的 `conditions.requires` 写 A 的 ID，完成 A 后本人生解锁 B。
- 公开送礼、信物和敌对行动由主插件发出通知，附近至多两名清醒目击者离线回应。NPC 自主事件使用规则包，附近玩家可以围观、解围或搭话。短期印记随社交存档保存，后续聊天可读取。事件演出本身不消耗模型请求。


### 放学后，校门口等你

在课间或放学后靠近有空的同学，有机会接到黑板报邀请。选画猫需要绘画两星，也可以写故事或婉拒。手机 → 待办约定显示地点与时间。约定开放 35 个游戏分钟，进入约定的校门场景就能见面。如果同学临时有事，会发消息改期。让对方白等会影响信任，对方可能找另一位同学合作。次日会收到后续消息。

- 一次只追踪一条分支故事和一项当前约定。记录随人生和槽位隔离。近期经历保留 14 个游戏日，近期与长期记录分别最多保留 192、768 条，满后分批淘汰旧记录。
- 玩家印记借用原生状态栏，点按查看描述与心情倾向。倒计时按游戏分钟计算，读档重建显示。升级前备份存档和伴生文件，社交记录写入第 4 版后，退回旧插件需同步恢复升级前的备份。
- GM → 记忆与事件链调试可以触发故事、快进单个约定、模拟爽约、查看三层记忆和生成微剧情。操作会写入当前人生，建议用单独的测试槽。快进不改变游戏时钟。
- 自动涌现默认使用离线规则。点选“自动涌现”切到本地优先，或手动请求生成。只使用已有本地连接，模型不可用或输出不合规时回退离线。生成时会把游戏内的关系、性格和经历发送到配置的本地端点。生成文件在 `files/ModEvents/emergent`，当前人生直接运行校验后的副本，其他人生不自动导入。

#### 编写分支故事

参考首次载入生成的 `files/ModEvents/chains/gate.json` 和 `pencil.json`。每个 UTF-8 文件一篇，至多 32 KiB，最多 64 篇。编辑后可用 GM 热重载，进行中的故事继续使用开场时的剧本。

- 顶层填写 `version` 1、唯一 `id`、`title`、`trigger`、`cast`、`steps`。日常用 `daily`，角色顺序为 `initiator`（同伴）、`partner`（玩家）。校园用 `school`，另加 `rival`（替补）。临时生成用 `emergent`。
- 入口为第一个节点。每个节点写 `stepId` 和 `line`。共 2–16 个节点，生成链限 2–3 个。所有节点必须从入口可达，禁止环路。
- 选择节点提供 1–3 个 `choices`，每项写 `label`、`nextStepId`。可选检定为 `skill` 配 `stars`、`minFriendship`、`minWarmth`、`minHeart`、`memory`。至少留一个无条件选项。
- 校园约定节点写 `promise` 为 `gate`，用 `kept` 和 `missed` 指向履约与失约分支。
- 结局节点写 `result` 作为记忆标签，`note` 支持 `{player}`、`{npc}` 和 `{rival}`。整数效果为 `mood`（−15 至 15）、`friendship`（−20 至 20，单位 0.01）、`heart`（−8 至 8）和 `trust`（−3 至 3）。心动沿用年龄和身份限制。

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

`src/ZhongShengMod.cs` 、`src/ZhongShengFurniture.cs` 与 `src/ZhongShengWorldEvents.cs` 各自编译为同名 DLL。构建使用游戏自带的 Mono / Unity 程序集，家具 DLL 还需引用 `UnityEngine.AudioModule.dll`。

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
- **AI dialogue** — works with any **OpenAI-compatible** endpoint: local llama.cpp / Ollama / vLLM, or a cloud service. Default base `http://127.0.0.1:8081/v1`, default model `qwen4-35b-a3b`. The **default API key is an empty string** — set your own in the in-game settings panel on first use.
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
adb push dist/ZhongShengWorldEvents.dll /data/local/tmp/zs_world_events.dll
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

`src/ZhongShengMod.cs` is complete, compilable source (Mono / Unity, referencing the game assemblies plus `LitJson` and `UnityEngine`). Compile it against your own game assemblies to produce `ZhongShengMod.dll`; the optional furniture and world event extensions build independently. The event plugin creates a starter pack of ten rules under `files/ModEvents`. The local AI preset probes USB first, then the configured private LAN endpoint.

### License

MIT — see [LICENSE](LICENSE).
