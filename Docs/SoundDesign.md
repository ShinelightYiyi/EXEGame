# 短音效设计与接入

「霓虹断层 → 音效调音台」管理 37 种短音效。游戏启动时用固定种子、滤波噪声、包络与频率扫动生成 32 kHz 单声道短音效，缓存在内存中。没有外部资源时仍可使用全套默认音色。此系统不播放音乐，也不会更改系统音量。

## 调音台

1. 进入调音台后点击「打开默认库」。默认资产位于 `Assets/Game/Resources/Neon/RelaySoundBank.asset`。批处理也可调用 `Neon.Editor.RelaySoundWindow.EnsureDefaults()` 创建缺失的默认库，不覆盖现有资产。
2. 先调整总音量，再按提示、战斗和界面三个分组校准。选中事件后可以试听、停用、替换音色，或修改音量倍率、播放速度和最短间隔。支持按中文名称和枚举名搜索。
3. 在「提示」中依次试听白圈、红双弧和白刃。建议先用低音量，再检查单声道下能否区分节奏。预警用于提示危险已经出现，具体格挡或移位时机看战斗盘。
4. 点击「保存音效库」。加载中的音效库可直接修改分项，下一次触发时读取。总音量与分组音量在加载时用于初始化，运行中的玩家设置由游戏保存和恢复。

| 参数 | 取值及行为 |
| --- | --- |
| 总音量、提示、战斗、界面 | 0 至 1。将总音量与对应分组相乘，改动会同步到正在播放的声部 |
| 音量倍率 | 0 至 1.6，再受单声部输出上限和并发衰减约束 |
| 播放速度 | 0.75 至 1.25，同步改变时长和音高 |
| 间隔 | 以毫秒为单位，0 采用事件默认值。手动设置限制为 30 至 1000 毫秒 |
| 替换音色 | 可选项目内已有的 AudioClip，留空使用合成音。推荐使用短、无循环的效果音 |

技能段的 `Beat.sound` 优先于音效库里的同类替换，保持原速。相同自定义音频在 45 毫秒内不会重复起音。手动指定的事件间隔同样生效。系统只释放自行合成的短音效与创建的声部，保留用户的原始音频资源。调音台通过 Unity 编辑器的试听接口播放临时副本。自定义音色的试听最多取前 3 秒，需要音频数据已解压并加载。该限制只影响编辑器试听。

## 事件选择

| 事件 | 声音与触发规则 |
| --- | --- |
| 白圈 `WarningBasic` | 一次圆润的金属脉冲 |
| 红双弧 `WarningRed` | 两次短促脉冲，起点相隔 64 毫秒 |
| 白刃 `WarningWhite` | 连续的金属擦响，提示需要移位 |
| `Point`、`PointsFull`、`UltimateFull` | 区分普通技能点收入、技能点已满和终式蓄满 |
| `Parry` | 完美格挡的短促碰撞和收束尾音，普通格挡沿用 `Ready` |
| `Draw`、`Deal`、`Confirm` | 区分单槽补牌、多张候选牌展开和选牌确认 |
| `Transition`、`Victory`、`Defeat` | 短风切、胜利与失利。经典版保留原有的 `Clear` |

对战预警只消费真实的 `PulseEvent.Warn`，并核对预警刻、到达刻、发起方、目标区域与已消解目标。施放起手不会提前播放警告。单人模式忽略自己的攻击提示；同机模式可同时提示两侧。多个不同威胁在同一刻出现时，优先级依次为白刃、红双弧、白圈。空区域、已经消解的攻击和零值伤害不会生成相应提示。

每个实例拥有 10 个声部，最后两个位置为高优先级反馈保留。高优先级声音可打断低优先级声音。播放预警期间，新触发的低优先级声音自动减弱。重复事件使用音频设备时钟限流，设备时钟重置后会清理旧状态。静音会立即停下所有声部，取消静音后不补播旧事件。

## 代码调用

在主线程复用已有的 `RelayAudio` 实例。初始化、持久化玩家设置与释放由宿主管理。

```csharp
var audio = new RelayAudio(host);
audio.SetVolumes(master: .8f, warning: 1f, combat: .75f, ui: .6f);
audio.Play(SoundCue.Deal);
audio.Play(SoundCue.Confirm);
audio.Play(SoundCue.Transition);
audio.Play(won ? SoundCue.Victory : SoundCue.Defeat);
```

四个音量属性分别是 `MasterVolume`、`WarningVolume`、`CombatVolume` 与 `UiVolume`。旧的 `Muted`、`Click()`、`Play(Feedback)` 和 `Dispose()` 保持可用。`UseBank(profile, resetMix: false)` 可替换配置而保留玩家音量。`resetMix: true` 读取新库的默认混音。传入空库时恢复内置音色。

每个模拟刻结束后按顺序转发战斗事件，保留完整的事件列表以便判断同刻威胁。每个事件只交给一条路由，避免重复播放。

```csharp
foreach (var e in fight.Events)
    audio.PlayPulse(e, fight, localSide, both: sameKeyboard);
```

训练场使用 `Fight.Preview` 直接排队时，若下个模拟刻会清空当前通知，可只处理刚追加的即时预警。延迟预警继续走常规事件循环。

```csharp
int first = fight.Events.Count;
fight.Preview(actor, skill);
audio.PlayPreviewWarnings(fight, localSide, first);
```

`PlayWarning(AttackKind)` 只适用于已自行确认实际警示开始的调用方。已经交给 `PlayPulse` 的预警无需再手动触发。

自动化测试见 `Assets/Game/Tests/RelayAudioTests.cs`。测试覆盖事件配置、短音效长度和峰值、单声道预警差异、重复限流、时钟重置、经典版路由与实际警示刻。

![分组音量控制](Signal/Mixer.png)
