using System.Collections.Generic;
using UnityEngine;

namespace Neon
{
    // A starter kit, never applied over the designer's saved database on scene load.
    public static class BookDefaults
    {
        public static void Populate(CombatBook b)
        {
            b.version = 1;
            b.feel = new Feel();
            b.enemies = new List<EnemySpec>
            {
                new EnemySpec { title="浮游哨", hp=165, damage=14, warning=.98f, cooldown=1.52f },
                new EnemySpec { title="轨道炮", hp=210, damage=18, warning=1.24f, cooldown=2.05f },
                new EnemySpec { title="刃螳", hp=245, damage=19, warning=.88f, cooldown=1.37f },
                new EnemySpec { title="天枢 · 零式", hp=2400, damage=31, delay=1.1f, warning=.94f, cooldown=.85f }
            };
            b.deck = new List<string>{"arc","guard","tag","volta","wisp","ember"};
            b.skills = new List<Skill>();
            Add(b,"arc","光轨斩","贯穿同排，造成两段伤害",2,"53F1DF",
                Hit(.09f,Effect.Damage,Aim.Row,Cue.Slash,33),Hit(.21f,Effect.Damage,Aim.Row,Cue.Slash,36));
            Add(b,"guard","镜面盾","获得 24 点护盾，持续至本场结束",1,"80FBC1",
                Hit(.04f,Effect.Shield,Aim.Self,Cue.Ward,24));
            Add(b,"tag","追迹弹","同排首个目标易伤 50%，持续 5 秒",1,"FF9796",
                Hit(.06f,Effect.Damage,Aim.First,Cue.Laser,25),Hit(.06f,Effect.Mark,Aim.First,Cue.Burst,50,5));
            Add(b,"volta","天雷引","轰击敌区对应格及相邻十字区域",2,"FFC662",
                Hit(.2f,Effect.Damage,Aim.Cross,Cue.Thunder,105));
            Add(b,"wisp","归流","自动追击最近目标，恢复 1 点能量",0,"7DD9FF",
                Hit(.08f,Effect.Damage,Aim.Nearest,Cue.Drone,19),Hit(.14f,Effect.Charge,Aim.Self,Cue.Ward,1));
            Add(b,"ember","烬雨","全场点燃，每秒 12 伤害，持续 4 秒",3,"FF8060",
                Hit(.14f,Effect.Burn,Aim.All,Cue.Ember,12,4));
            Add(b,"twin","离弦","穿过上下两条邻排，避开当前行",1,"A7ADFF",
                Hit(.09f,Effect.Damage,Aim.AdjacentRows,Cue.Laser,65));
            Add(b,"jolt","断路","锁定最近目标，令其眩晕 1.8 秒",2,"CE97FF",
                Hit(.09f,Effect.Damage,Aim.Nearest,Cue.Thunder,44),Hit(.09f,Effect.Stun,Aim.Nearest,Cue.Burst,1,1.8f));
            Add(b,"drone","纸鸢","召唤浮游炮，每秒追击一次，共 6 秒",2,"7FDBFF",
                Hit(.13f,Effect.Summon,Aim.Self,Cue.Drone,19,6));
            Add(b,"rift","裂界","轰击敌区中间两列，破坏地面 5 秒",3,"FFC37C",
                Hit(.18f,Effect.Damage,Aim.Mask,Cue.Burst,100,1,0x6666),
                Hit(.2f,Effect.Fracture,Aim.Mask,Cue.Ember,1,5,0x6666));
            Add(b,"lance","流星刺","前进一格，随后贯穿本行",2,"65FBEC",
                Hit(0,Effect.Move,Aim.Self,Cue.Dash,1),Hit(.12f,Effect.Damage,Aim.Row,Cue.Slash,91));
            Add(b,"wave","环城脉冲","场上所有目标承受一次重击",4,"C0A8FF",
                Hit(.23f,Effect.Damage,Aim.All,Cue.Thunder,98));
        }

        static Beat Hit(float time, Effect effect, Aim aim, Cue cue, int power, float seconds=2, int mask=0x0660) =>
            new Beat { time=time,effect=effect,aim=aim,cue=cue,power=power,duration=seconds,mask=mask };

        static void Add(CombatBook b,string id,string name,string description,int cost,string hex,params Beat[] beats)
        {
            ColorUtility.TryParseHtmlString("#"+hex,out var color);
            b.skills.Add(new Skill { id=id,title=name,description=description,tint=color,cost=cost,
                recovery=.36f, cancelAt=.24f, beats=new List<Beat>(beats) });
        }
    }
}
