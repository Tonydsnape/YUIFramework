# YUIFramework

YUIFramework 是一个面向 **Unity uGUI** 的可扩展 UI 框架，当前仓库实现了 **P1 核心骨架 + P2 栈式页面导航 + P3 资源加载体系增强 + P4 UI 对象池缓存增强 + P5 UI 消息中心 + P6 轻量虚拟列表 + P7 轻量转场动画 + P8 轻量 MVVM / 数据绑定基础层 + P9 YooAsset 资源 Bootstrap**。

设计灵感来自：
- 原神 `MoleMole.UIManager`（Context / Layer / 配置驱动）
- GameFramework（分组深度、生命周期、资源抽象）
- LoxodonFramework（后续 MVVM 与数据绑定）

> 已验证 Unity 版本：**2022.3.62f2 LTS**

## Math Run 灰盒原型

在 Unity Editor 打开 `Assets/Scenes/MathRunGraybox.unity` 并运行。场景通过
YooAsset EditorSimulate 和框架资源租约加载 `GameContent` 包的
`GrayboxArena` 预制体；离开场景时释放实例和资源。WASD/方向键或手柄左摇杆
移动，鼠标或手柄右摇杆瞄准；当前基础武器自动攻击同层最近敌人，不需要按攻击键。
鼠标左键/右扳机、E/北键、空格/南键和 F/西键目前仅提供攻击、技能、
闪避和交互输入，不产生额外效果。

若启动中离开，灰盒入口会等待已发起的 Bootstrap 运行结束，再释放实例，并保留
预制体租约直至实例真正销毁，随后关闭资源服务和资源包；不会立即中止底层启动，
清理可能延迟。多个灰盒入口串行持有
资源包，新入口等待上一个完成清理，等待时可取消；如果清理失败，后续入口会报错，
不会继续复用不确定状态。该协调仅覆盖灰盒入口，不负责其他资源使用方。

灰盒暂用两层重叠平面：进入黄色区域自动上层，进入绿色区域自动下层；目标层同位置
被障碍占据时不切换，须离开全部坡道区域后才能再次触发。每条坡道配置起点和终点层，
可直接跨越多个楼层，区域使用触发碰撞体，可配置矩形或多边形等形状；多个坡道同时
覆盖时按预制体配置顺序选择当前层可用的第一个；其他层的坡道不会阻止进入当前层坡道。
角色头顶一条白杠表示下层、两条表示
上层，每层有独立的灰色边界、障碍和危险区域。
PlayMode 回归验证角色实际移动时可穿过其他楼层的障碍，切到该障碍所在楼层后则会被阻挡。

红色悬崖和蓝色河流仅在当前层致死；死亡时停止控制并使角色变红。灰色山峰和棕色石头阻挡移动。
灰盒边界、障碍、悬崖、河流和坡道使用带边框的九宫格精灵；调整尺寸时修改
`SpriteRenderer.size` 和对应的碰撞体尺寸，避免通过缩放对象拉伸边角。
此为单玩家固定地图原型，不包含死亡动画、
死亡动画、动态地图生成、跨层攻击或多人通用碰撞系统。

登录封面进入简约大厅后，右上角「角色」可打开角色选择页，选择圆形、矩形或三角形并预览
等级 1 的基础属性与技能树占位说明；返回大厅后显示配置中的形象和大厅名称。
`MathRunLobby` 预制体的 `LobbyPreviewEffects` 支持配置角色前后各多个 UI 特效预制体，
分别挂在 `CharacterStage/EffectsBehind` 和 `EffectsFront` 下；
左上角设置进入独立页面：声音可调整总音量、音乐、音效和音乐静音；画面可选择窗口或全屏、
分辨率、帧率上限、垂直同步及画质预设，显示切换须在 15 秒内确认，否则自动还原；窗口提供 12 种常用尺寸，
全屏仅提供显示器报告支持的分辨率。控制页可重新绑定移动、技能、闪避和交互的键盘按键，
方向键保留为移动备用键，不能用于重新绑定；手柄绑定保持不变。语言页提供中英文，但目前只翻译大厅和设置页。
设置保存在本机 PlayerPrefs 中。右下角音乐快捷开关与设置共用静音状态；当前尚无音乐和音效素材，
未来的音频源需挂载 `SettingsAudioSource` 并选择音乐或音效通道。技能和装备暂未开放。
角色配置位于
`Assets/Resources/MathRunConfig/Characters.json`，经配置服务加载，以角色 ID 为第一层、
等级为第二层；每一层级配置名称、大厅名称 `lobbyName`、简介、形象、技能树 ID、生命、攻击间隔、攻击力、
防御力、暴击率、暴击伤害和移动速度。暴击率以 0～1 表示，暴击伤害是倍率。
当前等级 1、2 的数值和描述均为占位，技能树和技能尚未实现；角色选择只保存在本次
进程中，不影响灰盒战斗中的角色形象和属性、没有存档或升级功能。
登录、大厅和此配置使用现有 Resources 示例启动链，不是生产 YooAsset 热更流程。

`GrayboxArena` 的 `GrayboxCombat` 可配置子弹半径、速度和伤害的基础值与每级增量，
计算方式为 `基础值 + 每级增量 × (等级 - 1)`；等级从 1 开始，发射时快照数值。
还可配置射击间隔、子弹寿命与池容量，以及敌人出生点、楼层、速度、半径、生命值和接触伤害。
子弹为圆形、直线飞行，不追踪；优先攻击同层无遮挡的最近敌人；如果全部被遮挡，则仍射向
最近的同层敌人。子弹以扫掠检测敌人和本层障碍，命中或到期后回收。

**散弹升级**只改变发射方向，不改变每颗子弹的速度、伤害或攻击冷却。第一关在
`Assets/Resources/MathRunConfig/Levels.json` 的 `scatter` 中设置 `stepDegrees`（默认 10，可设为
1～90 度）和 `startingRank`（第一关为 1）。0 级只发主弹；1 级发主弹和 ±10°，2 级再加
±20°。每级左右各增加一发，只取不超过单侧 90° 的完整步长：10° 满级 9 级、共 19 发，
20° 满级则止于 ±80°。战斗中调用 `GrayboxCombat.TryUpgradeScatter()` 可让下一次齐射升一级；
重试恢复关卡初始等级，尚未接入升级选择界面。省略 `scatter` 的关卡或独立灰盒仍为普通单发。

敌人在直线路径畅通时靠近玩家，否则使用本层共享的四方向网格流场绕开障碍、悬崖和河流；
找不到路线时等待并定期重试。敌人用空间网格查找邻居，并尝试侧向避让，移动扫掠避免穿过
同层敌人；出生点不能重叠。狭窄通道会排队，但复杂拥堵仍可能停滞，暂不跨层追击。
网格原点、尺寸、
格子大小和重算间隔可配置，最多 2048 格；目标或敌人位于网格外且直线不通时无法寻路。
独立灰盒默认使用全局接触伤害间隔。大厅进入的第一关使用独立敌人攻击冷却，敌人停在玩家附近、
不重叠并触发近战攻击事件（暂无线性动作资源）；玩家上方绿条显示生命。
不同层的敌人不参与索敌或命中，发射后的子弹保留原楼层。
子弹池预留至少一次满级齐射的容量；空位不足一整轮时暂停发射，待空位足够再整轮发出。运动、伤害、生命和寿命采用
组合式数据，不依赖 Unity Entities；后续变种模组仍需实现，尚不是通用 ECS。

大厅「开始游戏」进入第一关：`Assets/Resources/MathRunConfig/Levels.json` 按关卡 ID 配置
地图引用、敌人数、刷新距离、生命、伤害及攻击冷却。第一关玩家生命 10，敌人生命和双方伤害均为 1，
20 名敌人随机生成在玩家周围，至少距离 500 参考像素。参考像素按 1920×1080 设计高度和
相机正交尺寸换算为世界坐标（目前约 5.56 单位），不随实际窗口分辨率变化；生成时避开障碍、
危险地形及其他敌人，并要求到玩家存在可导航路径。全部敌人消灭为成功，生命归零或地形死亡为失败；
结算可重试或返回大厅。敌人目前只在同层追击，玩家切换楼层时需返回敌人所在层才能继续清怪。
当前大厅通过 Resources 的 `LevelArena` 引用复用灰盒预制体，可能与 YooAsset 包产生重复资源，
仅适用于原型；未来关卡可新增 ID 和地图引用，但需要配置可用的出生空间和导航区域。
Windows 开发版的 `-mathrun-level-smoke` 会进入第一关、采样 3 秒真实战斗并验证失败、
重试和返回；一次 1280×720、关闭垂直同步且不限制帧率的采样中，敌人数从 20 减至 16，
帧时间 P95 为 3.37 ms、战斗更新 P95 为 0.53 ms。这是本机短时样本，不代表所有设备
或完整对局均达到 60 FPS。

原型是固定的障碍灰盒，尚无地图生成。独立灰盒场景的 Player 使用 Offline 模式，必须先构建并安装 `GameContent` 内置资源包，
不能仅复制场景就运行。Windows Development Player 的离线启动和实例加载已验证；
画面、实体手柄和实际玩法性能仍需在目标设备上验证。商业化生产启动链
与资源包发布流程尚需进一步接入和验证。

开发版可使用 `-mathrun-crowd-benchmark -mathrun-crowd-count 100 -mathrun-uncapped`
运行 10 秒群体采样（前 2 秒预热，数量可设 1～100）；此模式固定敌人半径 0.16、
速度 0.6、固定地图和玩家，几乎不射击，按行取网格中的前 N 个出生点，
输出帧时间、战斗更新、流场重建和 GC 指标。
Windows 11 / i7-14700 / UHD 770、1280×720、VSync 关闭的一次采样中，25/50/100
敌人的战斗更新 P95 分别为 0.547/1.123/1.914 ms，帧时间 P95 为 1.980/1.590/2.199 ms。
这是单次小型灰盒测量，战斗更新包含流场重建，帧时间也包含渲染及其他工作；
不代表目标设备、大量子弹或正式战斗已达性能目标。

追加 `-mathrun-crowd-combat` 可在相同地图和敌群上启用真实玩家连续射击负载，
测试专用发射间隔为 0.02 秒，默认玩法配置不变。报告包含采样期间发射数、命中敌人
和障碍数及同时活动子弹峰值；预热期发射的子弹可能在采样期命中，因此命中数可能
大于采样期发射数。单独使用该参数会报错退出。
同机相同设置下的一次采样，25/50/100 个敌人均发射 500 发，子弹峰值为 22/20/23，
敌人命中数为 521/519/522，障碍命中数均为 0；战斗更新 P95 为
0.540/1.142/2.192 ms，帧时间 P95 为 0.886/1.581/2.617 ms。
玩家固定，敌人及玩家生命值人为提高，采样中不发生死亡；该负载包含寻路、索敌、
直线子弹碰撞与回收，但不包含敌方弹幕、特效、波次或真实对局，不代表性能验收。

Windows 开发包可通过 EditMode 的显式测试
`GrayboxPlayerBuildTests.BuildOfflineDevelopmentPlayer` 构建。运行前将环境变量
`MATH_RUN_SMOKE_DIR` 设置为**不存在的绝对目录**：测试使用框架 MinimalDemo 构建
门禁，输出独立 Player，并将完整 `GameContent` 包放入其 StreamingAssets。此输出
仅供灰盒验证，不是生产发布包；默认启动场景和大厅不会因此改变。

开发包也可运行 `.\MathRun.exe -mathrun-startup-benchmark -logFile startup.log`
测量 Offline 启动：从灰盒入口 `Start` 到资源准备和场景实例就绪的耗时、逐帧最大帧时间
及 Unity 已分配内存采样，结果以 `[MathRun] Startup benchmark:` 输出后自动退出。
采样的帧时间包含启动前一帧及就绪后一帧的其他工作；内存峰值是逐帧快照，不是瞬时
峰值或进程总内存。它不涵盖进程启动、远程下载、生产更新和场景切换，也不能与合成
负载参数 `-mathrun-benchmark` 同时使用；失败会记录错误并以非零退出码结束，
不输出成功报告。仅测量模式自动退出，正常启动行为不变。

`.\MathRun.exe -mathrun-lifecycle-smoke -logFile lifecycle.log` 可在独立开发版进程中
验证真实 Offline 包的灰盒退出与立即重进，包括启动期间取消、实例销毁时资源租约仍
有效、清理后租约及原生句柄平衡，并验证自动坡道往返及悬崖死亡。成功后输出 `[MathRun] Lifecycle smoke:` JSON 并
退出；超时或断言失败以非零码退出。不可与其他基准模式同时使用。报告还记录第一次
退出到重进就绪的时间及期间逐帧最大帧时间和已分配内存采样峰值，包含其他帧工作，
不代表进程内存峰值、生产场景切换或真实战斗性能。

在该开发包目录运行以下命令可复现合成负载；运行结束后程序自动退出，
结果以 `[MathRun] Synthetic benchmark:` 开头的 JSON 写入指定日志：

```powershell
.\MathRun.exe -mathrun-benchmark -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile benchmark.log
```

可加 `-mathrun-scenario baseline|units|projectiles|effects|combined` 选择空负载、
仅 300 单位、仅 600 子弹、仅 100 特效或三者组合；默认 `combined`。各场景
保留组合负载中对应精灵的位置，比较时使用相同相机和分辨率；并非所有精灵都在屏内。
可加 `-mathrun-scale 1` 至 `-mathrun-scale 4` 按整数倍增加所选场景的占位数量，
默认 1；新增精灵重复原布局和运动轨迹、会互相重叠，以保持相同可见范围，
并非真实敌群分布。baseline 不生成精灵。报告中的 `scale` 和各类数量记录实际参数。
场景名称或倍数无效、倍数参数重复时会报错，不会静默回退。可额外传入 `-mathrun-uncapped` 关闭
VSync 并设置不限制目标帧率，减少等待对负载对比的掩盖；默认保留项目设置。
采样预热 2 秒、测量 10 秒，这些均是**移动
精灵占位**，不包含 AI、子弹碰撞或真实特效。报告记录场景及各类数量、机器、分辨率、垂直同步、
帧时间及 CPU 主线程和 GPU 时间的 P95/P99、渲染线程时间、Draw Calls 和 Batches 的
P95、整帧 GC 分配和内存；不可用指标由
对应 `Available` 字段标记。主线程时间可能包含等待，GC 包含采样本身，内存包含
预分配的采样数组；渲染线程使用 FrameTiming 数据，GPU 和渲染线程数据可能延迟。
物理指标只统计记录到 `Physics2D.Simulate` 的帧，不是全帧物理 P95，且只反映灰盒
本身，合成精灵没有物理。采样达到上限时 `truncated` 为 true。合成精灵现使用简单
绘制模式，和之前使用切片模式的旧结果不直接等价。它仅用于比较灰盒渲染及
变换开销，不能证明目标设备或未来战斗场景达到 60 FPS。

Math Run 阶段 0 的当前选型为 Unity 2D 和 Input System；暂不引入完整 ECS，后续仅在
目标设备和真实负载下测得瓶颈时比较 Jobs/Burst 或 ECS。启动前显示资源应放在 Player
内置的最小启动集合，不能依赖尚未初始化的远程包；现有 `Resources/UI/Bootstrap`
是本地候选资源，不代表正式启动界面或进度映射已经接通。灰盒目前仅验证 Offline，
生产 Host/CDN、代码热更新及失败恢复仍需单独接入和验证。最低配置、目标并发和
性能验收门限尚未确定，合成基准不能替代这些验收条件。

一次分档参考（Windows 11，i7-14700 / UHD 770，D3D11，1280×720，VSync 关闭，
每组预热 2 秒、采样 10 秒）如下；数字为帧时间 P95/P99，单位 ms：

| 场景 | 1 倍 | 2 倍 | 3 倍 | 4 倍 |
| --- | --- | --- | --- | --- |
| 单位占位（每倍 300） | 1.09/3.63 | 2.87/4.09 | 2.70/3.61 | 3.56/5.03 |
| 子弹占位（每倍 600） | 2.44/4.46 | 3.90/5.44 | 4.52/5.64 | 5.18/6.63 |
| 特效占位（每倍 100） | 0.74/3.48 | 0.75/3.25 | 0.98/3.28 | 1.22/3.78 |

单次采样有波动和重叠/屏外精灵，不能作为容量上限。另一次图形模式 Offline 灰盒
退出到重进就绪为 223.06 ms，逐帧采样最大帧 33.33 ms、Unity 已分配内存采样峰值
约 48.53 MiB；不同进程和运行条件可能产生明显差异。

加入双层灰盒后，同一机器按上述设置分别采样一次：空负载 P95/P99 为
2.12/4.17 ms，组合占位负载为 3.89/6.22 ms。单次数据有波动，不与旧版本
直接比较，也不能推断真实战斗或目标设备性能。楼层配置扩展后的独立单次采样分别为
0.60/3.92 ms 和 3.82/4.60 ms。加入坡道和危险地形后的单次采样分别为
1.23/3.01 ms 和 2.27/3.55 ms，仍只覆盖当前双层占位场景。

## Y2.0 改造基线

Y2.0 正在按阶段建立商用基线。阶段 0 到阶段 15 已完成，阶段 16 未开始：包含资源 Bootstrap、池治理、可取消转场、消息/MVVM、商业虚拟列表、Excel 配置、安全区、本地化与主题、场景与系统 UI、运行时诊断与目标设备性能预算、Editor 页面生成/预览/构建门禁，以及独立 Hotfix.Sample 与 AOT 代码加载边界。阶段 15 已实际执行 Android ARM64 IL2CPP High 裁剪构建及产物检查，另以真正裁剪后的 Mono Player 验证反射入口；未安装 HybridCLR、未发布热更 DLL、未声称真机热更通过。中文基础字体实际使用 OFL 授权的霞鹜文楷 Regular。

- 基线说明：[`Documentation/Y2.0/Baseline.md`](Documentation/Y2.0/Baseline.md)
- 分阶段路线：[`Documentation/Y2.0/Roadmap.md`](Documentation/Y2.0/Roadmap.md)
- API 迁移矩阵：[`Documentation/Y2.0/ApiMigrationMatrix.md`](Documentation/Y2.0/ApiMigrationMatrix.md)
- Y2 运行时契约：[`Documentation/Y2.0/Contracts.md`](Documentation/Y2.0/Contracts.md)
- 资源所有权体系：[`Documentation/Y2.0/Resources.md`](Documentation/Y2.0/Resources.md)
- 资源 Bootstrap：[`Documentation/Y2.0/Bootstrap.md`](Documentation/Y2.0/Bootstrap.md)
- Excel 配置与现有 UI 注册迁移：[`Documentation/Y2.0/Config.md`](Documentation/Y2.0/Config.md)
- 配置表文本多语言与组件 key 选择：[`Documentation/Y2.0/Localization.md`](Documentation/Y2.0/Localization.md)
- 阶段 11 屏幕适配、霞鹜文楷、主题与可访问性：[`Documentation/Y2.0/Presentation.md`](Documentation/Y2.0/Presentation.md)
- 阶段 12 场景协作、引用计数 Loading、有限 Toast 与系统弹窗：[`Documentation/Y2.0/SystemUI.md`](Documentation/Y2.0/SystemUI.md)
- 阶段 13 诊断面板、所有权与关联操作、真实 ProfilerRecorder 和性能预算：[`Documentation/Y2.0/Diagnostics.md`](Documentation/Y2.0/Diagnostics.md)
- 阶段 14 页面生成、Prefab/资源检查、语言主题预览、构建门禁与 YooAsset 报告：[`Documentation/Y2.0/EditorTooling.md`](Documentation/Y2.0/EditorTooling.md)
- 阶段 15 AOT/Hotfix 边界、泛型与裁剪、代码加载接口及可运行示例：[`Documentation/Y2.0/HybridCLRBoundary.md`](Documentation/Y2.0/HybridCLRBoundary.md)
- Bootstrap 迁移：[`Documentation/Y2.0/Migration.md`](Documentation/Y2.0/Migration.md)
- 测试说明：[`Documentation/Y2.0/Testing.md`](Documentation/Y2.0/Testing.md)
- 变更记录：[`CHANGELOG.md`](CHANGELOG.md)

## 当前阶段

当前实现包含：
- P1 核心骨架（✅）
- P2 栈式页面导航 `UINavigator`（✅）
- P3 资源加载体系增强（✅，Resources；Y2.0 阶段 5 起生产后端为 YooAsset）
- P4 UI 对象池 / 缓存增强（✅）
- P5 UI 消息中心 / 事件总线（✅）
- P6 虚拟列表 / 大量 UI 元素优化（✅）
- P7 UI 转场动画 / 页面过渡系统（✅）
- P8 MVVM / 数据绑定基础层（✅）
- P9 YooAsset 资源 Bootstrap（✅，Y2.0 阶段 6；YooAsset 3.0.5 + UniTask）

核心能力：
- 分层系统（`UILayer` + 每层独立 Canvas）
- Context 生命周期（`OnInit -> OnShow -> OnHide -> OnClose -> OnDestroy`）
- 资源加载抽象（`IResourceLoader` + `ResourcesLoader`）
- 资源所有权体系（`IUIResourceService` + `UIResourceKey` + 资源/实例租约，Y2.0 阶段 5）
- 资源更新 Bootstrap（不可变 Profile + 状态图 + `BootstrapRunner`，Y2.0 阶段 6）
- 核心调度器（`UIManager`）
- Page 栈导航（`Push / Pop / Replace / Back`）
- UI 缓存池（`CacheOnClose` + `MaxPoolSize`）
- Global/Scene/Module UI 生命周期 Scope、统一场景输入仲裁与可运行 `SystemUISample`
- 可选商业虚拟列表（SuperScrollView 2.5.3，纵横列表、动态尺寸与固定 Grid；需本地合法安装）
- 轻量转场动画（Fade / Scale / Slide）
- 轻量 MVVM（`ObservableProperty` + `UIDataBinding`）
- 纯代码示例（无需提交 prefab / scene 二进制资源）

## 架构总览

```text
+--------------------------+
|        UIManager         |
| Init/Register/Open/Close |
+-----------+--------------+
            |
            v
+--------------------------+      +---------------------+
|      UILayerManager      |----->|      UIRoot         |
| layer root/sorting order |      | Canvas + EventSystem|
+-----------+--------------+      +----------+----------+
            |                                |
            v                                v
+--------------------------+      +---------------------+
|        BaseContext       |<---->|       UIView        |
| lifecycle + state        |      | GameObject bridge   |
+-----------+--------------+      +---------------------+
            |
            v
+--------------------------+
|      IResourceLoader     |
| ResourcesLoader (P1)     |
+--------------------------+
```

## 分层说明

| 层级 | sortingOrder | 用途 |
|---|---:|---|
| Scene | 0 | 场景内 UI（预留） |
| Bottom | 100 | 底层 UI |
| Normal | 200 | 普通全屏页面（后续导航栈主工作层） |
| Fixed | 300 | 常驻 HUD / 固定挂件 |
| Popup | 400 | 弹窗层 |
| Guide | 500 | 引导层 |
| Top | 600 | 高优先级覆盖层 |
| System | 700 | Loading / 断线重连等系统层 |

## 生命周期

```text
OnInit -> OnShow -> OnHide -> OnClose -> OnDestroy
```

- `OnInit`：只调用一次，用于初始化绑定与控件缓存。
- `OnShow`：每次打开或重新显示时触发。
- `OnHide`：关闭流程中的隐藏阶段。
- `OnClose`：关闭流程中的业务收尾阶段。
- `OnDestroy`：对象释放前触发；缓存关闭策略下可能暂不触发。

P7 生命周期语义：
- 首次创建：`OnInit -> OnShow`
- 打开（启用转场）：`OnInit（首次） -> SetActive(true) -> OnShow(args) -> ShowTransition`
- 关闭：`HideTransition -> OnHide -> OnClose -> Pool/Destroy`
- 关闭入池：`HideTransition -> OnHide -> OnClose -> SetActive(false)`
- 池中取回：`SetActive(true) -> OnShow -> ShowTransition`（不会重复 `OnInit`）
- 池满/不缓存：`OnDestroy -> Release`

## 快速开始

### 游戏横屏封面

游戏入口场景是 `Assets\Scenes\LoadScene.unity`，也是 Build Settings 中首个启用场景，
其中 `_App` 挂载 `GameBootstrap`，由它创建并拥有唯一的 UIRoot/EventSystem；
场景不再保留额外的空 Canvas/EventSystem。封面使用独立 `UIManager` 实例和现有 Navigator：
`LoginCoverPageContext -> Replace -> MainMenuPageContext`，返回不会再次打开封面。
主菜单现有开始/设置行为仍是示例日志，不包含账号认证或真正的游戏场景。

封面预制体位于 `Assets\Resources\UI\Pages\LoginCoverPage.prefab`，已引用
`Assets\GameRes\UI\Sprite\Load` 中的 `Background_01`（2000×1125）和
`Btn_IconButton_Circle_359`（359×359），保留素材原有 GUID，按 Sprite (2D and UI)
导入、关闭 Mipmap，不对非二次幂图片重采样。直接运行上述入口场景即可；
原 `New Scene` 已移除，启动与构建均使用 `LoadScene`。

如需重新创建缺失的封面，执行 **Tools > YUIFramework > Game > Create missing login cover**。
工具也支持同名图集子 Sprite；缺失或重名会明确报错，不生成占位图、不覆盖已有封面。
修改已生成页面可直接使用 Prefab 编辑器，保留 `LoginCoverView` 的序列化引用。
该游戏入口沿用 Resources 最小兼容路径，商业发行仍需确认素材授权，并按照项目
生产后端文档接入 YooAsset、打包和真机验收。

阶段 14 起，Player 构建必须显式选择 `UIBuildProfile`。现有封面/Resources
示例使用菜单 **Tools > YUIFramework > Create audited minimal-demo profile**
声明最小兼容边界；这不代表 Production 通过。生产模式会阻止非法 Resources
或缺失地址，支持导出隔离工作区后重新验证，不会自动搬走或改写当前登录封面。

UI 参考分辨率为 **1920×1080（16:9）**，常见同宽高比输出还有 1280×720 和
2560×1440。这是设计坐标，不强制设备以固定分辨率运行。该入口独立使用
CanvasScaler 的 **Expand**：较宽时按高度缩放，较窄时按宽度缩放，额外空间扩展；
框架默认缩放策略不变。移动端只允许左右横屏旋转，桌面窗口仍可调整尺寸。

背景按实际 Sprite 比例居中等比铺满：比图片更宽的屏幕裁上下，比图片更窄的
屏幕裁左右，不拉伸、不补黑边。背景不受安全区缩进。开始按钮单独放在安全区内，
默认水平居中、中心位于距安全区底边 18% 的高度，图片等比显示，256×256 设计
单位的热区大于可见图标，焦点有独立边框提示。按钮中心的“开始”标签使用现有
WenKai TMP 字体，文本及布局保存在预制体内且不拦截射线。支持现有 EventSystem 的
鼠标、触控和键盘/手柄 Submit 映射；进入期间禁用连点，失败保留封面、记录异常并允许重试，
页面仍可交互时恢复默认焦点，不抢占上层弹窗。

在 Unity Test Runner 运行 `LoginCoverAssetTests`（EditMode）、
`LoginCoverPlayModeTests` 和 `LoginCoverStartupPlayModeTests`（PlayMode）。
回归同时使用临时 Sprite 和实际封面资源，检查资源依赖、10 种窗口尺寸、
不对称安全区的真实 RectTransform 几何、输入焦点、替换导航、失败重试及加载中取消清理。
启动场景测试通过 EventSystem 射线验证按钮中心及图标外的透明热区可点击，
再进入现有主菜单。编辑器 Game View 已检查 1920×1080、2400×1080、1440×1080、
3440×1440 的实际美术裁切；这不代表移动端真机、平台包或帧率验收。

### 框架示例

1. 在 `Config` 目录执行 `npm.cmd ci --ignore-scripts`、`npm.cmd run export:client`。
2. 在场景中创建空物体，挂载 `HelloUIBootstrap`。
3. 运行后先加载生成的配置表，再按显式 Context 映射批量注册并打开页面。

现有 3 个启动入口、6 条 UI 注册已全部迁移，参数保持各自 profile 原值。
维护 `Config/UISettings.xlsx` 后重新导出即可；加载失败不会回退到手写注册。
完整所有权/清理示例见 `Examples/HelloUIBootstrap.cs`，核心链路如下：

```csharp
var ui = new UIManager();
var configOwner = new SampleConfigOwner();
await ui.InitializeAsync(new CodeViewLoader(), cancellationToken: cancellationToken);
await ConfigUIStartup.EnterAsync(configOwner.Service, ui,
    snapshot => SampleUIConfiguration.Map(snapshot, "hello"),
    async token => { await ui.Navigator.PushAsync<SampleHelloPage>(
        "Hello YUIFramework!", cancellationToken: token); },
    cancellationToken);
// 所有者退出时依次 await ui.ShutdownAsync()、configOwner.ShutdownAsync()。
```

## P2 用法示例

```csharp
await UIManager.Instance.Navigator.PushAsync<MainMenuPageContext>();
await UIManager.Instance.Navigator.PushAsync<SettingPageContext>();
await UIManager.Instance.Navigator.PopAsync();
await UIManager.Instance.Navigator.ReplaceAsync<LoginPageContext>();
```

类型职责：
- Page：进入 `Navigator` 栈。
- Widget：常驻，不进导航栈。
- Dialog：弹窗，不进导航栈，可直接使用 `UIManager.OpenAsync<T>()` 管理。

## P3 资源加载体系

### 使用 ResourcesLoader

```csharp
UIManager.Instance.Init(new ResourcesLoader());
```

`PrefabKey` 推荐写法：

```csharp
PrefabKey = "UI/Pages/MainMenuPage"
```

Resources 资源文件路径示例：

```text
Assets/Resources/UI/Pages/MainMenuPage.prefab
```

### 生产资源后端：YooAsset（Y2.0 阶段 5）

Y2.0 阶段 5 起，YooAsset 3.x 是唯一的生产资源后端，Addressables 支持已移除
（`AddressablesLoader` 与 `YUIFRAMEWORK_ADDRESSABLES` 已删除），Resources 仅保留用于测试与
最小化 Editor 兼容。

```csharp
var registry = new UIResourcePackageRegistry();
registry.Register(
    new YUIFramework.Bootstrap.YooAsset.YooAssetResourceProvider(package),
    isDefault: true);
UIManager.Instance.Initialize(new UIResourceService(registry));
```

资源租约与实例租约分离、同 key 并发共享加载、逐调用方取消、预加载、批量部分失败与泄漏诊断
详见 [`Documentation/Y2.0/Resources.md`](Documentation/Y2.0/Resources.md)。

### 如何避免错误路径

避免把 `PrefabKey` 写成：
- `Assets/Resources/UI/Pages/MainMenuPage.prefab`
- `\\UI\\Pages\\MainMenuPage.prefab`

`ResourcesLoader` 会对常见错误做规范化与日志提示，但建议在配置阶段直接使用逻辑 key。

### Resources vs YooAsset

| 对比项 | ResourcesResourceProvider | YooAssetResourceProvider |
|---|---|---|
| 用途 | 仅测试 / 最小 Editor 兼容 | 生产唯一后端 |
| Key 约定 | `UI/Pages/MainMenuPage` | package + location + type |
| 是否支持资源更新 | ❌ | ✅ |
| 句柄管理 | 无底层句柄 | 底层句柄 + 引用计数租约 |

## P4 对象池 / UI 缓存增强

`CacheOnClose` 在 P4 中升级为对象池语义：关闭后会从 active contexts 移除并尝试入池。

初始化方式（两种都可用）：

```csharp
UIManager.Instance.Init(new ResourcesLoader());
UIManager.Instance.Init(new ResourcesLoader(), new UIObjectPool());
```

说明：重复 `Init` 不会清空已注册配置和 active contexts；如果传入新的 `IUIObjectPool`，会替换旧池并释放旧池缓存对象。

基础配置：

```csharp
CacheOnClose = true,
MaxPoolSize = 1,
```

额外字段：
- `MaxPoolSize`：每个 UI 类型最大池容量，`<= 0` 视为不缓存。
- `PreloadCount`：预加载数量预留字段（当前仅保留配置）。

适合缓存：
- 高频页面
- HUD
- 背包/角色面板
- 初始化复杂但会重复打开的界面

不适合缓存：
- 一次性弹窗
- 很少打开的大型页面
- 强绑定临时数据且释放成本低的 UI

清理缓存池：

```csharp
UIManager.Instance.ClearPool<MainMenuPageContext>();
UIManager.Instance.ClearAllPools();
```

## P5 UI 消息中心 / 事件总线

框架已内置 `UIMessageCenter`，用于 Context 间或 UI 与业务系统的轻量解耦通信。

基础用法：

```csharp
UIManager.Instance.MessageCenter.Subscribe<string>(
    "player.coin.changed",
    value => Debug.Log(value));

UIManager.Instance.MessageCenter.Publish("player.coin.changed", "100");
```

Context 内推荐用法：

```csharp
protected override void HandleInit()
{
    SubscribeMessage<int>("player.coin.changed", OnCoinChanged);
}

private void OnCoinChanged(int value)
{
    // refresh UI
}
```

生命周期建议：
- 长生命周期监听：`HandleInit` 订阅，`OnDestroy` 自动清理。
- 仅显示期间监听：`HandleShow` 订阅，`HandleHide` 手动 `Dispose`。
- 入池对象不会触发 `OnDestroy`，因此入池期间订阅可能保留，请按业务选择订阅时机。

## P6 虚拟列表 / 大量 UI 元素优化

Y2.0 阶段10已将旧 `UIVirtualList` 内核替换为可选 **SuperScrollView 2.5.3**
适配器。旧类型为 Obsolete 转发 facade，不再维护第二套内核；未安装插件时基础框架
仍可编译，但调用列表 facade 会明确提示安装。

新接入使用 `UIListDataSource<T>`、稳定 ID 的 `UIListSelection` 和
`SuperScrollViewList<T>`，支持纵向/横向列表、动态列表尺寸、固定 Grid、增删改移与
anchor 保持、带 generation 和资源租约的异步图片绑定。显示期清理由
`TrackDisplayBinding(list.BeginDisplay(this))` 接入现有 Context 生命周期。

供应商源码仅在用户合法持有的本地副本中安装，不随框架公开分发。安装命令、程序集
边界、迁移限制和原创 `SuperScrollViewSamplePage` 示例见
[Virtualization.md](Documentation/Y2.0/Virtualization.md)。动态 Grid、无限循环和
staggered 布局未由当前适配器提供；不根据供应商 Demo 名称推断支持。

## P7 UI 转场动画 / 页面过渡系统

P7 新增 `Runtime/Transitions`，默认不开启。新业务通过 Excel 对应字段配置；
以下保留为 `Register<T>(UIConfig)` 兼容 API 示例，不再是启动入口的推荐写法：

```csharp
uiManager.Register<MainMenuPageContext>(new UIConfig
{
    Id = "MainMenuPage",
    PrefabKey = "UI/Pages/MainMenuPage",
    Layer = UILayer.Normal,
    CacheOnClose = true,
    FullScreen = true,
    UseTransition = true,
    TransitionType = UITransitionType.Fade,
    ShowDuration = 0.25f,
    HideDuration = 0.15f,
});
```

支持类型：
- `None`
- `Fade`
- `Scale`
- `SlideLeft / SlideRight / SlideUp / SlideDown`

说明：
- Navigator 的 `Push/Pop/Replace/Back` 通过 `UIManager.OpenAsync/CloseAsync` 自动触发转场。
- `HideWithoutClose`（栈下页面临时隐藏）保持原行为，不播放 close transition。
- 对象池复用时：出池播放 Show，入池前播放 Hide。

## P8 MVVM / 数据绑定基础层

P8 新增 `Runtime/MVVM`，提供轻量可观察属性、集合和 uGUI 代码式绑定：

- `ObservableProperty<T>`：值变化通知
- `ObservableCollection<T>`：集合变更通知（Add / Remove / Clear / Reset）
- `ViewModelBase`：统一跟踪并释放订阅
- `UIDataBinding`：绑定 `Text / Toggle / Slider`
- 绑定模式：`OneWay / TwoWay / OneTime`

基础示例：

```csharp
public sealed class LoginViewModel : ViewModelBase
{
    public ObservableProperty<string> UserName { get; } = new ObservableProperty<string>(string.Empty);
    public ObservableProperty<bool> RememberMe { get; } = new ObservableProperty<bool>(false);
}

protected override void HandleInit()
{
    var vm = new LoginViewModel();
    SetViewModel(vm);
    TrackBinding(UIDataBinding.BindText(titleText, vm.UserName));
    TrackBinding(UIDataBinding.BindToggle(toggle, vm.RememberMe));
}
```

生命周期说明：
- `BaseContext.OnDestroy` 会自动调用 `ClearBindings()` 与 `ClearViewModel()`。
- 入池对象不会触发 `OnDestroy`，因此 ViewModel 与绑定会保留。
- 若业务要求隐藏即解绑，可在 `HandleHide` 手动调用 `ClearBindings()` / `ClearViewModel()`。

## P9 / Y2 阶段 6：YooAsset 资源 Bootstrap

阶段 6 将资源更新与代码热更新彻底分名：`BootstrapRunner` 只保证 YooAsset 资源就绪；
`IBootstrapCodeLoader` 是资源就绪后的可选扩展点，默认 no-op，本阶段不依赖 HybridCLR。

> 依赖：`com.tuyoogame.yooasset` 3.0.5 + `com.cysharp.unitask`。

### 单向程序集边界

```text
YUIFramework.Runtime
  -> YUIFramework.Bootstrap
  -> YUIFramework.Bootstrap.YooAsset
  -> YUIFramework.HotUpdate（仅 Obsolete 兼容 facade）
```

| 类型 | 作用 |
|---|---|
| `BootstrapProfile` | 不可变且全面验证的模式/package/app/channel/version/CDN/超时/重试/磁盘/确认策略 |
| `BootstrapStateGraph` | 唯一合法状态边；未验证资源绝不进入业务 |
| `BootstrapRunner` | single-flight、逐调用方取消、重试/超时、fallback、Reset/Shutdown |
| `IBootstrapBackend` | 可 fake 的纯后端契约 |
| `YooAssetBootstrapBackend` | YooAsset 3.0.5 生产适配器，检查所有 operation status/error |
| `YooAssetBootstrapComposition` | 把 ready packages 组合成多 package `UIResourceService` |
| `IBootstrapCodeLoader` | ResourcesReady 后、EnteringGame 前的可选代码扩展 |
| `IBootstrapProgressSink` / `IBootstrapTelemetrySink` | 带 RunId 的结构化进度与诊断 |

### 启动门禁

```text
Idle -> InitializingPackage -> RequestingVersion -> ActivatingManifest
     -> CalculatingDownload -> [Confirm -> Disk -> Download -> Verify]
     -> ResourcesReady -> LoadingCodeExtension -> EnteringGame -> Completed
```

`EditorSimulate` 仅允许 Editor 且不联网；`Offline` 只读内置文件；`Host` 才走完整远端流程。
主 CDN 按有界指数退避重试后才切备用 CDN。仅 Profile 允许且本地/内置 manifest 已验证时
才可 fallback；结果显式标记 `Degraded`，绝不伪装为“已更新到最新”。

### 最小生产接线

```csharp
var profile = new BootstrapProfile(
    BootstrapMode.Host,
    new[] { new BootstrapPackageProfile("DefaultPackage") },
    "com.example.game",
    "release",
    Application.version,
    new Uri("https://cdn.example.com/content/"),
    new Uri("https://backup.example.com/content/"));

var runner = new BootstrapRunner(
    new YooAssetBootstrapBackend(),
    gameEntry,
    progress: progressSink,
    telemetry: telemetrySink);

var result = await runner.RunAsync(profile, cancellationToken);
```

`IBootstrapGameEntry.EnterAsync` 中使用：

```csharp
var composition = YooAssetBootstrapComposition.Create(readyContext);
await ui.InitializeAsync(
    composition.ResourceService,
    cancellationToken: cancellationToken);
```

关闭顺序固定为 UI → `composition.ShutdownResourceServiceAsync()` → `runner.ShutdownAsync()`，
确保 UI 租约和 YooAsset handle 先释放，再销毁 package。

编辑器菜单 `Tools/YUIFramework/Bootstrap Profile` 只保存/验证创作默认值，不向运行时写
static 配置。`Examples/HotUpdateStartupSample.cs` 因保留旧 MonoScript 引用而保留文件名，
内部已完全改用实例化 Y2 Bootstrap API。

旧 `HotUpdateConfig/Manager/Launcher/RemoteServices/StartupFlowTrace/YooAssetLoader` 均为
`[Obsolete]` 转发 facade；原 GameLauncher/ProgressUI 等 `.cs.meta` GUID 保留，且静态事件在
`SubsystemRegistration` 全量清理。

### YooAsset 2.x → 3.0.5 原生 API 说明

参考代码基于 YooAsset 2.3.18，本项目使用 3.0.5，且**采用 3.x 原生 API**（未开启 `YOOASSET_LEGACY_API` 兼容层，因此没有 `[Obsolete]` 警告）。关键映射：

| 用途 | 2.3 兼容写法（本项目未用） | 3.0.5 原生写法（本项目采用） |
| --- | --- | --- |
| 远端地址 | `IRemoteServices.GetRemoteMainURL/FallbackURL` | `IRemoteService.GetRemoteUrls`（返回候选地址列表） |
| 初始化参数 | `InitializeParameters` + `XxxModeParameters` | `InitializePackageOptions` + `EditorSimulateModeOptions`/`OfflinePlayModeOptions`/`HostPlayModeOptions` |
| 初始化 | `package.InitializeAsync(params)` | `package.InitializePackageAsync(options)` |
| 缓存文件系统 | `CreateDefaultCacheFileSystemParameters` | `CreateDefaultSandboxFileSystemParameters`（Cache 更名 Sandbox） |
| 请求版本 | `RequestPackageVersionAsync(bool,int)` | `RequestPackageVersionAsync(new RequestPackageVersionOptions(bool,int))` |
| 更新清单 | `UpdatePackageManifestAsync(version)` | `LoadPackageManifestAsync(new LoadPackageManifestOptions(version,timeout))` |
| 创建下载器 | `CreateResourceDownloader(int,int)` | `CreateResourceDownloader(new ResourceDownloaderOptions(int,int))` |
| 下载进度 | `DownloadUpdateCallback` + `BeginDownload()` | `DownloadProgressChanged` 事件 + `StartDownload()` |
| 资源校验 | `package.CheckLocationValid(location)` | `package.GetAssetInfo(location).IsValid` |
| 等待操作 | `await op.Task` | `await op`（`OperationAwaiter`） |
| 句柄错误 | `handle.LastError` | `handle.Error` |
| 编辑器模拟构建 | `EditorSimulateModeHelper.SimulateBuild(name)` | `EditorSimulateBuildInvoker.Build(name, (int)EBundleType.VirtualAssetBundle)` |

内置文件系统用 `CreateDefaultBuiltinFileSystemParameters()`，状态枚举统一使用 `EOperationStatus.Succeeded`。

## 路线图

- P1 核心骨架（✅）
- P2 栈式导航 `UINavigator`（✅）
- P3 资源加载体系增强（✅，Resources；Y2.0 阶段 5 起生产后端为 YooAsset）
- P4 对象池 / UI 缓存增强（✅）
- P5 消息中心（✅）
- P6 虚拟列表 / 大量 UI 元素优化（✅）
- P7 转场动画（✅）
- P8 MVVM / 数据绑定（✅）
- P9 YooAsset 资源 Bootstrap（✅，Y2.0 阶段 6）
- P10 Editor 工具 / 代码生成 / 测试完善（⏳）

---

当前仓库已落地 P1 ~ P9；Y2.0 阶段 0 ~ 12 已完成，阶段 13 尚未开始。
