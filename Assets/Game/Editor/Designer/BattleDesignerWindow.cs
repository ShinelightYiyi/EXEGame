using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow : EditorWindow
    {
        static readonly string[] Tabs = { "技能工坊", "起手牌组", "对战参数", "校验中心" };
        [SerializeField] float divider = 224;
        [SerializeField] int tab;
        [SerializeField] int selected;
        [SerializeField] string search = "";
        Vector2 contents, sideScroll;

        [MenuItem("霓虹断层/战斗设计器", false, 10)]
        public static void Open()
        {
            var window = GetWindow<BattleDesignerWindow>();
            window.titleContent = new GUIContent("战斗设计器");
            window.minSize = new Vector2(775, 510);
            window.Show();
        }

        void OnEnable()
        {
            minSize = new Vector2(775, 510);
            wantsMouseMove = true;
            Undo.undoRedoPerformed += Refresh;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= Refresh;
            EditorApplication.playModeStateChanged -= OnPlayMode;
        }

        void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseString(Pending);
                waitingSince = 0;
            }
            Refresh();
        }

        void Refresh()
        {
            Repaint();
        }

        void Navigate(int page, int index = -1)
        {
            tab = page;
            if (index >= 0) selected = index;
            GUI.FocusControl(null);
            contents = Vector2.zero;
            Repaint();
            GUIUtility.ExitGUI();
        }

        void Splitter(float width, float height)
        {
            int id = GUIUtility.GetControlID("LibraryDivider".GetHashCode(), FocusType.Passive);
            divider = Mathf.Clamp(divider, 183, Mathf.Max(183, Mathf.Min(360, width - 560)));
            var r = new Rect(divider - 3, 93, 7, height - 120);
            var ev = Event.current;
            EditorGUIUtility.AddCursorRect(r, MouseCursor.ResizeHorizontal);
            switch (ev.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (ev.button == 0 && r.Contains(ev.mousePosition))
                    {
                        GUIUtility.hotControl = id;
                        ev.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id)
                    {
                        divider = Mathf.Clamp(ev.mousePosition.x, 183, Mathf.Max(183, Mathf.Min(360, width - 560)));
                        ev.Use();
                        Repaint();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        ev.Use();
                    }
                    break;
            }
            Fill(new Rect(divider, r.y, 1, r.height), GUIUtility.hotControl == id || r.Contains(ev.mousePosition) ? Teal : Line);
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.MouseMove) Repaint();
            float w = position.width, h = position.height;
            Fill(new Rect(0, 0, w, h), InkColor);
            Fill(new Rect(0, 0, w, 54), Panel);
            Fill(new Rect(14, 13, 4, 27), Teal);
            Text(new Rect(28, 0, 170, 54), "战斗设计器", White, 19, true);
            if (!DrawHeader(w)) return;

            for (int i = 0; i < Tabs.Length; i++)
            {
                Rect r = new Rect(12 + 112 * i, 56, 109, 35);
                if (i == tab) Fill(new Rect(r.x, r.yMax - 3, r.width, 3), Teal);
                Text(r, Tabs[i], i == tab ? Teal : Muted, 13, i == tab, TextAnchor.MiddleCenter);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) Navigate(i);
            }
            DrawTesting(w);
            Fill(new Rect(0, 92, w, 1), Line);
            Fill(new Rect(0, 93, divider, h - 120), Panel);
            Splitter(w, h);
            GUILayout.BeginArea(new Rect(11, 99, divider - 22, h - 135));
            DrawLibrary();
            GUILayout.EndArea();
            float usable = w - divider - 56;
            GUILayout.BeginArea(new Rect(divider + 16, 98, usable + 23, h - 131));
            contents = EditorGUILayout.BeginScrollView(contents, false, false);
            GUILayout.BeginVertical(GUILayout.Width(usable));
            DrawPage(usable);
            GUILayout.Space(15);
            GUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
            Fill(new Rect(0, h - 27, w, 27), Panel);
            Footer(w, h);
        }
    }
}
