using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        static readonly string[] EnemyTypes = { "无人机", "炮台", "螳螂", "首领" };
        [SerializeField] int enemyIndex;
        [SerializeField] string baseline = "";

        static void BladeTiming(Feel f)
        {
            Heading("刀击时序", "橙色前摇   /   蓝灰锁定   /   青色可取消");
            var r = Row(83);
            Fill(r,Panel);
            float third = Mathf.Max(1.22f*f.windup+.02f, f.recovery)*1.16f;
            float start = r.x + 90, span = r.width - 172;
            for (int j=0; j<2; ++j)
            {
                float hit = f.windup * (j == 0 ? 1 : 1.22f);
                float total = j == 0 ? Mathf.Max(hit+.02f,f.recovery) : third;
                float cancel = Mathf.Clamp(f.cancel,hit+.001f,total);
                if (j == 1) cancel = Mathf.Max(cancel,total*.78f);
                float y = r.y + 8 + 37*j;
                float scale = span / Mathf.Max(third,.001f);
                Text(new Rect(r.x+9,y,78,27),j==0 ? "一、二段" : "第三段",White,12);
                Fill(new Rect(start,y+8,total*scale,11),Line);
                Fill(new Rect(start,y+8,hit*scale,11),Gold);
                Fill(new Rect(start+cancel*scale,y+8,(total-cancel)*scale,11),Teal);
                Fill(new Rect(start+hit*scale,y+4,2,19),White);
                Text(new Rect(start+span+7,y,66,27),$"{total*1000:0} ms",Muted,11);
            }
            Hint("常规刀击首次命中约 "+(f.windup*1000).ToString("0")+" ms。取消点至少在命中后 1 ms，第三段还需走完整招的 78%。图中未计入命中停顿。");
            if (f.comboWindow <= Mathf.Max(f.windup+.001f,f.cancel))
                Hint("连段窗口过短，下一次刀击可能回到第一段。请延长窗口或提前取消时刻。",true);
        }

        void DrawTuning(float width)
        {
            var f = book.feel;
            Hint("时间单位为秒。悬停字段名查看说明。可暂存一份参数，在假人场调整后与原手感交替对比。");
            GUILayout.BeginHorizontal();
            if (Button("暂存当前手感","覆盖本窗口的临时记录。范围含资源、移动、攻击和反馈，不含敌人"))
            {
                baseline = JsonUtility.ToJson(f);
                ShowNotification(new GUIContent("已在当前窗口暂存参数"));
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(baseline)))
                if (Button("与暂存手感互换","将当前手感与本窗口暂存的那组数值交换"))
                    Apply("切换手感", () =>
                    {
                        string next = JsonUtility.ToJson(f);
                        JsonUtility.FromJsonOverwrite(baseline,f);
                        baseline = next;
                    },2);
            GUILayout.EndHorizontal();
            bool wide = width >= 680;
            if (wide)
            {
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width((width-20)*.5f));
            }
            Heading("生命与资源");
            f.health = Integer("初始生命",f.health,"新对局的初始生命");
            f.maxEnergy = Integer("能量上限",f.maxEnergy,"上限低于某张牌的消耗时将提示错误");
            f.energyRegen = Number("每秒回能",f.energyRegen,"每秒自然恢复的能量");
            f.shuffle = Number("洗牌时间",f.shuffle,"重新获得技能的等待时间", .01f);
            f.pace = Number("战斗速度",f.pace,"1 为正常速度，降低后可观察预警与命中时刻", .01f);
            Heading("走位与冲刺");
            f.move = Number("移动时长",f.move,"走过一格所需时间", .001f);
            f.repeat = Number("按住连移间隔",f.repeat,"长按方向键时两次移动之间的间隔", .001f);
            f.buffer = Number("输入缓存",f.buffer,"在动作结束前保留下一条指令的时间");
            f.dashDistance = EditorGUI.IntSlider(ValueRow("冲刺距离","每次冲刺的目标距离，单位为格"),f.dashDistance,1,3);
            f.dashDuration = Number("冲刺时长",f.dashDuration,"冲刺动作的持续时间", .001f);
            f.dashCooldown = Number("冲刺冷却",f.dashCooldown,"冲刺后至下一次可用的时间");
            f.invincible = Number("无敌时间",f.invincible,"冲刺相关的无敌持续时间");
            f.perfect = Number("完美闪避窗口",f.perfect,"越短越考验时机");
            f.ease = EditorGUI.CurveField(ValueRow("移动缓动","横轴为时间，纵轴为进度，建议起点 (0,0) 终点 (1,1)"), f.ease);
            if (wide)
            {
                GUILayout.EndVertical();
                GUILayout.Space(14);
                GUILayout.BeginVertical();
            }
            Heading("射击与连段");
            f.bullet = Integer("射击伤害",f.bullet,"普通射击的基础伤害");
            f.shotInterval = Number("射击间隔",f.shotInterval,"两次射击的最短间隔", .001f);
            f.blade = Integer("刀击伤害",f.blade,"连段采用的基础伤害");
            f.windup = Number("刀击前摇",f.windup,"开始出招至伤害判定");
            f.recovery = Number("整招时长",f.recovery,"刀击动作从开始至结束的时间", .001f);
            f.cancel = Number("可取消时刻",f.cancel,"允许提前衔接下一动作的时刻");
            f.comboWindow = Number("连段窗口",f.comboWindow,"保留下一段刀击的有效时间");
            Heading("命中反馈");
            f.hitStop = Number("命中停顿",f.hitStop,"避免设置过长，否则连续命中会频繁中断动作");
            f.shake = Number("震动强度",f.shake,"0 为关闭画面震动");
            f.flash = Number("闪白时长",f.flash,"命中时的高亮持续时间");
            f.knockback = Number("受击偏移",f.knockback,"表现层受击位移幅度");
            GUILayout.Space(6);
            if (Button("恢复默认手感","仅还原上方手感与基础数值，不改变敌人、技能和牌组",false,true) &&
                EditorUtility.DisplayDialog("恢复默认手感","重置生命、能量、移动、攻击及反馈参数？","恢复","取消"))
                Apply("恢复默认手感", () => book.feel = new Feel(),2);
            if (wide) { GUILayout.EndVertical(); GUILayout.EndHorizontal(); }
            BladeTiming(f);
            Heading("敌方参数","固定行为类型");
            if (book.enemies.Count != 4)
            {
                Hint("敌人列表应按无人机、炮台、螳螂、首领顺序包含 4 项。请检查原始资源。",true);
                return;
            }
            GUILayout.BeginHorizontal();
            for (int i=0; i<4; i++)
                if (Button(EnemyTypes[i],"切换正在编辑的敌方类型",i==enemyIndex))
                {
                    enemyIndex = i;
                    GUI.FocusControl(null);
                    GUIUtility.ExitGUI();
                }
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            var e = book.enemies[enemyIndex];
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width((width-20)*.5f));
            e.title = Input("敌人名称",e.title,"改变名称不会改变行为模式");
            e.hp = Integer("生命",e.hp,"敌人生成时的基础生命");
            e.damage = Integer("命中伤害",e.damage,"命中玩家时的基础伤害");
            GUILayout.EndVertical();
            GUILayout.Space(14);
            GUILayout.BeginVertical();
            e.delay = Number("首次等待",e.delay,"入场后开始第一轮攻击前的等待时间");
            e.warning = Number("攻击预警",e.warning,"警示出现至伤害生效之间的时间", .001f);
            e.cooldown = Number("行动间隔",e.cooldown,"前一轮攻击结束后的间隔", .001f);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }
    }
}
