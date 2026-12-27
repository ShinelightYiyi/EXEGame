# 霓虹断层  /  NEON RELAY

## 01　工程基线

Unity 6000.3.10f1，URP 2D，Input System，Windows x64。开发分支 feature/neon-relay。

运行时分成四个程序集。Neon.Data 定义共享配置，Neon.Model 管理战斗规则和局内进度，Neon.View 读取状态绘制画面并消费表现事件，Neon.Controller 把输入翻译成指令并推进模拟。Editor 和 Tests 只在编辑器中加载。

战斗数据库位于 Assets/Game/Resources/Neon/CombatBook.asset。首次配置提供 12 个技能、6 张初始牌和 4 个敌人模板。工具只在资产缺失时初始化，不会以默认值覆盖设计师保存的资产。

验证记录：Unity 批处理成功导入、编译、创建并校验数据库。构建和日志保留在被忽略的 Builds、Logs 目录。
