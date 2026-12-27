# 霓虹断层 · NEON RELAY

在四场战斗中穿过赛博都市。贴到前排挥刀回能，用技能改变敌区地面，在预警即将命中时冲刺。浅色几何角色悬在两块高架平台上，预警贴地，攻击沿同排传递。战斗和编辑器均可离线使用。

![天枢之巅 · 首领狂暴阶段的棋盘预警与近战连斩](Docs/Battle.png)

## 在 Unity 里运行

使用 Unity **6000.3.10f1** 打开项目，打开 [Assets/Scenes/SampleScene.unity](Assets/Scenes/SampleScene.unity)，按 Play。主场景里的 Neon Relay 挂有控制器，并引用 [CombatBook.asset](Assets/Game/Resources/Neon/CombatBook.asset)。窗口建议使用 16:9，其他尺寸自动留边。

菜单 **霓虹断层 → 战斗设计器** 打开中文工具。可以从「技能工坊」直接运行假人预览，或在「对战参数」暂存一组手感，修改后立即互换对比。**设计器编辑的是项目资源，停止 Play 不会自动还原。** 保存前使用校验中心检查数据。

## 第一局

1. 在标题选择「训练场」，轻按 D 向前一格，点按 J 三次。第一、二段命中后可以接下一刀，第三段后摇较长。观察前两列地面的小短线，站在这里可以贯穿同排，第三刀还会扫过邻排。
2. 按 U 或 I 出牌，右侧技能槽不必按顺序打出。能量自动恢复，刀击命中也能回复能量。按 Tab 可查看详细效果，按 T 重置假人。
3. 在训练场按 G 让假人发出一次无伤预警。观察脚下预警条，出现深色菱形后，按住 W 或 S 并按空格。完美闪避会立即重置冲刺冷却并返还一点能量，累计两次后下一张牌免费并增幅。接近墙时朝墙冲刺可原地闪避。按 Esc，选择「返回标题」再「开始突围」。
4. 选择普通路线可以补血，危险路线有更强的敌人与模块奖励。第二战结束后可在车间花信用点强化、删牌或修复。首领半血后加速，注意观察格子形状。

| 操作 | 按键 |
| --- | --- |
| 移动、连续移格 | WASD 或方向键 |
| 冲刺 | 方向 + 空格或左 Shift。无方向时优先向右 |
| 刀击、远射 | J 逐次轻按，K 按住连射 |
| 使用两张手牌 | U、I |
| 洗牌 | R，打出至少一张后可提前洗牌，双槽用尽自动洗牌 |
| 暂停、查牌、音效 | Esc、Tab、M |
| 无伤预警、重置假人 | 训练场内按 G、T |
| 选项 | 鼠标点选，或方向键与 Enter。数字键可直接选对应项 |

也可以用鼠标独立操作。在己方区域左键朝目标走一格，右键朝目标冲刺。点击斜向格时沿距离更远的一轴移动，同距优先上下。在敌区按左键挥刀，按住右键连射，方向由自己的站位决定。手牌、洗牌、查牌、暂停和训练场预警、重置提示都可以直接点。

战败或返回标题会结束本局。装备、强化和删牌只在本局生效，不会修改配置资产。标准速度较难时，在暂停菜单切换至 0.75 倍练习速度。

## 调整俯视角和冲击反馈

打开「战斗设计器 → 对战参数 → 俯视镜头与后处理」。默认透视强度下近边比远边宽约 31%，射击始终水平。透视设为 0 可以回到等宽的正交格子。移动跟随、重击推近和动态暗角可以分别关闭。需要完全固定画面时，请同时将「命中反馈」中的震动强度调到 0。数值不会影响伤害范围和闪避窗口。

## 二次开发

- [战斗设计器说明](Docs/Designer.md) 从复制「裂界」开始做一招对角线技能。可调整事件顺序和时间、上色、绘制掩码、挂载自定义图标与音效。
- [架构和开发记录](Docs/Development.md) 解释模块边界及测试方式。[平衡测试](Docs/Balance.md) 列出了脚本条件、结果和局限。
- 新技能由现有事件组合时无需写 C#。需要新的效果类型时，请扩展 [CombatBook.cs](Assets/Game/Data/CombatBook.cs) 枚举末尾、[Skills.cs](Assets/Game/Model/Skills.cs) 的执行逻辑、编辑器中文映射与校验、[Kinetics.cs](Assets/Game/View/Kinetics.cs) 的表现及对应测试。不要重排已序列化的枚举。
- 战斗使用新 Input System。改默认操作请看 [RelayController.cs](Assets/Game/Controller/RelayController.cs) 中的 BattleKeys，并同步 [Interface.cs](Assets/Game/View/Interface.cs) 的提示。

## 构建

使用 Unity 菜单 **霓虹断层 → 构建 Windows 版本**，运行输出目录中的 `Builds/Windows/NeonRelay.exe`。分发时保留 Unity 生成的运行库和数据目录，跳过 Verification 和名称带 DoNotShip 的文件夹。Git 管理源代码、配置、文档和场景。自动化测试位于 [BattleTests.cs](Assets/Game/Tests/BattleTests.cs)、[ProjectionTests.cs](Assets/Game/Tests/ProjectionTests.cs) 和 [SceneTests.cs](Assets/Game/Tests/Runtime/SceneTests.cs)。

可选命令行参数 `-relayVerify` 会在独立运行的 Windows 版本中自动演示假人试招及一轮路线，并把相机画面记录到可执行文件同级的 Verification 文件夹。该模式用虚拟键盘检测单帧短按，再用模拟指令通关，全程静音。硬件延迟和音质仍需真人实测。正常游玩无需添加参数。
