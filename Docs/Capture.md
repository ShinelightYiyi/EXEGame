# 导出《霓虹断层》实机预览

[SignalCapture.cs](../Assets/Game/Editor/Capture/SignalCapture.cs) 在独立的 Unity 编辑器批处理进程中使用游戏的绘制、菜单、动效和战斗逻辑。相机逐帧离屏渲染，输出为 1280 × 720、H.264 Main 的 MP4。默认 30 fps 且无声，支持 60 fps 和可选的 48 kHz 立体声游戏音效。演示时长由实际流程决定，允许 18 到 28 秒。视频不依赖录制电脑的实时渲染速度。

## Windows 上导出

先关闭占用同一项目的编辑器。从项目根目录在 PowerShell 执行以下命令，可导出 60 fps 有声版。若编辑器安装位置不同，调整第一行。

```powershell
$editor = 'E:\Unity data\6000.0.28.6\Editor\Unity.exe'
$project = (Resolve-Path -LiteralPath '.').Path
$log = Join-Path $project ('Logs\Capture-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.log')
$arguments = @(
    '-batchmode', '-force-d3d11',
    '-projectPath', ('"' + $project + '"'),
    '-executeMethod', 'Neon.Editor.SignalCapture.Export',
    '-signalCaptureFps', '60',
    '-signalCaptureAudio',
    '-logFile', ('"' + $log + '"')
)
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
Select-String -LiteralPath $log -Pattern '^SIGNAL_CAPTURE_'
if ($process.ExitCode -ne 0) { throw "导出失败，请检查 $log" }
```

删除命令中的 `-signalCaptureAudio` 行即可导出无声版。`-signalCaptureFps` 可填 `30` 或 `60`，省略时使用 `30`。有声版文件名中会增加 `-sfx`。导出方法会主动关闭批处理进程。不要使用 `-nographics`，需要 Direct3D 11 和可用的图形设备。输出位置为 `Builds/Previews/NeonRelay-年月日-时分秒-毫秒-帧率fps-随机后缀.mp4`。每次导出都使用新路径。只有整段流程通过检查且编码器关闭后才会生成这个成片文件名。失败时可能留下标记为 `.partial.mp4` 的诊断文件。

## 演示内容

1. 展示标题、预设构筑和战前简报。挑战种子为 7，选择首套构筑。
2. 在天际线入场，完成完美格挡、攻击、击败与战斗结算。
3. 战后发牌，确认第一张奖励，选择普通路线进入环线月台。
4. 第二战使用积累的能量施放终式，在战后结算画面结束。

演示使用 `PulseGame.Activate` 和 `Pilot`，两个战斗分别使用决策种子 1 和 2、等级 2。每帧按固定时间调用 `PulseGame.Update`，每个逻辑刻只提供一条正常战斗指令。无额外伤害、满能量、直接击败、跳过结算或后期加速。实际招式时点会随项目配置和角色决策变化。若更新导致路线不再满足条件，请检查日志中的战斗记录。

## 音轨与同步

启用 `-signalCaptureAudio` 后，[SignalTrack.cs](../Assets/Game/Editor/Capture/SignalTrack.cs) 在编辑器中临时接收游戏事件。游戏仍通过 `SoundRouting` 和 `RelayAudio` 选择音效，沿用预警优先级、重复抑制、声部数量、音量、音高和声像。导出器只取 `RelayAudio.Synthesize` 的内置合成波形，不录制麦克风、系统声音或背景音乐，也不播放外部替换音频。临时接收器会在导出结束时解除，普通游戏构建不包含这个接口。

每帧先推进游戏，再写入这一帧的画面和对应音效。原始 32 kHz 波形按音高线性插值到 48 kHz，保留跨帧尾音，并在混音峰值过高时柔和限幅。每个声道在 30 fps 时每帧写入 1,600 个采样，在 60 fps 时写入 800 个。交错排列的双声道样本由 Unity MediaEncoder 写入 MP4 的 AAC 音轨。事件按首次呈现的画面对齐，多个同帧逻辑事件共享该帧的起始采样位置。

`SIGNAL_CAPTURE_AUDIO` 记录采样率、声道数、每声道采样总量、触发次数和编码前的峰值及均方根。可用“视频帧数 × 48,000 ÷ 帧率”核对每声道采样量。空音轨、样本写入失败或采样量不一致会中止导出。若音轨为空，请先检查项目音效库的总音量和各分组开关。

一次 Windows 60 fps 实测导出 1,435 帧，约 23.92 秒，每声道 1,148,000 个采样，触发 95 次音效，包含 5 次预警、4 次完美格挡、2 次胜利结算。编码前峰值为 0.8563，均方根为 0.0785。Windows 播放组件可读取视频和音频两条轨道。30 fps 无声版实测时长约 24.1 秒。帧率会影响界面和命中停顿的取整，因此两版片长可能略有差异。

## 隔离与排错

- 批处理专用入口在独立预览场景中渲染相机、场景网格和文字。每帧设置 16:9 视口和 450 的正交半高。导出器只校正临时 `Ink` 的字号缩放与边距，不修改游戏视图、已保存场景、项目分辨率或用户偏好。
- 使用内存进度槽和临时默认键位，不改动玩家的实际存档、键位和声音设置。默认无声版只创建视频轨道。
- `SIGNAL_CAPTURE_START` 记录尺寸、帧率和显卡后端。`SIGNAL_CAPTURE_PAGE` 记录页面和时间。`SIGNAL_CAPTURE_WIN` 记录结算刻、累计完美格挡和终式次数。
- 标题和战斗阶段各检查一次取样亮度范围。近乎单色的画面、帧写入失败、超过时限、选牌失败、缺少完美格挡或终式会导致导出失败。此检查不代替人工查看字体、方向和细节。
- `SIGNAL_CAPTURE_OK` 提供成片路径、帧数、时长和字节数。`SIGNAL_CAPTURE_FAILED` 后接具体异常，编辑器退出码非零。若连开始标记都没有，先检查项目锁、脚本编译错误和编辑器启动日志。

## 录制从标题到首领结算的完整远征

在上述参数中增加 `-signalCaptureExpedition`，保持 `-signalCaptureFps 60` 和 `-signalCaptureAudio`，输出文件名将含 `-expedition`。这个模式采用挑战种子 24、首套起手和三次危险路线。每战使用等级 2、决策种子 435 加战区序号的控制器。每次选第一张战利品，工坊强化第一张，最后检查首领二阶段、工坊、选牌、终式、完美格挡与通关。超时上限为 150 秒。

本轮实录全长 91.53 秒，共 5,492 帧，包含 589 次游戏声音触发和 4,393,600 个每声道采样。片中首次进战约在第 4.9 秒，首次选牌在第 11.2 秒，第 30.8 秒进入工坊，第 58.4 秒是首领入场，第 73 秒转入二阶段，第 88.8 秒进入结算。标准脚本取得 859 伤害、21 次完美格挡、4 次终式，最后剩余 77 生命。复测时请以当次日志为准。
