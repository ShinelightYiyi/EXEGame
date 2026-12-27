using UnityEditor;
using UnityEngine;

namespace Neon.Editor
{
    // Only draw custom surfaces inside this window. Never modify the shared Editor skin.
    internal static class DesignerUI
    {
        public static readonly Color InkColor = new Color32(17, 25, 39, 255);
        public static readonly Color Panel = new Color32(24, 35, 51, 255);
        public static readonly Color Field = new Color32(36, 50, 67, 255);
        public static readonly Color Line = new Color32(53, 73, 92, 255);
        public static readonly Color Teal = new Color32(79, 228, 198, 255);
        public static readonly Color Gold = new Color32(255, 188, 96, 255);
        public static readonly Color Alert = new Color32(255, 131, 121, 255);
        public static readonly Color White = new Color32(235, 243, 249, 255);
        public static readonly Color Muted = new Color32(164, 187, 207, 255);
        static GUIStyle label;
        static GUIStyle note;

        public static Rect Row(float h = 24) => GUILayoutUtility.GetRect(1, 8000, h, h, GUILayout.ExpandWidth(true));
        public static void Fill(Rect area, Color color) => EditorGUI.DrawRect(area, color);
        public static void Text(Rect area, string text, Color color, int size = 12, bool bold = false,
            TextAnchor alignment = TextAnchor.MiddleLeft, string tip = "")
        {
            if (label == null)
            {
                label = new GUIStyle(EditorStyles.label)
                {
                    clipping = TextClipping.Clip, padding = new RectOffset(), margin = new RectOffset()
                };
            }
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = alignment;
            label.normal.textColor = label.hover.textColor = color;
            GUI.Label(area, new GUIContent(text, tip), label);
        }

        public static void Hint(string text, bool warning = false)
        {
            if (note == null)
                note = new GUIStyle(EditorStyles.wordWrappedLabel)
                {
                    fontSize = 12, padding = new RectOffset(3, 3, 4, 5)
                };
            note.normal.textColor = warning ? Gold : Muted;
            GUILayout.Label(text, note, GUILayout.ExpandWidth(true));
        }

        public static void Heading(string name, string meta = "")
        {
            GUILayout.Space(9);
            var r = Row(29);
            Fill(new Rect(r.x, r.y + 6, 3, r.height - 12), Teal);
            Text(new Rect(r.x + 10, r.y, r.width - 10, r.height), name, White, 14, true);
            if (r.width > 270)
                Text(r, meta, Muted, 11, false, TextAnchor.MiddleRight);
            GUILayout.Space(4);
        }

        public static bool Press(Rect rect, string text, string tip, bool active = false, bool caution = false)
        {
            bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
            var accent = caution ? Gold : Teal;
            Fill(rect, active ? accent : hover ? Line : Field);
            Text(rect, text, !GUI.enabled ? Muted : active ? InkColor : caution ? Gold : White,
                12, active, TextAnchor.MiddleCenter);
            return GUI.Button(rect, new GUIContent("", tip), GUIStyle.none);
        }

        public static bool Button(string text, string tip, bool active = false, bool caution = false) =>
            Press(Row(26), text, tip, active, caution);

        public static Rect ValueRow(string title, string tip, float labelWidth = 106)
        {
            var r = Row(23);
            Text(new Rect(r.x + 3, r.y, labelWidth - 3, r.height), title, White, 12, false, TextAnchor.MiddleLeft, tip);
            return new Rect(r.x + labelWidth, r.y + 2, Mathf.Max(1, r.width - labelWidth), r.height - 4);
        }

        public static string Input(string title, string value, string tip) =>
            EditorGUI.TextField(ValueRow(title, tip), value ?? "");
        public static int Integer(string title, int value, string tip) =>
            EditorGUI.IntField(ValueRow(title, tip), value);
        public static float Number(string title, float value, string tip, float minimum = 0)
        {
            var edited = EditorGUI.FloatField(ValueRow(title, tip), value);
            if (edited == value) return value;
            if (float.IsNaN(edited) || float.IsInfinity(edited)) return value;
            return Mathf.Max(edited, minimum);
        }
        public static bool Toggle(string title, bool value, string tip) =>
            EditorGUI.Toggle(ValueRow(title, tip), value);
    }
}
