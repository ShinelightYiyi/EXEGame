using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        const string Pending = "Neon.BattleDesigner.preview";
        [SerializeField] bool legacy;
        [SerializeField] int sourceIndex, abilityIndex;
        bool Signal => !legacy;
        string ActivePath => Signal ? CombatBook.SignalPath : CombatBook.Path;
        Action<string> PreviewHook => Signal ? LabBridge.PreviewSignal : LabBridge.Preview;
        Action ExitHook => Signal ? LabBridge.ExitSignal : LabBridge.Exit;
        Skill PreviewTarget => Signal && tab == 0 ? EditedAbility : Current;
        CombatBook book;
        List<string> issues;
        [SerializeField] int beatIndex;
        double waitingSince;
        Skill Current => selected >= 0 && selected < book.skills.Count ? book.skills[selected] : null;

        void Update()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (waitingSince != 0) SessionState.EraseString(Pending);
                waitingSince = 0;
                return;
            }
            if (!EditorApplication.isPlaying) return;
            string request = SessionState.GetString(Pending, "");
            if (request == "") return;
            if (waitingSince == 0) waitingSince = EditorApplication.timeSinceStartup;
            if (PreviewHook == null && EditorApplication.timeSinceStartup - waitingSince < 10) return;
            SessionState.EraseString(Pending);
            waitingSince = 0;
            if (PreviewHook == null) ShowNotification(new GUIContent("预览超时。请打开游戏场景后重试。"));
            else PreviewHook(request == "reset" ? null : request.Substring(1));
            Repaint();
        }

        void SaveBook()
        {
            GUI.FocusControl(null);
            issues = DesignerChecks.Validate(book);
            if (issues.Count > 0) { Navigate(3); return; }
            AssetDatabase.SaveAssetIfDirty(book);
            ShowNotification(new GUIContent("数据库已保存"));
        }

        bool DrawHeader(float w)
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                int mode = EditorGUI.Popup(new Rect(150,17,105,22),legacy ? 1 : 0,new[] { "第二版 · 刻", "旧版 · 秒" });
                if ((mode == 1) != legacy)
                {
                    legacy = mode == 1;
                    book = null;
                    baseline = "";
                    rulesBackup = "";
                    search = "";
                    sideScroll = Vector2.zero;
                    beatIndex = sourceIndex = abilityIndex = 0;
                    Navigate(0,0);
                }
            }
            if (!book) book = AssetDatabase.LoadAssetAtPath<CombatBook>(ActivePath);
            if (!book)
            {
                Text(new Rect(24, 76, w-45, 40), Signal ? "缺少第二版数据库。请在菜单选择「霓虹断层 / 准备第二版战斗库」。" :
                    "缺少主数据库。请执行「霓虹断层 / 初始化缺失的配置」。", Gold);
                return false;
            }
            issues = DesignerChecks.Validate(book);
            if (Press(new Rect(262, 13, 60, 28), "定位 ↗", ActivePath))
            {
                EditorGUIUtility.PingObject(book);
                Selection.activeObject = book;
            }
            if (book.feel == null || book.skills == null || book.enemies == null || book.deck == null ||
                book.skills.Any(s => s == null || s.beats == null || s.beats.Any(b => b == null)) ||
                book.enemies.Any(e => e == null))
            {
                Text(new Rect(24, 75, w-48, 40), "配置包含空对象，请点击 CombatBook 并在 Inspector 修复后重新打开。", Gold);
                return false;
            }
            if ((Signal && (book.version != 2 || book.rules == null || book.reserve == null || book.ultimate == null ||
                    book.ultimate.beats == null || book.enemies.Count != 4 || book.rules.bladeTicks?.Length != 3 ||
                    book.rules.bladeDamage?.Length != 3)) || (legacy && book.version >= 2))
            {
                Text(new Rect(24,75,w-48,40),"规则版本不符或缺少关键字段。点击定位并检查 Inspector。",Gold);
                return false;
            }
            if (legacy && book.skills.Any(s => s.beats.Any(b => (uint)b.effect >= Effects.Length || (uint)b.aim >= AimNames.Length || (uint)b.cue >= Cues.Length)))
            {
                Text(new Rect(24, 75, w-48, 40), "事件使用未知枚举值，请在 Inspector 复查效果、目标和视觉反馈。", Gold);
                return false;
            }
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, book.skills.Count - 1));
            if (w > 820)
                Text(new Rect(330, 0, w-690, 54), EditorUtility.IsDirty(book) ? "有未保存的调整" : "已与资源同步",
                    EditorUtility.IsDirty(book) ? Gold : Muted);
            if (Press(new Rect(w - 345, 12, 68, 30), "撤销", "撤销 Unity 最近一次编辑"))
            { GUI.FocusControl(null); Undo.PerformUndo(); GUIUtility.ExitGUI(); }
            if (Press(new Rect(w - 273, 12, 68, 30), "重做", "恢复最近一次撤销"))
            { GUI.FocusControl(null); Undo.PerformRedo(); GUIUtility.ExitGUI(); }
            if (Press(new Rect(w - 201, 12, 94, 30), issues.Count == 0 ? "校验通过" : $"{issues.Count} 个问题",
                "查看全部校验结果", false, issues.Count > 0)) Navigate(3);
            if (Press(new Rect(w - 103, 12, 90, 30), "保存数据", "校验并仅保存当前数据库", true)) SaveBook();
            return true;
        }

        void DrawTesting(float w)
        {
            bool playing = EditorApplication.isPlaying;
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode && PreviewHook == null))
            {
                if (Press(new Rect(w - 305, 59, 96, 27), "重置假人", "进入假人战斗，清空战场但不施放技能")) Preview(null);
                using (new EditorGUI.DisabledScope(PreviewTarget?.beats == null || PreviewTarget.beats.Count == 0))
                    if (Press(new Rect(w - 205, 59, 104, 27), playing ? "预览当前招" : "运行并预览",
                        "训练场读取最新配置。远征与对战会锁定本次规则，请返回标题再开局。联机时需先退出房间。", false, true)) Preview(PreviewTarget?.id);
            }
            using (new EditorGUI.DisabledScope(!playing || ExitHook == null))
                if (Press(new Rect(w - 97, 59, 84, 27), "返回标题", "退出假人测试，保留播放模式")) ExitHook();
        }

        void Preview(string id)
        {
            if (issues.Count != 0) { Navigate(3); return; }
            if (EditorApplication.isPlaying) PreviewHook?.Invoke(id);
            else
            {
                SaveBook();
                SessionState.SetString(Pending, id == null ? "reset" : "#" + id);
                EditorApplication.isPlaying = true;
            }
            GUIUtility.ExitGUI();
        }

        void Footer(float w, float h)
        {
            string status = EditorApplication.isPlaying ? LabBridge.Status?.Invoke() ?? "等待游戏初始化" : "编辑模式";
            string help = string.IsNullOrEmpty(GUI.tooltip)
                ? EditorApplication.isPlaying && Signal ? "训练读取当前参数    /    远征与对战在进入模式时固定规则    /    联机中禁用试招" : $"{book.skills.Count} 个技能   /   {book.deck.Count} 张起手牌     拖动分隔线调整库宽，悬停参数查看说明"
                : GUI.tooltip;
            Text(new Rect(14, h - 27, w - 245, 27), help, Muted, 11);
            Text(new Rect(w - 230, h - 27, 216, 27), status, Teal, 11, false, TextAnchor.MiddleRight);
        }

        void Apply(string name, Action change, int page, int index = -1)
        {
            Undo.RecordObject(book, name);
            change();
            EditorUtility.SetDirty(book);
            Navigate(page, index);
        }

        void DrawLibrary()
        {
            Heading("技能库", book.skills.Count.ToString());
            var r = Row(21);
            search = EditorGUI.TextField(new Rect(r.x, r.y, r.width - 25, 20), search, EditorStyles.toolbarSearchField);
            if (Press(new Rect(r.xMax - 23, r.y, 23, 19), "×", "清空搜索")) { search = ""; GUI.FocusControl(null); }
            GUILayout.Space(5);
            GUILayout.BeginHorizontal();
            if (Button("＋ 新建", "创建一段同排攻击", true)) AddSkill(null);
            using (new EditorGUI.DisabledScope(Current == null))
                if (Button("复制", "复制当前技能和所有事件，分配新标识")) AddSkill(Current);
            GUILayout.EndHorizontal();
            GUILayout.Space(5);
            sideScroll = EditorGUILayout.BeginScrollView(sideScroll);
            int visible = 0;
            for (int i = 0; i < book.skills.Count; i++)
            {
                var s = book.skills[i];
                if (s == null || (s.title + " " + s.id).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                visible++;
                r = Row(45);
                bool current = i == selected;
                Fill(r, current ? new Color32(31, 72, 79, 255) : r.Contains(Event.current.mousePosition) ? Field : Panel);
                Fill(new Rect(r.x, r.y + 4, 3, 37), Signal ? SignalDefaults.ColorFor(s.Category) : s.tint);
                Text(new Rect(r.x + 11, r.y + 2, r.width - 47, 22), s.title, current ? Teal : White, 13, current);
                Text(new Rect(r.x + 11, r.y + 22, r.width - 30, 20), s.id, Muted, 11);
                Text(new Rect(r.xMax - 32, r.y, 25, 43), s.cost.ToString(), Gold, 14, true, TextAnchor.MiddleRight);
                if (GUI.Button(r, new GUIContent("", s.description), GUIStyle.none))
                {
                    sourceIndex = beatIndex = 0;
                    Navigate(0, i);
                }
            }
            if (visible == 0) Hint("未找到技能。请检查名称或 ID。");
            GUILayout.EndScrollView();
            GUILayout.Space(6);
            var destination=Signal&&tab==1&&book.openings!=null?
                book.openings.Adventure(book,Mathf.Clamp(openingTab,0,2)):book.deck;
            using (new EditorGUI.DisabledScope(Current==null||destination==null||Signal&&
                (destination.Count>=9||destination.Contains(Current.id)||tab==1&&openingTab>=3)))
                if (Button("加入起手牌组", "追加到选中的远征预组，其他页默认为第一套。"))
                    Apply("追加起手牌", () => destination.Add(Current.id), 1);
        }

        void AddSkill(Skill source)
        {
            var copy = DesignerChecks.Copy(book, source);
            search = "";
            sourceIndex = beatIndex = 0;
            sideScroll.y = (book.skills.Count + 1) * 48;
            Apply("新增技能", () => book.skills.Add(copy), 0, book.skills.Count);
        }

        void DrawPage(float width)
        {
            // IMGUI pickers may submit a value on ExecuteCommand, outside the initiating mouse event.
            var ev = Event.current.type;
            if (ev != EventType.Layout && ev != EventType.Repaint && ev != EventType.MouseMove && ev != EventType.Used)
                Undo.RecordObject(book, "调整战斗数据");
            EditorGUI.BeginChangeCheck();
            switch (tab)
            {
                case 0: if (Signal) DrawSignalSkill(width); else DrawSkill(width); break;
                case 1: if(Signal)DrawOpenings();else DrawDeck(book.deck); break;
                case 2: if (Signal) DrawSignalParameters(width); else DrawTuning(width); break;
                case 3: DrawIssues(); break;
            }
            if (EditorGUI.EndChangeCheck()) EditorUtility.SetDirty(book);
        }

        void DrawIssues()
        {
            Heading("主数据库校验", $"{issues.Count} 个问题");
            if (issues.Count == 0) Hint("已检查技能标识、事件时间、目标格、牌组引用和战斗参数。可以保存或进入假人测试。");
            else foreach (var line in issues) Hint("•  " + line, true);
            if (book.skills.Count < 3) Hint("建议保留至少三种技能，为战后奖励提供多样选择。");
            Heading("测试建议");
            if (Signal) Hint("复制「光轨斩」，对照两段的攻击组。普通挡与完美挡会消解同组追斩。也可以在技能工坊切换到首领预览两段大招。");
            else Hint("先复制「裂界」，把两个事件的掩码都改成右上至左下的对角线。选「运行并预览」看落点，再将第二段延后 0.1 秒，重新预览。");
            Hint("编辑对象为共享资源。播放时的调整可以保存，结束播放不会自动还原资源。撤销和重做使用 Unity 全局历史。");
            Hint(ActivePath);
        }

        void DrawDeck(List<string> cards,bool standard=false)
        {
            Heading(standard?"标准赛主牌":"起手牌组", $"{cards.Count} 张");
            Hint(standard?"前两张为起手。六张主牌和两张备牌不得重复。":Signal ? "远征起手为 5–9 张不同的牌，首战按牌序发牌。选择已有技能可对调位置。" :
                "每行代表一份。通过下拉框替换技能，或从左侧直接追加。相同技能可以重复加入。");
            if (book.skills.Count == 0) return;
            string[] names = book.skills.Select(s => s.title + "   ·   " + s.id).ToArray();
            for (int i = 0; i < cards.Count; i++)
            {
                int index = book.skills.FindIndex(s => s.id == cards[i]);
                Rect r = Row(32);
                Text(new Rect(2, r.y, 30, 30), (i+1).ToString("00"), Muted);
                int chosen = EditorGUI.Popup(new Rect(33, r.y + 6, r.width - 253, 20), index, names);
                if (chosen >= 0 && chosen != index)
                {
                    string id=book.skills[chosen].id;
                    int existing=Signal&&!standard?cards.IndexOf(id):-1;
                    if(existing>=0)Swap(cards,i,existing);
                    else cards[i]=id;
                }
                using (new EditorGUI.DisabledScope(i == 0))
                    if (Press(new Rect(r.xMax-212,r.y,44,27),"上移","前移一位")) Swap(cards,i,i-1);
                using (new EditorGUI.DisabledScope(i == cards.Count-1))
                    if (Press(new Rect(r.xMax-165,r.y,44,27),"下移","后移一位")) Swap(cards,i,i+1);
                using (new EditorGUI.DisabledScope(index < 0))
                    if (Press(new Rect(r.xMax-118,r.y,56,27),"编辑","跳转到技能工坊")) { beatIndex = sourceIndex = 0; Navigate(0, index); }
                using (new EditorGUI.DisabledScope(standard||cards.Count <= (Signal ? 5 : 2)))
                    if (Press(new Rect(r.xMax-59,r.y,58,27),"移除","仅从牌组移除此份",false,true))
                        Apply("移除起手牌", () => cards.RemoveAt(i), 1);
            }
            if (cards.Count > 0)
                Hint($"共 {cards.Distinct().Count()} 种技能。新对局使用已调整的牌组。");
        }

        void Swap(List<string> cards,int a, int b) => Apply("调整牌序", () =>
        {
            (cards[a],cards[b])=(cards[b],cards[a]);
        }, 1);
    }
}
