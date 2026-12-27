using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon.MotionLab
{
    // Serialized values. Do not reorder.
    public enum StageAction { Motion, Focus, Push, Wave }

    [Serializable]
    public sealed class StageStep
    {
        public string key="cue", motion;
        public StageAction action;
        public float at, beats, strength=1;
        public bool follow=true, right;
        public int cell;

        public StageCue Direction=>action switch
        {
            StageAction.Push=>StageCue.Push, StageAction.Wave=>StageCue.Wave, _=>StageCue.Focus
        };

        public string ResolveId(StageStyle style,MotionPlayer player)
        {
            if(action!=StageAction.Motion)
                return string.IsNullOrEmpty(motion)?style?.DirectionId(Direction):motion;
            var id=style?.Id(motion);
            return player!=null && player.Has(id)?id:motion;
        }

        // Authored duration includes all staggered parts. It does not depend on
        // a player's current accessibility settings or on the preview framerate.
        public float Seconds(float bpm,StageStyle style,MotionPlayer player)
        {
            if(beats>0)return beats*60/bpm;
            if(action!=StageAction.Motion)return StageDirector.Duration(Direction);
            return player?.Resolve(ResolveId(style,player))?.Length??0;
        }
    }

    /// <summary>A short visual arrangement. Start and length are in beats; zero length inherits the source.</summary>
    [Serializable]
    public sealed class StageSequence
    {
        public const int MaxSteps=32;
        public string id="stage.intro", title="开场 · 轨道对接";
        public float bpm=120;
        public List<StageStep> steps=new();

        public static StageSequence Intro()=>new StageSequence
        {
            steps=new List<StageStep>
            {
                new(){key="platform",motion=MotionIds.Board},
                new(){key="track",action=StageAction.Focus,at=.125f,beats=1.25f,strength=.72f},
                new(){key="wave",action=StageAction.Wave,at=.25f,beats=1.15f,strength=.69f},
                new(){key="heading",at=.5f,motion=MotionIds.Opening},
                new(){key="push",action=StageAction.Push,at=.75f,beats=.8f,strength=.7f},
                new(){key="signal",at=1.25f,motion=MotionIds.Point,beats=.5f}
            }
        };

        public string Error(StageStyle style,MotionPlayer player)
        {
            if(style==null || player==null)return "需要战斗表现及动效库。";
            if(!MotionRules.ValidId(id)||string.IsNullOrWhiteSpace(title))return "请填写有效编排 ID 和名称。";
            if(!MotionRules.In(bpm,30,300))return "每分钟节拍数须在 30 至 300 之间。";
            if(steps==null || steps.Count<1 || steps.Count>MaxSteps)return "编排须包含 1 至 32 个片段。";
            for(int i=0;i<steps.Count;i++)
            {
                var s=steps[i];
                if(s==null||!MotionRules.ValidId(s.key))return $"第 {i+1} 个片段需要英文、数字或点、短横线、下划线组成的唯一键。";
                if((uint)s.action>(uint)StageAction.Wave)return $"「{s.key}」的类型无效。";
                if(!MotionRules.In(s.at,0,300)||!MotionRules.In(s.beats,0,300)||!MotionRules.In(s.strength,.001f,2))
                    return $"「{s.key}」起拍和拍长须非负，强度须在 0.001 至 2 之间。";
                var clip=s.ResolveId(style,player);
                bool motion=s.action==StageAction.Motion;
                if((motion||!string.IsNullOrEmpty(clip))&&!player.Has(clip))
                    return $"「{s.key}」找不到动效「{clip}」。";
                if(!motion&&!s.follow&&(uint)s.cell>=16)return $"「{s.key}」目标格应为 0 至 15。";
                float start=s.at*60/bpm, duration=s.Seconds(bpm,style,player);
                if(!motion&&!MotionRules.In(duration,.12f,2))return $"「{s.key}」镜头或升降须为 0.12 至 2 秒。";
                if(!MotionRules.In(duration,.001f,60)||start+duration>60.00001f)
                    return $"「{s.key}」短于 1 毫秒或结束时刻超过 60 秒。";
                int overlap=0;
                for(int j=0;j<steps.Count;j++)
                {
                    var other=steps[j];
                    if(other==null||i==j)continue;
                    if(j<i&&other.key==s.key)return $"重复的片段键「{s.key}」。";
                    if(motion||s.action!=other.action||other.at>s.at)continue;
                    float gap=(s.at-other.at)*60/bpm;
                    if(gap<.099999f)return $"「{s.key}」与「{other.key}」同类调度的起点至少隔 0.1 秒。";
                    if(gap+.000001f<other.Seconds(bpm,style,player)&&++overlap>=2)
                        return $"「{s.key}」与两个同类调度同时播放。请错开拍点。";
                }
            }
            return null;
        }
    }

    [CreateAssetMenu(menuName="霓虹断层/舞台编排",fileName="StageSequence")]
    public sealed class StageSequenceAsset : ScriptableObject
    {
        public StageSequence sequence=StageSequence.Intro();
    }
}
