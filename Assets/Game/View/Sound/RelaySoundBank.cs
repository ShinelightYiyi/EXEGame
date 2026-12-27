using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon
{
    // Stable asset keys. Append future events before Count.
    public enum SoundCue
    {
        Step, Dash, Shot, Cut, BackCut, Finisher, Tap, Hit, Break, WarningBasic, Danger,
        Hurt, Parry, Cast, Shuffle, Ready, Invalid, Rage, Clear, Click, Laser, Thunder,
        Burst, Ward, Ember, Drone, WarningRed, WarningWhite, Point, PointsFull, UltimateFull,
        Draw, Deal, Confirm, Transition, Victory, Defeat, Count
    }

    public enum SoundBus { Warning, Combat, Ui }

    [Serializable]
    public sealed class SoundSetting
    {
        public SoundCue cue;
        public bool enabled=true;
        public float gain=1, pitch=1, gapMs;
        public AudioClip replacement;

        public string Error()
        {
            if((uint)cue>=(uint)SoundCue.Count)return "音效编号无效";
            if(!(gain>=0&&gain<=1.6f))return "音量倍率应在 0 至 1.6 之间";
            if(!(pitch>=.75f&&pitch<=1.25f))return "速度应在 0.75 至 1.25 之间";
            if(!(gapMs>=0&&gapMs<=1000))return "间隔应在 0 至 1000 毫秒之间";
            return null;
        }
    }

    public readonly struct SoundSpec
    {
        public readonly string Name;
        public readonly SoundBus Bus;
        public readonly float Gain;
        public readonly int GapMs,Priority;

        public SoundSpec(string name,SoundBus bus,float gain,int gapMs,int priority)
        {
            Name=name;Bus=bus;Gain=gain;GapMs=gapMs;Priority=priority;
        }
    }

    [CreateAssetMenu(menuName="霓虹断层/音效库",fileName="RelaySoundBank")]
    public sealed class RelaySoundBank : ScriptableObject
    {
        public const string AssetPath="Assets/Game/Resources/Neon/RelaySoundBank.asset";
        public const string ResourcePath="Neon/RelaySoundBank";
        public float master=1, warning=1, combat=1, ui=1;
        public List<SoundSetting> entries=Defaults();

        public static List<SoundSetting> Defaults()
        {
            var list=new List<SoundSetting>((int)SoundCue.Count);
            for(int i=0;i<(int)SoundCue.Count;i++)list.Add(new SoundSetting{cue=(SoundCue)i});
            return list;
        }
        public SoundSetting Find(SoundCue cue)
        {
            if(entries!=null)
                foreach(var item in entries)
                    if(item!=null && item.cue==cue)return item;
            return null;
        }
        public string Error()
        {
            if(!(master>=0&&master<=1&&warning>=0&&warning<=1&&combat>=0&&combat<=1&&ui>=0&&ui<=1))
                return "总音量与分组音量应在 0 至 1 之间。";
            if(entries==null)return "音效列表丢失。";
            ulong seen=0;
            foreach(var item in entries)
            {
                if(item==null)return "列表中有空项。";
                string label=Sounds.Spec(item.cue).Name;
                var issue=item.Error();
                if(issue!=null)return label+" 的"+issue+"。";
                ulong bit=1UL<<(int)item.cue;
                if((seen&bit)!=0)return "重复绑定「"+label+"」。";
                seen|=bit;
            }
            return entries.Count==(int)SoundCue.Count?null:"音效列表存在缺项，未设置的事件使用内置音色。";
        }
    }

    public static class Sounds
    {
        const SoundBus W=SoundBus.Warning,C=SoundBus.Combat,U=SoundBus.Ui;
        public static SoundSpec Spec(SoundCue id)=>id switch
        {
            SoundCue.Step=>new("短步",C,.22f,72,0),
            SoundCue.Dash=>new("冲刺",C,.43f,65,2),
            SoundCue.Shot=>new("短枪",C,.34f,58,1),
            SoundCue.Cut=>new("起斩",C,.44f,52,2),
            SoundCue.BackCut=>new("回斩",C,.44f,52,2),
            SoundCue.Finisher=>new("重斩",C,.54f,80,3),
            SoundCue.Tap=>new("轻击",C,.25f,52,1),
            SoundCue.Hit=>new("重击",C,.40f,47,2),
            SoundCue.Break=>new("击破",C,.46f,90,3),
            SoundCue.WarningBasic=>new("白圈 · 单脉冲",W,.34f,92,6),
            SoundCue.WarningRed=>new("红双弧 · 双脉冲",W,.39f,106,7),
            SoundCue.WarningWhite=>new("白刃 · 移出格子",W,.42f,105,8),
            SoundCue.Danger=>new("危险 · 经典版",W,.36f,80,5),
            SoundCue.Hurt=>new("受创",C,.57f,90,4),
            SoundCue.Parry=>new("完美格挡",C,.55f,100,6),
            SoundCue.Cast=>new("启动技能",C,.27f,66,1),
            SoundCue.Shuffle=>new("重整牌库",U,.35f,220,2),
            SoundCue.Ready=>new("就绪",C,.38f,200,4),
            SoundCue.Invalid=>new("不可操作",U,.28f,200,2),
            SoundCue.Rage=>new("狂暴",C,.55f,450,5),
            SoundCue.Clear=>new("清场 · 经典版",U,.50f,400,5),
            SoundCue.Click=>new("界面点击",U,.34f,44,3),
            SoundCue.Laser=>new("激光",C,.45f,47,3),
            SoundCue.Thunder=>new("闪电",C,.51f,79,3),
            SoundCue.Burst=>new("爆裂",C,.42f,52,3),
            SoundCue.Ward=>new("护盾",C,.41f,67,3),
            SoundCue.Ember=>new("余烬",C,.42f,80,3),
            SoundCue.Drone=>new("浮游炮",C,.37f,55,2),
            SoundCue.Point=>new("技能点到账",U,.34f,85,4),
            SoundCue.PointsFull=>new("技能点蓄满",U,.38f,175,5),
            SoundCue.UltimateFull=>new("终式就绪",U,.42f,310,5),
            SoundCue.Draw=>new("手牌补入",U,.29f,76,2),
            SoundCue.Deal=>new("候选牌发放",U,.36f,185,3),
            SoundCue.Confirm=>new("选牌确认",U,.40f,112,4),
            SoundCue.Transition=>new("场景切换",U,.34f,230,2),
            SoundCue.Victory=>new("结算 · 胜利",U,.49f,390,5),
            SoundCue.Defeat=>new("结算 · 失利",U,.43f,390,5),
            _=>new("未知音效",C,0,1000,0)
        };
        public static string BusName(SoundBus bus)=>bus switch
        {
            W=>"提示",C=>"战斗",_=>"界面"
        };
        public static float Volume(float value)=>float.IsNaN(value)||float.IsInfinity(value)?1:Mathf.Clamp01(value);
        public static SoundCue Warning(AttackKind kind)=>kind switch
        {
            AttackKind.Basic=>SoundCue.WarningBasic,AttackKind.Red=>SoundCue.WarningRed,
            AttackKind.White=>SoundCue.WarningWhite,_=>SoundCue.Count
        };
    }
}
