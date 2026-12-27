# 验证与迭代记录

## Windows 首次双端通过

源码节点 `18eac82`，Unity 6000.3.10f1，Windows x64。启动参数只驱动验收场景，正常启动会停留在标题画面。自动运行不改生命、伤害、格挡窗口或敌人初始站位。

| 路径 | 实测 | 范围 |
| --- | --- | --- |
| EditMode | 77 项通过 | 战斗规则、格挡边界、四战回放、镜头投影、独立收招、动效曲线与旧版回归 |
| PlayMode | 4 项通过 | 进入主场景、两版设计器试放、输入设备更新、远征及对战入口 |
| 独立输入 | S 换至 10 号格，F 在 64 刻生效，使用 1 张牌打出 10 伤 | Unity Input System 虚拟键盘短按，含一帧内按下再松开 |
| 训练场 | 三项全部通过 | 白圈完美挡、白刃移格、红弧挡后出牌 |
| 远征 | 4 战，最终 75 生命，9 张牌，10 次完美挡 | 从构筑到首领，含选牌、改装、常规路线和结算 |
| 同机 | 2 比 0，两局 833 与 832 刻 | 直接向两个输入端供给指令，未用两支实体手柄 |
| 人机 | 2 比 0，两局 2234 与 2942 刻 | 高难机器人操作玩家侧，对战默认机器人 |
| 两个独立进程 | 2 比 0，两局 842 与 835 刻，两端均为 72 对 0 生命 | 实际 TCP 回环，局间都将流星刺换成离弦。房主记录 0 条过期，客端 3 条。测试只发连射 |

上述数据来自一次运行。自动对局的逻辑时长排除读牌、做决定和操作练习，不代表真人游玩时长。联机验证没有覆盖两个物理网络。窗口隐藏时经相机输出到独立 RenderTexture 后读取，含实际角色、HUD 和后处理，操作系统窗口边框未录入。

## 复测

1. 打开 Unity Test Runner，EditMode 选择 `Neon.Tests` 和 `Neon.Motion.Tests`，PlayMode 选择 `Neon.PlayTests`。批处理参数为 `-runTests -testPlatform EditMode -assemblyNames "Neon.Tests;Neon.Motion.Tests"`，或 `-runTests -testPlatform PlayMode -assemblyNames Neon.PlayTests`。同一工程不要同时启动两个 Unity Editor。
2. 在项目根目录运行 `Tools/NetworkCheck/Check.ps1`。该工具用 Unity 随附编译器进行传输、会话以及延迟测试。参考 [协议与限制](NetworkTransport.md)。运行 `Tools/BalanceCheck/Check.ps1` 得到 [机器人对照](Playtest.md)。
3. 使用 Unity 菜单构建 Windows，或在批处理中用 `-executeMethod Neon.Editor.ProjectTools.Build`。运行 `Tools/SmokeSignal.ps1`。传入 `-Mode Duel` 可只跑两个独立游戏进程。验证进程只在本机 29651 端口互联。验收日志在 `Logs/Relay/Smoke-*`，渲染图在 `Builds/Signal/Verification`，重新运行同名检查会更新对应图片。
4. 通过后运行 `Tools/PackageSignal.ps1 -Release 新版本名`。只包含 Windows 玩家、运行库、实际游戏数据与操作指南，校验每个 ZIP 条目的 SHA-256。已存在同名压缩包时会停止，使用新版本名保存下一份。

| 参数 | 验证路径 |
| --- | --- |
| `-signalKeys` | 虚拟按键输入 |
| `-signalLab` | 教学三关 |
| `-signalVerify` | 远征四战及选牌车间 |
| `-signalLocal` / `-signalCpu` | 同机双端 / 人机 |
| `-signalHost` / `-signalJoin` | 在同一台机器上依次启动两个进程 |
| `-classic` / `-relayVerify` | 旧版原型 / 旧版冒烟测试 |

## 人工观察清单

- 在 60 Hz 与高刷屏上各试白圈、红双弧与白刃，核对合环、音头与实际命中瞬间。
- 按住射击后反向换行，确认旧射线不会跟随新落点。连续试按 F 时检查落空惩罚与恢复。
- 两台实体电脑通过可信局域网互联。双方对照开局倒数、技能范围、完美挡、换牌、断开后恢复和每局结果。记录往返延迟、掉帧和过期输入，单列真实体验与本机模拟。
- 对比全动态与减弱模式。退出时留意 Unity 日志；早期运行的底层渲染管线偶有资源回收提示，未把它计作输入或判定通过的依据。
