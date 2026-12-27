# 舞台编排

`StageSequence` 把一组已有动效和战场调度放到同一条节拍时间轴上。它适合进场展示、角色亮相、练习演示等短时画面。按需从代码构造，或保存为独立的 `StageSequenceAsset`。普通编排由调用方触发。远征另有两个自动编排槽，按场景配置入场和胜利演出。

## 在编辑器中试播

1. 打开 **霓虹断层 → 舞台编排**，点击 **新建编排**，在项目内选择文件夹。新文件会带有可直接试播的「开场 · 轨道对接」，重名时使用新路径。也可以通过 **Create → 霓虹断层 → 舞台编排** 创建，再从检视器打开。
2. 点击 **播放**。从工具栏切换六个场景、播放倍率、循环与减弱动态。点击时间轴上方刻度定位，点击片段回到起拍。
3. 点击 **添加片段** 添加到当前时刻，或从选中片段右侧点 **顺接副本**。后者按当前片段的结束拍点放置新片段。拖动片段按八分之一拍吸附，按住 Alt 自由移动，也可在右侧输入起拍和拍长。相同起拍表示并行。顺接和复制都只是一次编辑，后续修改原片段不会移动副本。
4. **聚焦格子** 和 **逐排升降** 默认跟随调用方传入的目标。点击小舞台选格即可测试不同目标。取消 **跟随调用目标** 后，点击格子会写入选中片段的固定位置，可撤销。
5. 检查底部校验信息，点击 **保存**。旧动效或场景绑定的修改可在返回窗口后刷新。预览只在编辑器的局部播放器中运行。普通动效使用标题、格子和光点示意，最终内容和尺寸由调用方绘制。

| 类型 | 引用 | 播放结果 |
| --- | --- | --- |
| 动效 | 动效 ID 或场景语义，如 `battle.open` | 通过片段键读取 `MotionFrame`，可并行取样多个片段和分件 |
| 聚焦格子 | 场景默认或指定时间曲线 | 朝指定格轻移镜头，再平滑回到原位 |
| 推进镜头 | 场景默认或指定时间曲线 | 围绕战斗盘中心推进并恢复 |
| 逐排升降 | 场景默认或指定时间曲线 | 从指定侧、指定行发出波浪 |

普通动效的 ID 按 `StageStyle.Id` 解析，场景没有覆盖时可以直接使用自定义动效 ID。镜头与升降显式指定的 ID 只读取该动效的行程通道，留空沿用场景绑定。编排 ID 用于识别数据，片段键用于取样。多个片段可以引用同一个动效 ID，但键必须分别命名。

## 给远征配置自动演出

打开 **霓虹断层 → 战斗表现 → 战场调度**，在左侧选择一个远征场景。每个场景有「远征入场」与「远征胜利」两个独立资产槽。练习和对战没有自动编排槽。

| 触发时刻 | 默认演出 | 时长与限制 |
| --- | --- | --- |
| 首领入场 | [天枢合轨](../Assets/Game/Motion/Resources/Neon/BossArrival.asset) 在首领所在行发出波浪，向首领聚焦并小幅推进，敌方上下边轨同时合拢 | 405 毫秒，入场上限取 420 毫秒与实际开场动效时长的较小值 |
| 普通遭遇入场 | 保留一次短波，自动裁入开场时段 | 不超过入场上限，开场不足 120 毫秒时略过 |
| 远征胜利结算 | [信号回流](../Assets/Game/Motion/Resources/Neon/JourneyClear.asset) 镜头返回主角，波浪从我方展开，两侧蓝色边轨向中线汇聚 | 670 毫秒，胜利上限 720 毫秒 |

- **自定义编排** 接受 `StageSequenceAsset`。指定入场资产后该地区每场远征战斗都将使用它，包括普通遭遇。指定胜利资产只影响己方获胜的结算。清空对象字段回到默认行为。
- **清除并停用** 清掉该槽的引用并禁止默认演出，不会删除资产。**恢复默认** 重新启用继承。**关闭自动演出** 不会删除两个槽里已有的配置。编辑后点击 **保存表现库**。
- **编辑与预览** 打开当前生效的资产。未指定时会打开项目附带的示例。想只改一个地区时先在项目视图中复制示例，再将副本拖到该地区的槽中。多场景同步里的「仅动效绑定」及「参数及动效」会复制远征槽的引用和停用状态。多个地区共用一份资产时，编辑资产会影响所有引用它的地区。
- 两份示例位于 `Assets/Game/Motion/Resources/Neon`。旧表现库没有这两个字段时，运行时按上述规则读取示例，不会改写原有表现库。若入场绑定无效或超时，运行时跳过该编排，不会延长原有输入锁定时间。
- 自动触发只针对当前实战的 `Mode.Journey`。立即进入、回放、临时接手、练习、对战、减弱动态或关闭自动演出时不会触发。开场播放结束或战斗开始推进时立即结束残余入场演出。切换场景、再次开战和进入结算都会清理原有编排。失败或平局沿用原本结算表现。

### 为边轨提供动效

自动编排中的普通动效键 `rails` 驱动战斗盘上下边沿。行程控制归拢进度，透明度控制亮度，高亮控制线宽。建议行程从 0 连续走到 1。入场时绘制敌侧边轨，胜利时绘制两侧边轨。图层排在角色、预警和标题之前。没有此键时，导演镜头与升降照常执行。手动编排仍由调用方自行绘制普通动效。

## 在战斗画面调用

在 `Playfield.Begin` 之后、结算前调用一次。战场镜头和波浪会直接应用。普通动效通过片段键取样，调用方决定画哪些元素，因此不会意外重复播放游戏自己的开场标题、发牌或奖励逻辑。

```csharp
using Neon.MotionLab;
using Neon.Pulse;

public sealed class Arrival
{
    readonly StageSequence fallback = StageSequence.Intro();
    int handle;

    public void Show(Playfield field, StageSequenceAsset asset, int cell, bool right)
    {
        var take = asset ? asset.sequence : fallback;
        handle = field.PlaySequence(take, cell, right, .8f);
    }

    public bool Title(Playfield field, out MotionFrame frame)
    {
        frame = MotionFrame.Rest;
        return field.IsSequenceActive(handle) &&
               field.TrySequenceFrame("heading", out frame);
    }

    public void Hide(Playfield field)
    {
        field.StopSequence(handle);
    }
}
```

通过 `PulseGame.BoardView` 获取当前 `Playfield`。若以 `Resources` 加载，把资产放进自己选定的 Resources 子目录。假设路径为 `Assets/Game/Motion/Resources/Neon/Arrival.asset`，调用 `UnityEngine.Resources.Load<StageSequenceAsset>("Neon/Arrival")` 即可。也可直接把资产传给 `field.PlaySequence(asset, cell, right)`。

- `right` 表示屏幕右侧。格号为 0 至 15，从上到下共四行。每侧同一行中，0 列靠后，3 列靠近中央。
- `PlaySequence` 返回本次播放的正整数句柄。战斗尚未开始、已结算或输入无效时返回 0，并保留已有播放。合法新编排会立即替换上一条。需要诊断失败原因时调用 `take.Error(field.Style, game.Animations)`。
- `SequenceActive` 表示是否有正在播放的编排。用 `IsSequenceActive(handle)` 区分不同调用方。停止旧句柄不会打断替换后的新编排。
- `TrySequenceFrame(key, out frame, part)` 在对应动效的播放区间内返回真，第三个参数默认为 0。分件单独结束时 `frame.Done` 可先变为真。只需读取帧时可用 `SequenceFrame(key, part)`。起拍前、整个片段结束后、片段键不存在或片段是导演调度时返回 `MotionFrame.Rest`。
- `StopSequence(handle)` 停止动效取样与后续片段，已经开始的镜头最多缓冲 0.1 秒。传入 `immediate: true` 立即复位。无句柄的 `StopSequence(true)` 适合换场清理。只取消编排自己的导演任务。
- 游戏已在 `Playfield.Render` 中随画面推进，在新战斗开始及结算时清理。回放冻结时编排也冻结。不要额外推进同一导演或播放器。

## 完全用代码编排

```csharp
var take = new StageSequence
{
    id = "practice.light",
    title = "练习 · 目标锁定",
    bpm = 120,
    steps = new()
    {
        new() { key = "look", action = StageAction.Focus, beats = .9f },
        new() { key = "zoom", action = StageAction.Push, beats = .7f, strength = .55f },
        new() { key = "plate", motion = MotionIds.Panel, at = .25f },
        new() { key = "pulse", motion = MotionIds.Focus, at = .5f },
        new() { key = "echo", action = StageAction.Wave, at = .75f, beats = 1.1f,
                follow = false, right = true, cell = 7 }
    }
};
int handle = field.PlaySequence(take, cell: 5, right: false);
```

`at` 为起拍，`beats` 为拍长。每拍秒数为 `60 / bpm`。120 拍每分钟下，第 0.5 拍对应 0.25 秒，时间轴从第 0 拍开始。拍长为 0 时使用原动效总长，包含分件间隔，或沿用导演各类型的默认秒数。指定拍长将按比例拉伸整段曲线。更换场景绑定或调整 BPM 后，可检查原时长片段与按拍设置的片段是否仍然对齐。

若自行搭建离线预览，可用 `new StageSequencePlayer(motion, director)`，调用 `Play(take, style, cell, right)`，每帧先 `Advance(dt)`，再且仅调用一次 `director.Tick(dt)`。通过 `Time`、`Duration`、`TrySample` 读取进度与样本。`Advance` 不会推进共享的 `MotionPlayer`。编排取样走现有的 `MotionSampler`，无需占用普通播放槽，也不会触发或消费动效里的标记。

## 限制与安全

- 每条编排最多 32 个片段，总时长不超过 60 秒。每分钟 30 至 300 拍。单段和整体强度均为 0.001 至 2。编排与片段 ID 允许英文字母、数字、点、短横线和下划线，最长 64 个字符。
- 每次导演调度持续 0.12 至 2 秒。同类起点相隔至少 0.1 秒，最多两个同时播放。播放时与已有导演任务共用六个槽，外部任务占满、帧跨过整个片段或单帧内需要超过两秒延迟时会略过该次调度。`StageSequencePlayer.MissedDirections` 统计这种情况，其他片段继续播放。
- 减弱动态保留拍点、透明度和行程，抑制镜头、波浪、位移、缩放与震动。已经跳过的导演片段不会在恢复后补发。自绘时应避免用行程值重新引入大幅移动。战斗盘波浪与聚焦仍服从 [战场调度](StageDirection.md) 的安全限幅。
- 编排只读表现数据。格挡时机、伤害、战斗进程和必要菜单切换应始终由原系统决定。它不会自动避开后续格挡窗口，建议安排在非判定时段，或由调用方提前停止。

独立测试位于 `Assets/Game/Tests/Motion/StageSequenceTests.cs` 和 `StageSequenceSlotTests.cs`。其中 `BundledAssetsImportAndRespectBothPresentationWindows` 需要 Unity Test Runner 加载两份项目资源。另见 [通用动效](Motion.md) 和 [场景表现](StageStyle.md)。

### Windows 实拍

以下两张图来自危险路线种子 24 的完整四战。首领入场时红色嵌条向中央聚拢。胜利时蓝白光从双方平台边缘回流。图中角色、舞台、特效及界面都由游戏实时绘制。

![首领开场](Signal/BossArrival.png)

![胜利回流](Signal/ReturnRail.png)
