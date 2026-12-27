using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon.MotionLab
{
    // Numeric values are part of the asset schema. Append new channels at the end.
    public enum Channel { X, Y, Angle, Scale, Alpha, Progress, Glow, Shake, Zoom, Trail }
    public enum Easing { Linear, Smooth, OutCubic, InCubic, BackOut, Custom }

    [Serializable]
    public sealed class MotionTrack
    {
        public string name = "新片段";
        public bool enabled = true;
        public Channel channel = Channel.Alpha;
        public float start, duration = .1f, from, to = 1, intensity = 1;
        public Easing easing = Easing.OutCubic;
        public AnimationCurve curve;
        public float End => start + duration;
    }

    [Serializable]
    public sealed class MotionMarker
    {
        public string id = "cue", name = "提示";
        public float time;
    }

    [Serializable]
    public sealed class MotionClip
    {
        public string id = "new.motion", name = "新动效";
        public float duration = .25f, stagger, intensity = 1;
        public int parts = 1;
        public List<MotionTrack> tracks = new List<MotionTrack>();
        public List<MotionMarker> markers = new List<MotionMarker>();
        public float Length => duration + stagger * (parts - 1);

        // Authored order is not playback order. Equal start times on a single
        // channel would be ambiguous, so overlapping intervals are rejected.
        public string Error()
        {
            if (!MotionRules.ValidId(id)) return "动效 ID 只能使用英文字母、数字、点、下划线和短横线，最长 64 个字符。";
            if (string.IsNullOrWhiteSpace(name)) return "请填写动效名称。";
            if (!MotionRules.In(duration,.001f,60)) return "单件时长须在 0.001 至 60 秒之间。";
            if (!MotionRules.In(intensity,0,2)) return "动效强度须在 0 至 2 之间。";
            if (parts<1 || parts>64 || !MotionRules.In(stagger,0,10)) return "分件数量须在 1 至 64 之间，间隔须在 0 至 10 秒之间。";
            if (tracks==null || tracks.Count>128) return "单个动效最多支持 128 个片段。";
            for (int i=0;i<tracks.Count;i++)
            {
                MotionTrack t=tracks[i];
                if (t==null) return "存在空片段。";
                if (!t.enabled) continue;
                if ((uint)t.channel>(uint)Channel.Trail || (uint)t.easing>(uint)Easing.Custom)
                    return "存在未知的通道或缓动。";
                if (!MotionRules.In(t.start,0,duration) || !MotionRules.In(t.duration,.001f,duration) || t.End>duration+.00001f)
                    return $"片段「{t.name}」超出单件时长，或短于 1 毫秒。";
                if (!MotionRules.In(t.from,-100000,100000) || !MotionRules.In(t.to,-100000,100000) ||
                    !MotionRules.In(t.intensity,0,2)) return $"片段「{t.name}」的数值或强度无效。";
                if (t.easing==Easing.Custom && (t.curve==null || t.curve.length<2))
                    return $"片段「{t.name}」的自定义曲线至少需要两个关键帧。";
                for (int j=0;j<i;j++)
                {
                    var prev=tracks[j];
                    if (prev.enabled && prev.channel==t.channel &&
                        t.start<prev.End-.00001f && prev.start<t.End-.00001f)
                        return $"「{prev.name}」和「{t.name}」在同一通道重叠。请移动片段或使用顺接。";
                }
            }
            if (markers==null || markers.Count>32) return "全段最多支持 32 个标记。";
            for (int i=0;i<markers.Count;i++)
            {
                var marker=markers[i];
                if (marker==null || !MotionRules.ValidId(marker.id) || !MotionRules.In(marker.time,0,Length+.00001f))
                    return "标记 ID 无效或时刻超出总时长。";
                for (int j=0;j<i;j++) if (markers[j].id==marker.id)
                    return $"重复的标记 ID「{marker.id}」。";
            }
            return null;
        }
    }

    public static class MotionRules
    {
        public static bool In(float n,float lo,float hi) => n>=lo && n<=hi;
        public static bool ValidId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length>64) return false;
            foreach (char c in value)
                if (!(c>='a' && c<='z' || c>='A' && c<='Z' || c>='0' && c<='9' ||
                      c=='-' || c=='_' || c=='.')) return false;
            return true;
        }
    }

    [CreateAssetMenu(menuName="霓虹断层/动效库", fileName="MotionLibrary")]
    public sealed class MotionLibrary : ScriptableObject
    {
        public const string ResourcePath="Neon/MotionLibrary";
        public const string AssetPath="Assets/Game/Motion/Resources/Neon/MotionLibrary.asset";
        public List<MotionClip> clips = new List<MotionClip>();

        public string Error()
        {
            if (clips==null || clips.Count==0) return "动效库为空。";
            for (int i=0;i<clips.Count;i++)
            {
                var clip=clips[i];
                if (clip==null) return "动效库含空条目。";
                string issue=clip.Error();
                if (issue!=null) return $"「{clip.name}」{issue}";
                for (int j=0;j<i;j++) if (clips[j].id==clip.id) return $"重复的动效 ID「{clip.id}」。";
            }
            return null;
        }
    }
}
