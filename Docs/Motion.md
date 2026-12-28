# 通用动效时间轴

动效负责画面。战斗命中、扣费、得点、加入牌组与换场事务仍由模型和控制器提交。编辑器拖动时间线、回放和跳过不会直接调用业务方法。

## 在编辑器内制作

1. 打开 **霓虹断层 → 动效时间轴**，点「默认库」。初次使用时生成 `Assets/Game/Motion/Resources/Neon/MotionLibrary.asset`。已有同路径资产会保留，误删的内置条目可以用「补齐缺少的默认 ID」恢复。
2. 选择左侧动效，按「复制」建立独立条目。显示名可以用中文，调用 ID 区分大小写，允许英文字母、数字、点、短横线和下划线。已有调用依赖原 ID，建议只改中文显示名。切换对象栏可以编辑其他库。
3. 在右侧填写单件时长、分件数量和间隔。编辑器显示毫秒，运行时接口使用秒。三张牌各用 180 毫秒，彼此错开 55 毫秒，总长是 290 毫秒。时间轴显示首件片段和全组标记，预览舞台会演示错开的牌与平台。
4. 「＋片段」添加属性变化，拖动色条整体平移，拖右缘改时长，按住 Alt 暂停 5 毫秒吸附。「顺接」从选中片段的终点继续同一通道，默认回到起值。不同通道同时生效。同一通道不能重叠，留白期间保持前一个终值，开始之前保持首个起值。
5. 缓动可选线性、平滑起止、快速到位、加速进入、回弹或自定义。自定义曲线横轴为片段进度，纵轴为起终值之间的插值。建议首尾键放在 (0,0) 和 (1,1)，引擎强制精确的起终值。局部允许过冲。
6. 点击时间尺或拖动游标查看舞台与数值，切换四档速度、循环、减弱。舞台使用示意几何，未知 ID 以卡片显示。所有通道的首件采样值都可在舞台下方核对。测试后点「保存动效库」。编辑支持撤销和重做。字段正在改动时资产会被标为已修改，请修复验证提示后再保存项目。
7. 点击「＋标记」在游标处创建提示节点，可拖动小方块。全段最多 32 个同名不重复的标记。时间基准是整组起点，分件错开不会重复发送标记。

## 接入

引用运行时程序集 `Neon.Motion`，调用方持有一份 `MotionPlayer`。每帧只推进一次。以下代码用于一个持续存在的界面对象。

```csharp
using Neon.MotionLab;

sealed class Wipe
{
    readonly MotionPlayer player = new MotionPlayer();
    int handle;
    public bool Covered { get; private set; }
    public void Begin()
    {
        player.Stop(handle);
        Covered = false;
        handle = player.Play(MotionIds.Scene);
    }
    public float Update(float dt, bool skip)
    {
        if (skip) player.Skip(handle);
        player.Tick(dt);
        if (player.Consume(handle, "cover")) Covered = true;
        return player.Sample(handle).Alpha;
    }
}
```

- `new MotionPlayer()` 会加载默认资源。也可显式传入一个 `MotionLibrary` 或 `new MotionPlayer(clips, includeDefaults: false)`。注册时采用首个有效 ID，默认补齐缺少的内置 ID，坏条目会跳过。运行中如需替换库，请重新构造播放器。
- `Play(id, delay: 0, strength: 1, speed: 1)` 返回独立整数句柄。延迟按真实秒等待，剩余帧时间按速度进入动画。无效 ID 和 128 个槽位全部忙碌时返回 0，不抢占活动播放头。调用方应直接展示终态，不能因特效缺失而卡住流程。
- `Sample(h, part)` 从 0 开始选分件，`Done` 为该件结束，`IsPlaying(h)` 为整组未结束。完成后保留尾帧，槽位耗尽时允许复用。持久的选中、可点击与余额等状态应由控制器保留。无效句柄返回无位移、全显、原始尺寸、行程为 1 的静止帧。
- `Duration(id)` 返回应用减弱模式后的整组基础时长，不含实例延迟和倍速。总播放时间是延迟加基础时长除以倍速。暂停时不要推进时间。也可用 `MotionSampler.Sample(clip, authoredSeconds, part)` 做不触发标记的任意时间采样。
- `Marker(h, id)` 用于查询是否已到达，`Consume(h, id)` 在到达后仅首次返回真。跨帧、跳过和同一帧的多次查询都可安全使用。标记是纯数据，无反射、脚本或事件广播。不要由标记直接结算奖励。跳过时先调用 `Skip(h)` 或 `SkipAll()`，再读取末帧和必要标记。中断时用 `Stop(h)`，退出场景用 `Clear()`，两者都会丢弃相应未取标记。
- `ReducedMotion=true` 把每组时长限制到最多 80 毫秒，抑制位移、旋转、缩放、镜头、震幅、拖尾和高亮，保留透明度、行程和标记顺序。外部用行程插值长距离飞行时也应改为直接显示落点。减弱不会改战斗时钟、提示信息和命中判定。
- 运行时强度由播放器、实例和动效相乘后限于 0–2，作用于视觉偏移。片段强度决定其值相对基准的幅度。缩放、透明度和镜头的基准为 1，其余为 0。透明度与行程始终限制到 0–1，震幅至多 6 个设计像素。

## 默认映射

| 常量 / ID | 时长 | 采样方式与标记 |
| --- | --- | --- |
| Board / board.enter | 240 ms | 4 排，每排 120 ms，间隔 40 ms。Y 从下方 28 像素回弹归位，Alpha 淡入。land |
| Scene / scene.wipe | 280 ms | Alpha 表示遮片覆盖率。100 ms 到 cover，140 ms 到 reveal |
| Opening / battle.open | 470 ms | 区域名按 Y、Scale、Alpha 和 Glow 收束。focus |
| Result / battle.result | 440 ms | Zoom 退回，Progress 牵引碎片，Alpha 呈现选择面板。gather、deal |
| Point / point.gain | 160 ms | Progress 在命中处与技能槽之间插值，另加 Y 弓高。touch |
| Critical / hit.critical | 220 ms | 读取 Zoom、Shake、Glow 和 Trail。强震由接入方每 180 ms 合并一次。release |
| Parry / guard.perfect | 190 ms | 蓝弧使用 Scale、Alpha，碎片读取 Trail。release |
| Deal / card.deal | 290 ms | 3 张错开 55 ms，按各自 Progress 散开。first、all |
| Draw / card.draw | 100 ms | 新牌从 X=96 归位，Angle 转正。land |
| Hover / card.hover | 90 ms | Y 抬起 10 像素，尾帧保持，离焦时控制器停止 |
| Confirm / card.confirm | 230 ms | 前 70 ms 压到 96%，随后 Progress 飞向角标并加 Y 弓高。fly、badge |

## 初始化和检查

Unity 批处理入口为 `-executeMethod Neon.MotionLab.Editor.MotionLibraryTools.EnsureDefaults`。只创建缺失资产，若路径被其他文件占用会安全终止。运行时无编辑器程序集依赖。Unity Test Runner 的 EditMode 中选择 `Neon.Motion.Tests`，覆盖并发错时、标记、跳过、减弱、曲线、验证和槽位复用。

## 界面与手牌

「动效时间轴」默认库里还有 6 条跨场景公用时间轴。旧库从「霓虹断层 → 补齐界面动效」补入未同名的条目。也可在时间轴点「补齐缺少的默认 ID」。二者都保留原有条目。场景已有的 11 种语义绑定继续独立工作。

| 调用 ID | 播放位置 | 实际读取的通道 |
| --- | --- | --- |
| `menu.enter` | 打开菜单、配牌、训练与结算，默认 216 毫秒 | X、Y、缩放、透明度、分隔线行程与高亮 |
| `menu.focus` | 选择项左侧菱形与短尾迹，默认 124 毫秒 | 行程、缩放、高亮 |
| `deck.trade` | 交换两张主备牌的图案，默认 245 毫秒 | 行程、Y、缩放、高亮 |
| `card.spend` | 已成功启动的手牌从原槽向上离场，默认 133 毫秒 | X、Y、缩放、透明度与拖尾 |
| `card.denied` | 点数不足时只提示被按下的费用标，默认 172 毫秒 | X、高亮 |
| `report.tally` | 结算项目计数，默认每项 360 毫秒，错开 18 毫秒 | 行程、高亮、分件数与间隔 |

[InterfaceCues](../Assets/Game/View/Pulse/InterfaceCues.cs) 由界面持有。新界面打开后，父级位移和缩放会换算回鼠标坐标。键盘导航始终使用稳定的布局矩形，子卡牌上浮或交换不会改变按键顺序。上层位移限定为横向 80、纵向 64 设计像素，缩放为 0.91 至 1.06，最低不透明度为 8%。手牌上提只影响图案。补牌、格挡和命中继续读战斗刻。减弱动态时取消图案跨槽飞行、出牌上提、指示点滑动和数字滚动。

`MotionDefaults.Catalog()` 返回完整的 17 个默认条目，`MotionDefaults.Create()` 仅返回原有 11 个场景语义，`MotionDefaults.Interface()` 返回 6 个界面条目。独立菜单可以用 `var h = player.Play(MotionIds.Panel)` 建立播放头，每次调用 `player.Tick(dt)` 后读取 `player.Sample(h)`。这些 API 不会替调用方确认选项或切换场景。

### 选牌和确认

战后选牌、选择起手和选择路线共用 [DealPose](../Assets/Game/View/Pulse/DealPose.cs)。出场读取 `MotionIds.Deal` 的横移、纵移、缩放、行程、透明度和拖尾。默认每张 180 毫秒，错开 55 毫秒。聚焦再叠加 `MotionIds.Hover`。缩放和横移共同受列宽限制，邻列抬起时仍有间隔。改大位移后若看不出差异，先检查列边界，再调整时间轴。

![战后选牌在第 170 毫秒附近的实机状态](Signal/Deal.png)

按下确认时，`MotionIds.Confirm` 控制卡面按压、收拢、透明度和飞出行程。技能徽记沿行程单独移向标题右侧，读取 X、Y、缩放、拖尾和透明度。文字保留在原列淡出。选择替换旧牌时先打开比较页。减弱动态后只淡出卡面。确认完成才写入奖励，避免动效播放期间重复收牌。

![技能徽记飞出中的实机画面](Signal/Pickup.png)
