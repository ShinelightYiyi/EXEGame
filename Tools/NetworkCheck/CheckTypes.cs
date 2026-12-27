// Used only by Check.ps1 outside Assets. No replacement for the combat simulation.
using System;
namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Class)]
    sealed class CreateAssetMenuAttribute : Attribute { public string fileName, menuName; }
    public class ScriptableObject { }
    public class Sprite { }
    public class AudioClip { }
    public struct Color { public Color(float r, float g, float b) { } }
    public struct Color32
    {
        public Color32(byte r, byte g, byte b, byte a) { }
        public static implicit operator Color(Color32 c) => default;
    }
    public class AnimationCurve
    {
        public static AnimationCurve EaseInOut(float a, float b, float c, float d) => new AnimationCurve();
    }
}
