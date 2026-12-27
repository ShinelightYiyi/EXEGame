using System.Linq;
using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        static readonly string[] AimNames = { "贯穿同排", "同排首个", "对应格十字", "敌方全场", "自绘 4 × 4", "自身", "上下邻排", "最近目标" };
        static readonly string[] Effects = { "伤害", "护盾", "回能", "易伤", "眩晕", "横移", "治疗", "点燃", "裂地", "召唤" };
        static readonly string[] Cues = { "刀光", "激光", "闪电", "爆裂", "护盾", "冲刺", "余烬", "浮游炮" };
        static readonly string[] Details =
        {
            "对命中目标造成直接伤害。", "给予自身护盾。", "回复自身能量。", "数值填伤害增幅百分比。例如 50 表示提高 50%。",
            "持续时间决定控制时长。", "正数向右，负数向左，单位为格。", "恢复自身生命。",
            "数值为每秒伤害。", "以目标格为中心锁定地面，持续时间单位为秒。", "数值为每次追击伤害，持续时间单位为秒。"
        };
        bool painting;

        void DrawSkill(float width)
        {
            var s = Current;
            if (s == null) { Hint("点击左侧「新建」添加第一张技能牌。"); return; }
            var bar = Row(35);
            Fill(new Rect(bar.x,bar.y+5,5,25),s.tint);
            Text(new Rect(bar.x+13,bar.y,bar.width-192,35),s.title,White,18,true);
            if (Press(new Rect(bar.xMax-174,bar.y+3,82,27),"查看牌组","编辑起手牌")) Navigate(1);
            if (Press(new Rect(bar.xMax-88,bar.y+3,88,27),"删除技能","移除技能。牌组中引用的技能不可删除",false,true))
            {
                if (book.deck.Contains(s.id)) ShowNotification(new GUIContent("请先移除或替换起手牌组中的引用"));
                else if (EditorUtility.DisplayDialog("删除技能", "从技能库移除「"+s.title+"」及所有事件？","移除","取消"))
                {
                    beatIndex = 0;
                    Apply("删除技能", () => book.skills.RemoveAt(selected), 0, Mathf.Max(0,selected-1));
                }
            }
            bool wide = width >= 690;
            if (wide)
            {
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width((width - 20) * .55f));
            }
            s.title = Input("技能名称",s.title,"显示在牌库、奖励和技能槽");
            string id = EditorGUI.DelayedTextField(ValueRow("唯一标识","按回车确认，同时更新起手牌引用"),s.id);
            if (id != s.id && !DesignerChecks.Rename(book, s, id))
                ShowNotification(new GUIContent("标识不可为空或与其他技能相同"));
            s.description = Input("技能说明",s.description,"可填写伤害、目标范围与持续时间");
            s.icon = (Sprite)EditorGUI.ObjectField(ValueRow("图标","可选的 Sprite 资源"),s.icon,typeof(Sprite),false);
            if (wide)
            {
                GUILayout.EndVertical();
                GUILayout.Space(12);
                GUILayout.BeginVertical();
            }
            s.cost = Integer("能量消耗",s.cost,$"有效范围为 0 到 {book.feel.maxEnergy}");
            s.recovery = Number("整招时长 / 秒",s.recovery,"从施放到结束的总时长，应覆盖所有事件",.001f);
            s.cancelAt = Number("可取消 / 秒",s.cancelAt,"自施放开始计算，可取消动作的最早时刻");
            s.tint = EditorGUI.ColorField(ValueRow("技能颜色","在战斗中用于区分招式"),s.tint);
            if (wide) { GUILayout.EndVertical(); GUILayout.EndHorizontal(); }

            Heading("事件时间轴", $"共 {s.beats.Count} 段  /  {s.recovery:0.###} 秒");
            beatIndex = Mathf.Clamp(beatIndex, 0, Mathf.Max(0,s.beats.Count-1));
            DrawTimeline(s);
            if (s.beats.Any(x => x.time > s.cancelAt))
                Hint("有事件排在金线后。若此时用别的动作取消技能，未触发的事件可能丢失。",true);
            GUILayout.Space(5);
            GUILayout.BeginHorizontal();
            if (Button("＋ 添加事件","在选中事件之后添加一段"))
            {
                float at = s.beats.Count == 0 ? 0 : Mathf.Min(s.recovery, s.beats[beatIndex].time+.05f);
                beatIndex = s.beats.Count;
                Apply("添加事件", () => s.beats.Add(new Beat { time = at }), 0);
            }
            using (new EditorGUI.DisabledScope(s.beats.Count == 0))
                if (Button("复制事件","保留目标、效果及资源引用"))
                {
                    var copy = JsonUtility.FromJson<Beat>(JsonUtility.ToJson(s.beats[beatIndex]));
                    beatIndex++;
                    Apply("复制事件", () => s.beats.Insert(beatIndex,copy), 0);
                }
            using (new EditorGUI.DisabledScope(s.beats.Count < 2))
            {
                if (Button("按时间排序","按触发时刻升序排列，同刻维持现有顺序"))
                {
                    var current = s.beats[beatIndex];
                    Apply("整理时间轴", () =>
                    {
                        s.beats = s.beats.OrderBy(b => b.time).ToList();
                        beatIndex = s.beats.IndexOf(current);
                    },0);
                }
                if (Button("删除事件","保留至少一段",false,true))
                    Apply("删除事件", () => s.beats.RemoveAt(beatIndex),0);
            }
            GUILayout.EndHorizontal();
            if (s.beats.Count == 0) return;
            var b = s.beats[beatIndex];
            Heading($"事件 {beatIndex+1:00}", $"{b.time:0.###} 秒触发");
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(width - 215));
            b.time = Number("触发 / 秒",b.time,"从技能启动时算起，非相邻段的相对间隔");
            b.effect = (Effect)EditorGUI.Popup(ValueRow("效果","同一技能可叠加多种效果"),(int)b.effect,Effects);
            b.aim = (Aim)EditorGUI.Popup(ValueRow("目标","选择自绘可编辑敌区固定格子"),(int)b.aim,AimNames);
            b.power = Integer("效果数值",b.power,Details[(int)b.effect]);
            b.duration = Number("持续 / 秒",b.duration,"适用于易伤、眩晕、点燃、裂地和召唤");
            b.cue = (Cue)EditorGUI.Popup(ValueRow("视觉反馈","事件生效时播放"),(int)b.cue,Cues);
            b.sprite = (Sprite)EditorGUI.ObjectField(ValueRow("特效图","可选的 Sprite"),b.sprite,typeof(Sprite),false);
            b.sound = (AudioClip)EditorGUI.ObjectField(ValueRow("音效","可选的 AudioClip"),b.sound,typeof(AudioClip),false);
            Hint(Details[(int)b.effect]);
            GUILayout.EndVertical();
            GUILayout.Space(10);
            GUILayout.BeginVertical(GUILayout.Width(196));
            DrawMask(b);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void DrawTimeline(Skill s)
        {
            var r = Row(27 + 28 * s.beats.Count);
            Fill(r, Panel);
            float start = r.x + 112, span = r.width - 182, end = start + span;
            float length = Mathf.Max(.001f,s.recovery);
            for (int i = 0; i < 5; i++)
            {
                float x = start + span * i / 4;
                Fill(new Rect(x,r.y+21,1,r.height-25),Line);
                Text(new Rect(x-39,r.y,78,21),$"{length*i/4:0.###} s",Muted,10,false,TextAnchor.MiddleCenter);
            }
            float cancel = start + Mathf.Clamp01(s.cancelAt / length)*span;
            Fill(new Rect(cancel,r.y+21,2,r.height-25),Gold);
            Text(new Rect(r.x+7,r.y,88,21),"金线 · 可取消",Gold,11);
            for (int i=0; i<s.beats.Count; i++)
            {
                Beat b = s.beats[i];
                float y = r.y + 23 + i*28;
                var lane = new Rect(r.x+5,y,99,24);
                if (Press(lane,$"{i+1:00}   {Effects[(int)b.effect]}","选择事件，拖动时间轴上的方块调节时刻",i==beatIndex))
                {
                    beatIndex = i;
                    GUI.FocusControl(null);
                    GUIUtility.ExitGUI();
                }
                Fill(new Rect(start,y+11,span,2),Line);
                var color = b.time < 0 || b.time > s.recovery ? Alert : i == beatIndex ? Teal : Muted;
                float mark = start + span * Mathf.Clamp01(b.time / length);
                Fill(new Rect(mark-6,y+6,12,12),color);
                Text(new Rect(end+7,y,56,24),$"{b.time:0.###}",color,11,true,TextAnchor.MiddleRight);
                var track = new Rect(start-6,y,span+12,24);
                EditorGUIUtility.AddCursorRect(track,MouseCursor.SlideArrow);
                int id = GUIUtility.GetControlID(FocusType.Passive);
                var ev = Event.current;
                if (ev.type == EventType.MouseDown && ev.button == 0 && track.Contains(ev.mousePosition))
                {
                    GUI.FocusControl(null);
                    beatIndex = i;
                    GUIUtility.hotControl = id;
                    ev.Use();
                }
                else if (GUIUtility.hotControl == id && ev.type == EventType.MouseDrag)
                {
                    b.time = Mathf.Clamp(Mathf.Round((ev.mousePosition.x-start)/span*length*1000)/1000,0,length);
                    GUI.changed = true;
                    ev.Use();
                }
                else if (GUIUtility.hotControl == id && ev.type == EventType.MouseUp)
                { GUIUtility.hotControl = 0; ev.Use(); }
            }
        }

        void DrawMask(Beat b)
        {
            bool manual = b.aim == Aim.Mask;
            var r = Row(140);
            int mask = b.aim switch
            {
                Aim.Row => 0x00F0, Aim.First => 0x0010, Aim.Cross => 0x0272, Aim.All => 0xFFFF,
                Aim.AdjacentRows => 0x0F0F, Aim.Nearest => 0x0020, Aim.Self => 0x0020,
                Aim.TargetCell => 0x0400, Aim.TargetRow => 0x0F00, Aim.TargetColumn => 0x4444,
                Aim.Column => 0x2222, Aim.PairRows => 0x0F0F, Aim.OtherRow => 0x000F, Aim.EmptyPair => 0x0060,
                _ => b.mask
            };
            var ev = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            for (int y=0; y<4; y++)
            for (int x=0; x<4; x++)
            {
                var cell = new Rect(r.x+5+x*47,r.y+y*35,44,32);
                int bit = DesignerChecks.Bit(x,y);
                bool on = (mask & bit) != 0;
                Fill(cell,on ? manual ? Teal : Gold : Field);
                Text(cell,(y*4+x+1).ToString("00"),on ? InkColor : Muted,11,on,TextAnchor.MiddleCenter);
                if (!manual || !cell.Contains(ev.mousePosition)) continue;
                if (ev.type == EventType.MouseDown && ev.button == 0)
                {
                    painting = !on;
                    GUIUtility.hotControl = id;
                    GUI.FocusControl(null);
                }
                if (GUIUtility.hotControl == id && (ev.type == EventType.MouseDrag || ev.type == EventType.MouseDown))
                {
                    b.mask = painting ? b.mask | bit : b.mask & ~bit;
                    GUI.changed = true;
                    ev.Use();
                    Repaint();
                }
            }
            if (GUIUtility.hotControl == id && ev.type == EventType.MouseUp)
            { GUIUtility.hotControl = 0; ev.Use(); }
            if (manual)
            {
                GUILayout.BeginHorizontal();
                if (Button("全选","覆盖全部敌方格子")) { b.mask = 65535; GUI.changed = true; }
                if (Button("反选","切换所有格子的选中状态")) { b.mask ^= 65535; GUI.changed = true; }
                if (Button("清空","清空后请绘制至少一格")) { b.mask = 0; GUI.changed = true; }
                GUILayout.EndHorizontal();
                Hint($"敌区绝对位置  0x{b.mask:X4}\n按住左键涂选或擦除。");
            }
            else
            {
                if (Button("转为自绘掩码","固定当前示意的敌区位置"))
                { b.mask = mask; b.aim = Aim.Mask; GUI.changed = true; }
                Hint(b.aim == Aim.Self ? "自身示意。自绘模式仅适用于敌方。" : "站在第 2 行第 2 列的示意图。实际目标随战况改变。");
            }
        }
    }
}
