# 霓虹断层  /  NEON RELAY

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
