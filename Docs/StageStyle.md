# 战斗表现库

用 **霓虹断层 → 战斗表现** 调整各场景的画面。曲线、分段时间和标记仍由[动效时间轴](Motion.md)维护。表现库只记录各场景的数值、色彩与动效 ID。修改画面不会改变战斗刻、攻击范围、伤害、格挡窗口或技能点结算。

## 第一次使用

1. 打开「战斗表现」，点工具栏的「默认库」。首次使用会创建 `Assets/Game/Motion/Resources/Neon/StageStyleLibrary.asset`。已存在时直接打开。也可选中表现库资产，在检查器中打开编辑器。
2. 在左边选天际线、环线月台、数据高架、天枢之巅、练习或对战。项目内的六个场景已经分别调校。练习把震屏限制在 2 像素，对战把拖尾缩短到 140 毫秒，首领区则抬高入场距离与点数弓高。全新空库和重置操作使用下表的统一初值。远征地区与扇区编号 0 至 3 一一对应。
3. 在右边「画面参数」调整滑块。各组右上角的「预览」可以单独看战斗盘、命中或技能点。中间的下拉框还提供开场、弹反、结算、场景切换和卡牌动作。
4. 选「连播」观察整段反馈。拖动时间尺可暂停定位，点「重播」从头检查。支持四档速度、循环及减弱模式。预览舞台按比例示意，使用同一动效采样器，不加载游戏场景或提交操作。单项演示末尾留有短暂停顿。
5. 需要把当前场景复制给其他地区时，勾选左下方的目标，选择「参数及动效」「仅画面参数」或「仅动效绑定」，再点「同步到选中场景」。一次同步可一次撤销。各场景之后仍可分别修改。
6. 点「保存表现库」。修改会即时写入内存中的资产并标为已修改。撤销和重做均可用。重新导入或切换项目之前应先保存。

想调出更稳的命中镜头时，可以选「命中」，将「最短间隔」在 100 与 180 毫秒之间切换。两次示范命中相隔 115 毫秒，后一档只保留第一次镜头冲击，第二次仍有刀弧与命中碎片。再打开「减弱」核对无震动时的可读性。

## 参数范围

编辑器中的时长显示为毫秒。运行时所有时间参数以秒计，像素基于 1600 × 900 的设计画面。

| 项目 | 运行时字段 | 初值 | 范围与含义 |
| --- | --- | --- | --- |
| 我方场地 | `heroColor` | #68C3FF | 区域底色、边线和平台装饰 |
| 对方场地 | `enemyColor` | #FF4658 | 独立于攻击预警色 |
| 浮动幅度 | `bobAmplitude` | 2.2 | 0–10 像素，另叠加 30% 小波动 |
| 角频率 | `bobFrequency` | 1.45 | 0–6 弧度/秒，设为 0 关闭浮动 |
| 入场位移 | `entryTravel` | 28 | 0–90 像素，按战斗盘 Y 轨道与 28 的比例缩放 |
| 角色大小 | `actorScale` | 1 | 0.65–1.3 倍，较大时注意检查第一排与首领的留白 |
| 碎片密度 | `fragmentDensity` | 1 | 0–2.5 倍，单次最多 64 枚 |
| 碎片长度 | `fragmentLength` | 1 | 0.25–2 倍 |
| 刀弧宽度 | `arcWidth` | 1 | 0.25–2 倍 |
| 拖尾时长 | `trailSeconds` | 0.19 | 40–600 毫秒，空挥和普通移步使用较短拖尾 |
| 镜头冲击间隔 | `impactGap` | 0.18 | 0–800 毫秒，只限制镜头重新触发 |
| 震幅上限 | `shakeLimit` | 6 | 0–6 像素，设为 0 关闭震动 |
| 技能点弓高 | `pointHeight` | 33 | 0–180 像素，按点数 Y 轨道与 33 的比例缩放 |
| 技能点侧移 | `pointSide` | 0 | −180 至 180 像素，负值向左，正值向右，行程过半时达到最大 |

## 替换动效

在「动效时间轴」复制预设并指定新 ID，保存后回到「战斗表现」，选择「刷新动效」。在「动效绑定」为对应事件选时间轴，点击行内「预览」检查。单行「默认」只恢复该语义的原始 ID。「恢复本场景全部默认值」同时重置当前场景的画面参数和动效。

| 事件 | 默认 ID | 建议保留的轨道或标记 |
| --- | --- | --- |
| 战斗盘入场 | `board.enter` | 四个分件，Y、Alpha、Glow |
| 开场标题 | `battle.open` | Y、Scale、Alpha、Glow |
| 命中 | `hit.critical` | Shake、Zoom，尾帧回中 |
| 完美格挡 | `guard.perfect` | Scale、Alpha |
| 技能点 | `point.gain` | Progress 从 0 到 1，Y 从 0 抬起再回 0，Scale 控制亮点大小 |
| 结算 | `battle.result` | Alpha、Zoom、Progress、Trail |
| 场景切换 | `scene.wipe` | Alpha 完全遮盖时放置 `cover` 标记，结束时透明。缺少标记时控制器在片段结束时切换 |
| 候选牌飞入 | `card.deal` | 三个分件，Progress、Y、Scale、Alpha |
| 手牌补入 | `card.draw` | X、Y、Scale、Alpha |
| 悬停 | `card.hover` | Y、Scale、Glow |
| 选中确认 | `card.confirm` | Progress、Y、Scale、Alpha、Trail |

场景和语义各自以唯一键识别，多个事件可以共用同一个目标 ID。ID 区分大小写。保存前检查缺项、重复、未知键、缺失动效、超范围数值和非有限数。可用「整理缺项与重复项」保留最先出现的场景、为每个语义保留首个有效绑定，并补齐缺项，整理前有确认且可撤销。数值问题请按提示逐项修正。使用自定义副本时，默认运行时仍读取标准资源路径。

## 运行时

运行时程序集为 `Neon.Motion`，命名空间为 `Neon.MotionLab`。在当前项目里，可以从场景内的 `RelayController.PulseGame` 直接取得活动播放器。以下示例采样一段格挡动画，供自定义特效使用。调用只创建播放句柄，实际战斗的格挡判定由模型完成。

```cs
var game = relayController.PulseGame;
var stage = game.BoardView;
int handle = stage.PlayCue(MotionIds.Parry, delay: 0, strength: 0.9f);
// 在渲染时读取这份独立的采样结果。控制器已在每帧调用 Tick。
var frame = game.Animations.Sample(handle);
```

以下是独立使用方式，每帧只推进一次。

```csharp
var styles = StageStyleLibrary.Load(motion);
StageStyle style = styles[StageScene.Practice];
int board = motion.Play(style.Id(MotionIds.Board));
string gain = style.Id(MotionIds.Point);
int point = motion.Play(gain);
float duration = motion.Duration(gain);

float lift = style.Lift(seconds, row, side, motion.Sample(board, row), motion.ReducedMotion);
var location = style.PointPath(origin, slot, motion.Sample(point), motion.ReducedMotion);
int count = style.Fragments(9, motion.ReducedMotion);
```

- 远征用 `styles[(StageScene)sector]`，练习与对战分别用 `StageScene.Practice` 与 `StageScene.Duel`。显式传入自定义资源可用 `new StageStyles(asset, motion)`。 
- 有效配置返回资产里的当前对象，滑块及复制会修改同一实例。数值在视图下次读取时生效。更改绑定影响后续播放，已有句柄保留原动效。场景切换后重新索引。资源重导入、撤销导致对象重建或切换播放器时，重新加载并选择场景。新建时间轴 ID 后应重建播放器以更新索引。
- 调用 `library.Error(motion)` 可进行完整检查。未传播放器时只检查结构、数值与 ID 格式。缺少资源、场景缺失或重复、数值非法时，运行时索引为受影响场景提供独立默认值。目标 ID 不存在或语义缺失、重复时，单条绑定回退到原语义对应的内置 ID。
- `ReducedMotion` 下战斗盘零位移、技能点直达槽位、碎片数为零。继续通过 `MotionPlayer` 限制单组时长并关闭震动、镜头缩放及位移。场景参数和绑定都不会修改战斗模型。
- 批处理入口为 `-executeMethod Neon.MotionLab.Editor.StageStyleTools.EnsureDefaults`。已有表现库不会被覆盖。路径被其他文件占用时会报错并停止创建。此命令不会修改动效库。EditMode 测试类为 `Neon.MotionLab.Tests.StageStyleTests`。
