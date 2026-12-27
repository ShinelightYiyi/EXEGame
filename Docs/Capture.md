# 导出《霓虹断层》无声实机预览

[SignalCapture.cs](../Assets/Game/Editor/Capture/SignalCapture.cs) 在独立的 Unity 编辑器批处理进程中使用游戏的绘制、菜单、动效和战斗逻辑。相机逐帧离屏渲染，输出为 1280 × 720、H.264 Main、无音轨的 MP4。默认 30 fps，也支持 60 fps。演示时长由实际流程决定，允许 18 到 28 秒。视频不依赖录制电脑的实时渲染速度。

## Windows 上导出

先关闭占用同一项目的编辑器。从项目根目录在 PowerShell 执行以下命令。若编辑器安装位置不同，调整第一行。

```powershell
$editor = 'E:\Unity data\6000.0.28.6\Editor\Unity.exe'
$project = (Resolve-Path -LiteralPath '.').Path
$log = Join-Path $project ('Logs\Capture-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.log')
$arguments = @(
    '-batchmode', '-force-d3d11',
    '-projectPath', ('"' + $project + '"'),
    '-executeMethod', 'Neon.Editor.SignalCapture.Export',
    '-signalCaptureFps', '30',
    '-logFile', ('"' + $log + '"')
)
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
Select-String -LiteralPath $log -Pattern '^SIGNAL_CAPTURE_'
if ($process.ExitCode -ne 0) { throw "导出失败，请检查 $log" }
```

导出方法会主动关闭批处理进程。不要使用 `-nographics`，需要 Direct3D 11 和可用的图形设备。输出位置为 `Builds/Previews/NeonRelay-年月日-时分秒-毫秒-帧率fps-随机后缀.mp4`。每次导出都使用新路径。只有整段流程通过检查且编码器关闭后才会生成这个成片文件名。失败时可能留下标记为 `.partial.mp4` 的诊断文件。

## 演示内容

1. 展示标题、预设构筑和战前简报。挑战种子为 7，选择首套构筑。
2. 在天际线入场，完成完美格挡、攻击、击败与战斗结算。
3. 战后发牌，确认第一张奖励，选择普通路线进入环线月台。
4. 第二战使用积累的能量施放终式，在战后结算画面结束。

演示使用 `PulseGame.Activate` 和 `Pilot`，两个战斗分别使用决策种子 1 和 2、等级 2。每帧按固定时间调用 `PulseGame.Update`，每个逻辑刻只提供一条正常战斗指令。无额外伤害、满能量、直接击败、跳过结算或后期加速。实际招式时点会随项目配置和角色决策变化。若更新导致路线不再满足条件，请检查日志中的战斗记录。

## 隔离与排错

- 批处理专用入口在独立预览场景中渲染相机、场景网格和文字。每帧设置 16:9 视口和 450 的正交半高。导出器只校正临时 `Ink` 的字号缩放与边距，不修改游戏视图、已保存场景、项目分辨率或用户偏好。
- 使用内存进度槽和临时默认键位，关闭声音。编码器只创建视频轨道，不访问麦克风、桌面声音或外部媒体。后续若增加自有音效轨道，应在 `OpenEncoder` 同步创建音轨，根据相同帧时钟提交采样。
- `SIGNAL_CAPTURE_START` 记录尺寸、帧率和显卡后端。`SIGNAL_CAPTURE_PAGE` 记录页面和时间。`SIGNAL_CAPTURE_WIN` 记录结算刻、累计完美格挡和终式次数。
- 标题和战斗阶段各检查一次取样亮度范围。近乎单色的画面、帧写入失败、超过时限、选牌失败、缺少完美格挡或终式会导致导出失败。此检查不代替人工查看字体、方向和细节。
- `SIGNAL_CAPTURE_OK` 提供成片路径、帧数、时长和字节数。`SIGNAL_CAPTURE_FAILED` 后接具体异常，编辑器退出码非零。若连开始标记都没有，先检查项目锁、脚本编译错误和编辑器启动日志。
