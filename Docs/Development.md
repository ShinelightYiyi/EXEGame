# 霓虹断层 · 开发入口

## 当前默认版本

Unity 6000.3.10f1，Windows x64，URP，Input System。打开 [SampleScene](../Assets/Scenes/SampleScene.unity) 后按 Play。[RelayController](../Assets/Game/Controller/RelayController.cs) 在启动时把 [SignalBook](../Assets/Game/Resources/Neon/SignalBook.asset) 交给 [PulseGame](../Assets/Game/Controller/Pulse/PulseGame.cs)。场景中保留的旧数据库供第一版原型使用。

| 希望修改 | 入口 | 校验方法 |
| --- | --- | --- |
| 普攻、格挡、接招、点数和技能 | 霓虹断层 → [战斗设计器](Designer.md) → 第二版 · 刻 | 到自由训练按 Enter 停格、句号推进，1 至 4 触发预警，Tab 试放 |
| 镜头、平台、过场、开战和结算 | [战斗表现](StageStyle.md)、[舞台编排](StageSequence.md)、[动效时间轴](Motion.md) | 逐条预览，比较减弱动态，再跑高危路线检查首领登场与结算 |
| 单招轨迹、命中形态和停顿 | [分段特效](SkillFX.md)、[打击反馈](ImpactMix.md) | 在游戏设置里对照，回看时接手一秒前的交手 |
| 37 个短音效和总线 | [音效调音台](SoundDesign.md) | 逐项试听白圈、红弧、白刃，检查它们能否在连续命中声中听清 |
| 对战同步和掉线恢复 | [传输](NetworkTransport.md)、[时序验证](NetworkQuality.md) | 先做双进程回环，再用同一包在两台机器上确认 |

### 默认版的代码边界

- **数据与模型**　Neon.Data 存配置。Neon.Model 的 [Fight](../Assets/Game/Model/Pulse/Fight.cs) 每秒推进 120 刻。操作、预警段、命中与收招各有时间。收招后仍可有生效中的段，例如裂界第 36 刻收招，第 48 刻封格。每次改判定先加双席位回归。
- **控制器**　Neon.Controller 处理输入缓存、场景切换、存档和模拟步进。远征回看按 G 可以接手练习。正式联机由房主推进权威状态，Neon.Network 负责传输，Neon.Session 管理配牌、恢复与局间流程。变更规则后重新构建，两边对照构建号。
- **表现**　Neon.View 消费战斗事件，Neon.Motion 采样独立时间轴。战斗盘移动时用同一投影换算落点。命中停顿只用于单人非对战场景。动画不改变命中格和伤害。退出确认后检查残留特效，跳转回放后核对持续召唤物。
- **建议的验证顺序**　先跑 [EditMode、PlayMode](Verification.md)，再运行霓虹断层 → 构建 Windows 版本。用 `Builds/Signal/NeonRelay.exe -signalVerify` 检查默认远征，`Tools/SmokeSignal.ps1` 检查全部 Windows 路径，`Tools/ProbeRelay.ps1` 复测断线、回看和复赛。工具写入的临时产物在 Builds 与 Logs。交付压缩包用 `Tools/PackageSignal.ps1` 创建。

### Windows 退出检查

在含 2D Animation 13.0.4 的版本中，Windows 进程会在输入系统 Shutdown 后报告一次 `GarbageCollector disposing of ComputeBuffer`。包内的 `GpuDeformationSystem.CreateFallbackBuffer` 注册成了场景加载回调。当前工程使用自绘角色和动作时间轴，未引用 SpriteSkin 或该包的运行时类型。

用同一份 Assets 做独立构建，在依赖表仅移除 `com.unity.2d.animation` 后，初始化清单不再含这项回调。对照高危线四场的结束刻、生命和伤害相同，退出警告消失。工程现在使用这份依赖表。Aseprite、PSD 导入和 Unity 的 Animation 模块仍在。将来若需要 SpriteSkin，可通过 Package Manager 加回 2D Animation，并重新核对退出日志。

### 回到某个设计阶段

以下为 `feature/neon-relay` 上的历史节点。工作分支保留了每个阶段的代码、配置和当时的测试。要单独比较旧版本，请在新的文件夹中检出，避免覆盖正在调的资源。

| 提交 | 核对内容 |
| --- | --- |
| `d170d12`、`985addf` | 玩法设计、120 Hz 模拟、格挡与双槽 |
| `7f900d5`、`4aa3684` | 时间轴、编辑技能段和敌人 |
| `2cf9c73`、`535babc`、`19cecb2` | 房间、局间规则、复赛、邀请和连接记录 |
| `154c14d`、`31625a8` | 按拍编排镜头，绑定远征入场和胜利 |
| `36c4042`、`b53fb8d`、`404de8c` | 双席位结算对称、刀击动作与打击反馈调节 |
| `4409198`、`a9e7719`、`f5d847e` | 灰格提示、变招与接刀、选牌动画 |
| `edfd1c8`、`cc5b733` | 退出资源复核、变招批量验证工具 |

在仓库根目录运行以下示例可把当前版本保留在原处，另开一个独立目录对照卡牌动画改动前的版本。目标目录需尚未存在。

```powershell
git worktree add --detach ..\RelayBeforeDeal a9e7719
```

若只有本地备份，可用 `git bundle verify` 在现有仓库中检查备份。独立恢复时使用 `git clone --branch feature/neon-relay`，后面跟 bundle 路径及新目录。Git 备份只包含受版本控制的内容，不含 Builds、Logs、Library 和个人存档。

## 第一版原型的历史记录

以下内容仅适用于 `-classic` 和 `-relayVerify` 对应的原型与当时的构建。当前工程入口、程序集、配色、按键、验证路径和测试数量以上方说明及[最新验证](Verification.md)为准。

## 01　工程基线

Unity 6000.3.10f1，URP 2D，Input System，Windows x64。开发分支 feature/neon-relay。

运行时分成四个程序集。Neon.Data 定义共享配置，Neon.Model 管理战斗规则和局内进度，Neon.View 读取状态绘制画面并消费表现事件，Neon.Controller 把输入翻译成指令并推进模拟。Editor 和 Tests 只在编辑器中加载。

战斗数据库位于 Assets/Game/Resources/Neon/CombatBook.asset。首次配置提供 12 个技能、6 张初始牌和 4 个敌人模板。工具只在资产缺失时初始化，不会以默认值覆盖设计师保存的资产。

验证记录：Unity 批处理成功导入、编译、创建并校验数据库。构建和日志保留在被忽略的 Builds、Logs 目录。

## 02　战斗、编辑器与节奏

玩家优先选择简约几何图形与动作响应。视觉原型采用浅色坐标纸、深色轮廓、青绿色玩家与红色危险区。暂缓完整像素插画，运行时不需要任何外部图片。

战斗以最多 1/120 秒的子步结算。判断命中时使用逻辑格位，角色移动时由表现层对前后格插值。连斩取消由命中时间、取消点与输入缓冲共同决定。技能事件独立于普通攻击，取消后不再执行未来的事件。命中停顿冻结战斗计时，表现仍然推进。

Unity EditMode 测试通过，包含 20 个回归用例与 BalanceReport。设计器工具已通过真实配置与模拟数据的校验。见 [手感和技能配置](Designer.md) 与 [模拟方法](Balance.md)。

## 03　倾斜平台和动作表现

- [BattleLens](../Assets/Game/View/BattleLens.cs) 在 1600 × 900 设计坐标系中对两座平台使用同一个透视投影。近边与远边的宽度比为 `1 / (1 - 0.236 × perspective)`。默认约为 1.31。纵深只改变画面，战斗逻辑依旧使用各自的 16 位掩码。同一行的中心在两端高度相同。
- [Platform](../Assets/Game/View/Platform.cs) 绘制分层远景、高架面板、投影和灯带。[Arena](../Assets/Game/View/Arena.cs) 把预警贴在地面，按远近绘制角色。站位信息与手牌留在固定界面层。[Kinetics](../Assets/Game/View/Kinetics.cs) 消费命中事件，控制刀光轨迹、震动、弹壳、冲击环和跳字。
- 镜头跟随使用按真实时间计算的指数插值。命中增幅由事件强度决定，缩放最多 3.6%。[Ink.shader](../Assets/Game/Resources/Neon/Ink.shader) 在战场绘制完成后叠加暗角和扩散波，随后再绘制操作栏。镜头投影与后处理可分别停用。字体从本机中文字体创建，独立字形网格以屏幕像素对齐。
- 鼠标使用上一帧已显示的投影做逆变换。左键移动或挥刀，右键冲刺或射击。移动优先处理显式按键，长按连移不会抢占缓存里的技能。相同时间点的首个目标与最近目标在第一段结算前选定，避免击杀后把状态转移到另一单位。
- 26 种战斗与菜单短音效由 [RelayAudio](../Assets/Game/View/RelayAudio.cs) 在本地合成，10 路声源复用。没有绑定外部音乐或角色素材。

## 04　复测方法

1. 在 Test Runner 的 EditMode 中运行 Neon.Tests。命令行使用 `-runTests -testPlatform EditMode -assemblyNames Neon.Tests`。本轮 30 项通过，含显式 144 局平衡模拟。静态投影、镜头极值和逐格鼠标反算由 ProjectionTests 覆盖。
2. 在 PlayMode 中运行 Neon.PlayTests，或执行 `-runTests -testPlatform PlayMode -assemblyNames Neon.PlayTests`。本轮 1 项通过。测试载入 SampleScene，绑定实际配置，临时创建对角线双段技能，核对伤害、地面、假人重置及返回标题。
3. 构建前自动调用 DesignerChecks.Run，检查掩码、复制、重命名、手感还原、镜头范围与主数据库。构建失败时查看第一条编译或着色器错误。批处理入口为 `-quit -executeMethod Neon.Editor.ProjectTools.Build`。
4. 运行 `Builds/Windows/NeonRelay.exe -relayVerify`。该模式会先预览裂界、以 Unity 虚拟键盘同帧按下并放开 D、J、U，然后通过战斗指令跑完四战，在改装车间强化技能。查看日志中的 RELAY_LAB_OK、RELAY_INPUT_OK 与 RELAY_END Victory。Verification 中的截图来自独立的相机渲染目标，便于隐藏窗口验证，设计器后来加上的 IMGUI 自定义图标需要在实际窗口复查。
5. 交付前在前台切到训练场，分别试按三次 J、按住 K、用 U 或 I 出牌，再按 G 练闪避。记录键盘、显示刷新率和速度倍率。脚本模拟无法替代真人手感评价。

### Windows 验证记录

在 1600 × 900 下运行自动验证，裂界命中两只假人，共 200 伤害。D、J、U 三次短按均触发，正常路线击破 8 个目标、完美闪避 7 次、出牌 40 次后通关，进程退出码为 0。不同随机种子、帧率和版本的计数可以不同。截图见 [首领战](Battle.png)。

退出时 Unity 日志出现一次 `GarbageCollector disposing of ComputeBuffer` 警告。战斗代码没有直接分配 ComputeBuffer。当前尚未定位警告来源，复查时建议用 Unity Profiler 区分关卡切换期间的资源使用与进程退出时的清理。
