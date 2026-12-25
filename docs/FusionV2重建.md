# Fusion V2 独立工作树重建记录

## 范围与基线

本次按已确认的重建范围，以 Reborn 7.5.8.35 主体承接原版职业循环、移动和外部接口，保留自建雷达与已有修复。首轮重建只做静态检查，后续已获准在独立工作树编译、修复和执行离线回归。后续按测试发布授权推送独立分支并更新卫月测试通道。原工作树、源码 master、稳定版、已安装插件和用户实际配置不变。

| 用途 | 固定版本 |
| --- | --- |
| 原主线及备份父提交 | fcc4a21b69f42b338623a04c82bd423d1126e9a4 |
| archive/fusion-v1 | 6133d56511e3f6b9ecb58e15886168b752f07ccf |
| rebuild/fusion-v2 基底 | 12c1739e3c33bd25f737bfb4966cb24b09154a8e |
| awgil v7.5.8.29 | 116430bae442174c87baca1f5dbe968de7736170 |
| awgil #842 | f078ceb299fa9513e9fea13dd7e705fbdd81cbe6 |

备份包含 388 个已有文件的修改和 88 个新增项目文件，直接继承原提交及历史。两份受保护的用户制作记录随原工作树保留，独立工作树有同字节的未跟踪副本。临时目录、缓存与构建输出不进入备份。本次发布的源码和制品可从 rebuild/fusion-v2 分支获取。

[sync/fusion-v2.json](../sync/fusion-v2.json) 保存 V2 基线与 V1 模块和接口名称。同步历史、旧发布证明、[旧补丁清单](../sync/reborn.json)及 Tests 下原有项目来自 V1。旧验收数字不能用于 V2，旧测试已迁移到 V2 接口，历史行为覆盖范围和剩余失败见下文。

## 融合方式

- 保留 Reborn 的插件入口、世界状态、注册生成器、计划、移动控制、配置存储、界面和副本主体。程序集和 InternalName 沿用 BossMod，作者为 veyn&Sumomo。新项目入口是 BossMod/BossModReborn.csproj。使用基底的 RebornMaterial 7.5.8.28，另有仅供编译使用的 Roslyn 工具包。Reborn 的额外禁用 LINQ 分析器未纳入，旧职业和自建模块仍依赖 LINQ。后续编译使用已还原的依赖。
- 从备份中移植已适配该 awgil 版本的 63 份职业相关源码，以 JobModule 接到 IRotationModuleHost。保留 ref 目标、职业策略和手动目标优先级。未把第二套插件入口、旧计划管理器和旧 AI 一起复制进来。
- 预设按选择顺序组合，保留各自的临时策略引用。首个 NormalMovement 独占移动，None 明确停止。没有显式距离时两个 AutoDuty 模块均不提供贴圈得分，显式 OnHitbox 保留。实际退出预设才结束距离会话。旧 AI.SetPreset 延续 V1 空操作，外部切换使用 Presets 接口。VBM Default 骑士使用 Intervene = Delay。
- 寻路准备在本帧结束前完成。地图栅格化仍可在帧内并行，跨帧任务仅执行 Search。切换目标、控制来源、楼层和移动状态会使旧结果失效。这样缩小了实时实体被跨帧读到的范围，准备阶段对帧耗时的影响需在实际运行中测量。读条保护结合实时施法、动作排队、急迫避险和独立静止机制。
- 配置迁移保留原件及无法识别的节点。预设和计划按版本 8 在内存转换，识别失败或版本过新时保护源文件。实际用户文件未参与此次检查。首轮加载、回写、重启和回退仍须以副本验证。

## V1 补丁对照

序号对应旧清单 requiredPatches 的一至三十五项。表内记录移植或核对落点，未作行为等价验收。

| 序号 | 本轮处理与剩余风险 |
| --- | --- |
| 1、2、25、33 | 组合、停止、旧路径隔离、AutoDuty、配置门闩与 #842。77 个旧 IPC 名称均存在，已离线检查部分委托签名与卸载并发，实际跨插件时序仍需验证。 |
| 3、7、18、23、34 | 按 Reborn AllowExecute 的返回方向适配位移，保留 ForbidDashes、辅助职业、武僧、治疗、Kage 选目标及禁区穿越修复。保留新版副本主体，俾斯麦边界切换与托尔丹清理需回放。 |
| 4、5、6、19 | 视线、演员列表适配、多边形首次查询与空禁区过滤、绝对旋风时刻及 DD40 提前量。需验证跨层绘图、并发查询和实际窗口。 |
| 8、24、30 | 复核战车激光使用 TargetID、原标记者和来源清理，保留 A16 本地边界、暗之云追踪去重和 E02/E03/E04/E06 修正。不同编号的同一首领只保留一套注册。绘图中心、父组件更新和完整结算时序仍待回放。 |
| 9、15、21 | OID 与 IPC 禁用条件同时生效，分组相等及哈希均取 Id，成熟度用新版提示与中文资源。缓存和枚举生成走新版实现，需检查 UI 与恢复实例。 |
| 10、14、16、17、20、26、28 | 保留 Reborn 新版棋盘目录和组件，恢复双心分对、真实读条去重、黑色喷发修正后重算禁区。核对双来源击退、动态骑士引用。各棋盘站位、击退免疫、Adds、近距诱导与 Cleave 未逐场证明等价。 |
| 11、22、31 | 绝巴哈阶段条件、八连迟到实体和重复事件、分塔缺员、按 ActorID 清理、剧情死亡和旋风停步。新版保留自己的分配设置。首次编译回归后将旋风停步提前量从 0.65 秒改为 0.6 秒，CastFinishAt 已含 NPC 延迟。备份源码实际为 0.6 秒加 LastRTT，新版没有相同字段，未复刻动态网络补偿。两个时序不能视为等价。 |
| 12、13、27、29 | 保留新版青魔舞台、物品快照、场地分层和女王副本。已核对 Stage27 清空缓存及背包循环下标。回放兼容 ALGI、PALI，写出 PALI，联盟分组使用基底接口。小队联盟、舞台状态、同高分层及女王转场需要专项验证。 |
| 32、35 | 计划刷新保留 Targeting。移植职业策略名称、绝神兵接线局部让位和欧米茄连续放电处理，保留新版 Strict 未知分配通用避险。治疗圈精确选点、计划导入和组合机制仍需验证。 |

## 2026-12-24 本地编译和离线回归

本节取代旧入口 29 个编译错误及其后 5 组失败的验收记录。使用 .NET SDK 10.0.203、国服 Dalamud 15.0.3.9、FFXIVClientStructs 7.57.0.9618 及本机国服 sqpack。Release 主项目编译 0 错误、0 警告。五个测试项目输出目录中的 BossMod.dll 与主项目输出的 SHA-256 一致，详见 [验证记录](../sync/fusion-v2.json)。以上为发布前的本地版本 0.0.0.0，测试包的独立验收见下文。

| 入口 | 实测结果 | 覆盖重点 |
| --- | --- | --- |
| [FusionV2](../Tests/FusionV2/Program.cs) | 通过 | 预设组合和退出、读条保护、骑士调停保留给手动使用、配置迁移与写入保护 |
| [RotationMovementV2](../Tests/RotationMovementV2/Program.cs) | 1008 项断言，0 组失败 | 真实预设、移动和职业并行、IPC 注册与卸载、AutoDuty 48 项、跨帧评分及副本机制。包含 23 份已接入的历史用例文件 |
| SupportJobs | 331 项通过 | 辅助职业、动作注册与执行条件 |
| PolygonQueries | 默认 33959 项，距离优先 33963 项，均无失败 | 多边形、首次查询、并发读取及回收。两种顺序有重叠，不相加 |
| [RotationMovement](../Tests/RotationMovement/Program.cs) | 同一份 DLL 连跑两次，每次 2412 项检查，0 组失败，退出码 0 | 与 V2 专项入口共享部分用例，另含 IPC 委托、生命周期、窗口、计划和历史副本。两个入口的数字不能相加 |

### V1 五组副本回归

本次以 archive/fusion-v1 的 6133d565 为机制依据，适配 V2 事件和状态机。以下五组均已跑到末尾。先前被注册失败中断的遭遇战、量子战斗、极神龙和六个职业任务的检查也已执行。

| 回归组 | 已恢复的行为及验证 |
| --- | --- |
| VerifyDecemberUpstream | [A13SeasonedSeeqBandit](../BossMod/Modules/Stormblood/Alliance/A13SeasonedSeeqBandit/A13SeasonedSeeqBandit.cs) 按 CFC 281、NameID 6954、主 OID 0x2052 注册。验证突进读条、清理和最后一只增援退场。极神龙 CFC 278、NameID 5640、OID 0x1F5A 的平台攻击 9742 持续至对应动画，丢失动画时超时清理。 |
| Registrations | [A33DarkCrusader](../BossMod/Modules/Stormblood/Alliance/A33DarkCrusader/A33DarkCrusader.cs) 按 CFC 636、NameID 7950、主 OID 0x25E3 注册。V1 的动画参数一对应 V2 事件高 16 位。验证 2、3、4 人塔、重复创建、同位置独立消失与实体销毁。 |
| VerifyShinryu | [幻神龙](../BossMod/Modules/Dawntrail/Unreal/Un5Shinryu/Un5Shinryu.cs) 使用 CFC 1118、NameID 5640、OID 0x4DDE。九宫格沿用固定中心，跨阶段保留缺口。黑暗物质期间等待地板掉落或实际落地冲击读条才引导，落地冲击结算后解除。验证寻路栅格、下层切换和 Shatter 扩场。 |
| UltimateSafety | [泰坦](../BossMod/Modules/Stormblood/Ultimate/UWU/P3Geocrush.cs) 在 0x1E39 动画后等待 0.4 秒，用转身目标朝向与半径 14 米的圆求交。验证插值目标优先、普通朝向回退、读条校正、结束与超时清理。 |
| Uwu | [绝神兵](../BossMod/Modules/Stormblood/Ultimate/UWU/P2CrimsonCyclone.cs) 使用 CFC 539、NameID 2137、主 OID 0x2212。伊弗利特消失时开始收集 0x1E43，按火神柱死亡顺序预警四冲锋。验证提前引导、重复及乱序事件、觉醒十字、末冲清理和末阶段风眼。缺少火神柱记录时保留 Reborn 实际读条路径。 |

[团队副本和神龙测试](../Tests/RotationMovement/Reborn20261024Tests.cs)、[泰坦测试](../Tests/RotationMovement/Upstream20261105Tests.cs)、[伊弗利特测试](../Tests/RotationMovement/Upstream20261217Tests.cs) 使用本机构造的世界事件。未提供新的战斗回放。游戏同步沿用现有 PlayerMove 插值结构，只在本帧读取敌人转身目标，没有更改回放格式。离线断言验证了两种朝向输入，不能证明当前客户端的实际内存值与转身时机。缺少该快照的回放使用移动朝向。实机重点为泰坦转身、幻神龙掉层与觉醒四冲锋分支。

迁移时改用 V2 的 PlanManager、实际注册模块、分层边界、实体事件与回放操作。部分 V1 专属功能没有等价验证，例如旧窗口和时间轴持久化、原始朝向回放与动态延迟、快捷栏及部分自动建议、旧治疗与死亡宣告截止时间。历史测试原文可从 archive/fusion-v1 对照。此阶段未载入用户配置，未进行游戏内测试、回放、合并或发布。离线代理无法验证真实 AutoDuty 的下发顺序和实时帧耗时。

### 工具链和修复

- Microsoft.Net.Compilers.Toolset 5.9.0 仅用于主项目编译，PrivateAssets 为 all。源生成器恢复基底的 Microsoft.CodeAnalysis.CSharp 5.9.0，SDK 仍为 10.0.203。锁定依赖还原构建成功，插件输出目录未包含编译器 DLL。
- 根据原编译诊断逐处比对固定基底，548 份源码的 780 处集合容量表达式全部恢复。按 UTF-8 解码并统一换行比较，535 份全文一致。PartyState、BossModule、PresetDatabase、MiniArena、Un5Shinryu、D112FourHeadsmen、D041SerAdelphel、DD10OrnamentalLeafman、DD80ProtoKaliya、O4NExdeath、Stage27、BoneBishop、Ozmaspheres 保留本地差异。
- 旧入口按真实接口检查预设管理、自动施法停步、IPC 卸载和窗口归还。外部参数在进入 IPC 锁前读取，写入前仍检查卸载状态。修复 RSR 接口替换后的缓存、初始无敌状态、计划索引、敌人拉怪距离和同帧修改寻路目标后复用旧地图的问题。
- 修正复合击退判定、女王分层选择、绝巴哈旋风障碍与分摊、伊甸重叠分摊等问题。历史回归并不证明所有实战机制已恢复。同步寻路会重新栅格化，帧耗时尚未实测。

### 重建首轮已完成的适配

- 同步修正国服结构体、技能卡牌、配置键及雷达接口，重新导出英文资源。
- 待结算击退时停止预设移动，职业循环继续工作。仅变更距离策略时保留显式坐标目的地。副本寻路评分固定本帧位置和半径，修复青魔斗场重复范围、治疗统计混入 NPC 和部分实体退场后的残留。
- 修正绝巴哈迟到实体与无效队伍槽、火圈预测及黑火分摊，恢复雷神击退、任务远近燃料路线、欧米茄分批清理、击退边界、幽灵选择、任务动作及读条取消处理。具体时序仍需回放确认。

### 复现

在 V2 根目录使用 PowerShell，按本机路径设置国服客户端和游戏数据目录。临时文件在工作树内。命令沿用本轮的本机依赖配置，未检查 NuGet 安全公告。

```powershell
$env:DALAMUD_HOME = "$env:APPDATA\XIVLauncherCN\addon\Hooks\dev"
$sqpack = 'D:\最终幻想XIV\game\sqpack'
$env:TEMP = (New-Item -ItemType Directory -Path 'temp/v2-validation' -Force).FullName
$env:TMP = $env:TEMP
dotnet build BossMod/BossModReborn.csproj -c Release -t:Rebuild "-p:DalamudLibPath=$env:DALAMUD_HOME/" -p:RestoreLockedMode=true -p:NuGetAudit=false
dotnet run --project Tests/FusionV2 -c Release -p:NuGetAudit=false
dotnet run --project Tests/RotationMovementV2 -c Release -p:NuGetAudit=false -- --sqpack $sqpack
dotnet run --project Tests/SupportJobs -c Release -p:NuGetAudit=false -- --sqpack $sqpack
dotnet run --project Tests/PolygonQueries -c Release -p:NuGetAudit=false
dotnet run --project Tests/PolygonQueries -c Release --no-build -- --distance-first
dotnet run --project Tests/RotationMovement -c Release -p:NuGetAudit=false -- --sqpack $sqpack
dotnet run --project Tests/RotationMovement -c Release --no-build -- --sqpack $sqpack
```

### 静态检查与雷达保护

[融合检查](../tools/check_fusion_v2.py)、项目规则检查及 git diff --check 通过。融合检查覆盖 67 个预设模块声明、3 份内置预设、77 个旧 IPC 名称。名称匹配无法证明所有接口行为兼容。

[保护清单](../sync/local-radars.json) 仍为 18 项雷达和 3 项共享支撑。本轮五组修复前后 40 份保护源码逐字节一致。与原工作树 temp/fusion-v2-bootstrap/before-radars.json 比较，40 份源码中 36 份逐字节相同。check_local_radars.py --compare 返回 1，未改写基准。逐项审查确认 FTMN1TwoHeadedAevisConfig.cs、FTMN4IndexConfig.cs 仅增加 ConfigKey，FTMN4Index.cs 仅补新版 AddGlobalHints 的 Actor 参数。NavigationDecision.cs 保留寻路准备与搜索分离，并补充同步查询的地图失效处理。实际地图、跨层和旧路径丢弃仍需实机核对。

## 2026-12-24 卫月测试版 7.5.8.3501

本次通过原有 BossMod 条目的测试开关发布。稳定版保留 7.5.8.1501，安装和更新仍指向 latest.zip。开启插件测试并为 BossMod 单独选择测试版后，可从 testing.zip 获取 V2。切换前请备份配置、预设和计划。关闭订阅不会恢复配置。

- 源码提交 040d6f7a327adf4aa71c54e1228fb3cd1a9c9cf6，测试包提交 db990764ed027036d9eee00dd6451bee3f64bebe，均位于 rebuild/fusion-v2。
- [发布仓提交](https://github.com/SumomoAkihime/dalamud-plugin-repo/commit/b414ffc1f3eb9f7460e38cfed89278d1edeff0c9) 仅更新测试包、四个测试字段与聚合脚本。隔离验证了定时聚合保留新版测试入口，以及稳定版追平时移除测试字段。本次未触发全仓聚合。
- Release 构建零错误、零警告。针对发布 DLL 重跑 FusionV2、RotationMovement（2412 项）、RotationMovementV2（1008 项）、SupportJobs（331 项）、PolygonQueries（33959 和 33963 项），全部通过。
- 线上 Raw 索引与发布仓一致，原稳定字段和其余五个插件保持不变。线上重新下载的 ZIP 与构建输出和双仓制品一致，SHA-256 为 2342e67fbeb8083408d10c8114276a84b6da99fa4fa972c93eea8153fe1644a5。清单和程序集均为 7.5.8.3501，API 15。
- [状态记录](../sync/fusion-v2.json) 中 validation 为早期本地验证，lastTestingRelease 为本次发布验证。尚未在游戏中安装、切换或验证实战行为。

## 2026-12-25 卫月测试版 7.5.8.3502

修复循环窗口和状态栏弹窗中预设选中及总停用状态的显示。每个预设独立读取激活状态，沿用原有多选、点击及总停用行为。

- 源码 c6ca9c20b89ba6b92ac8eb2f3dc8853e31040ebb，测试包 8536f6bf155d27033d473860a791f0086adfec76，均位于 rebuild/fusion-v2。[发布仓提交](https://github.com/SumomoAkihime/dalamud-plugin-repo/commit/f6dd2d6f0f33ce72d95731d03e392565b5f13c65) 只更新 testing.zip、测试版本和测试说明。稳定版 7.5.8.1501 和其他 5 个插件未变。
- 使用 .NET SDK 10.0.203、国服 Dalamud 15.0.3.9、FFXIVClientStructs 7.57.0.9618 和本地 sqpack。使用锁定依赖进行 Release 构建，零警告、零错误。FusionV2、RotationMovement（2412 项）、RotationMovementV2（1008 项，含 AutoDuty 48 项）、SupportJobs（331 项）、PolygonQueries（33959 和 33963 项）均通过。五个测试项目引用的 DLL 与发布包一致，SHA-256 为 5f9db9be6b403edd0cddeccfb0c97a336a162b4c042f88691a3adddaffa52ab4。
- 静态检查通过。模拟预设与总停用按钮丢失高亮，新增检查均能检出。尚未在游戏中验证视觉效果。
- 线上 Raw 索引与发布仓一致。线上下载、构建输出和双仓测试 ZIP 的 SHA-256 均为 6bb21cfc83fae234889a7ad86845eda961ce6a64744a141f2f27bfc4ba2e89f7。清单和程序集均为 7.5.8.3502，API 15。
