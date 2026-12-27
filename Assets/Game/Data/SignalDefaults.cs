using System.Collections.Generic;
using UnityEngine;

namespace Neon
{
    // The v2 database is authored separately. Never populate the shared v1 resource on startup.
    public static class SignalDefaults
    {
        static Beat B(int at, AttackKind kind, Aim aim, int power, Cue cue, Effect effect = Effect.Damage,
            int group = 1, int duration = 0, int warn = 0) => new Beat
        {
            kind = kind, aim = aim, power = power, effect = effect, cue = cue,
            tick = at, warn = warn, lockAt = warn, group = group, durationTicks = duration
        };

        public static Color ColorFor(AttackKind kind) => kind switch
        {
            AttackKind.Red => new Color32(227, 49, 62, 255),
            AttackKind.Blue => new Color32(44, 137, 246, 255),
            AttackKind.Grey => new Color32(132, 145, 161, 255),
            _ => new Color32(250, 252, 255, 255)
        };

        static Skill Card(string id, string title, int cost, string description, ChargeRule charge, params Beat[] beats)
        {
            var s = new Skill
            {
                id = id, title = title, cost = cost, description = description, charge = charge,
                beats = new List<Beat>(beats), tint = ColorFor(beats[0].kind)
            };
            return s;
        }

        public static Skill NewCard() => Card("skill","新技能",1,"同排攻击，可格挡。",ChargeRule.Hit,
            B(42,AttackKind.Red,Aim.Row,10,Cue.Slash));

        public static Skill Finisher(string id, bool player) => Card(id,"断层终式",0,
            "先挡红横斩，再离开起手锁定的纵列。",ChargeRule.None,
            B(60,AttackKind.Red,player ? Aim.Row : Aim.TargetRow,26,Cue.Slash),
            B(108,AttackKind.White,Aim.TargetColumn,22,Cue.Thunder,group:2));

        static Skill Empty(string id) => new Skill
        {
            id = id, title = "未装配", description = "", cost = 0, beats = new List<Beat>()
        };

        static EnemySpec Enemy(int i, string title, int hp, int wait, int rest, int normalTime, int normalPower,
            int skillTime, int skillPower, AttackKind kind, Aim aim, string skillTitle)
        {
            return new EnemySpec
            {
                title = title, hp = hp, delayTicks = wait, cooldownTicks = rest, skillCost = 2,
                ultEvery = i >= 2 ? 2 : 0, eliteOnly = i == 2,
                footwork = (EnemyFootwork)(i+1),
                stepEvery = i switch { 0=>2, 1=>3, 2=>1, _=>2 },
                stepTell = i switch { 0=>40, 1=>48, 2=>28, _=>34 },
                stepRest = i switch { 0=>18, 1=>20, 2=>12, _=>14 },
                phaseAt = i==3 ? 50 : 0, phaseCooldown = i==3 ? 42 : 0,
                normal = Card("normal_"+i, i == 2 ? "近斩" : "点射",0,"白圈普攻，按格挡或离开该行。",ChargeRule.None,
                    B(normalTime,AttackKind.Basic,Aim.TargetRow,normalPower,i == 2 ? Cue.Slash : Cue.Laser)),
                special = Card("special_"+i,skillTitle,0,kind == AttackKind.Red ? "红弧，可挡。" : "白刃，需移动。",ChargeRule.None,
                    B(skillTime,kind,aim,skillPower,kind == AttackKind.Red ? Cue.Laser : Cue.Thunder)),
                alternate = i == 3 ? Card("alternate_3","落雷",0,"离开起手格。",ChargeRule.None,
                    B(60,AttackKind.White,Aim.TargetCell,16,Cue.Thunder)) : Empty("alternate_"+i),
                ultimate = i >= 2 ? Finisher("ultimate_"+i,false) : Empty("ultimate_"+i)
            };
        }

        public static void Populate(CombatBook book)
        {
            book.version = 2;
            book.rules = new SignalRules();
            book.journey = new ExpeditionRules();
            book.openings = new OpeningSets();
            book.feel = new Feel { health = 120, maxEnergy = 5, energyRegen = 0, invincible = 0 };
            book.deck = new List<string> { "volta", "guard", "arc", "tag", "wisp", "lance" };
            book.reserve = new List<string> { "twin", "jolt" };
            book.ultimate = Finisher("ultimate",true);
            book.enemies = new List<EnemySpec>
            {
                Enemy(0,"浮游哨",60,90,78,84,6,84,10,AttackKind.White,Aim.TargetCell,"定点斩"),
                Enemy(1,"轨道炮",110,90,90,66,7,90,18,AttackKind.Red,Aim.TargetRow,"重炮"),
                Enemy(2,"刃螳",135,75,66,54,9,72,14,AttackKind.White,Aim.TargetColumn,"白刃纵切"),
                Enemy(3,"天枢零式",415,72,48,54,9,78,18,AttackKind.Red,Aim.PairRows,"双轨重炮")
            };
            book.skills = new List<Skill>
            {
                Card("arc","光轨斩",2,"同排两次各 13 伤。挡住首段可消解追斩。",ChargeRule.Hit,
                    B(42,AttackKind.Red,Aim.Row,13,Cue.Slash),
                    B(55,AttackKind.Red,Aim.Row,13,Cue.Slash)),
                Card("guard","镜面盾",1,"获得 12 盾，持续 2 秒。吸收伤害时蓄能。",ChargeRule.Absorb,
                    B(8,AttackKind.Blue,Aim.Self,12,Cue.Ward,Effect.Shield,duration:240)),
                Card("tag","追迹弹",1,"同排首个目标受 8 伤，3 秒内下次主动命中追加 5 伤。",ChargeRule.Hit,
                    B(36,AttackKind.Red,Aim.First,8,Cue.Laser),
                    B(36,AttackKind.Red,Aim.First,5,Cue.Burst,Effect.Mark,duration:360)),
                Card("volta","天雷引",1,"锁定对方当前单格，造成 10 伤。移格可避。",ChargeRule.Hit,
                    B(54,AttackKind.White,Aim.TargetCell,10,Cue.Thunder)),
                Card("wisp","归流",1,"后撤一格，72 刻内下一枪命中追加 5 伤。",ChargeRule.Boost,
                    B(12,AttackKind.Blue,Aim.Self,-1,Cue.Dash,Effect.Move),
                    B(12,AttackKind.Blue,Aim.Self,5,Cue.Ward,Effect.BoostShot,duration:72)),
                Card("ember","烬雨",3,"依次打击两条预告行，每次 12 伤。移出对应行。",ChargeRule.Hit,
                    B(66,AttackKind.White,Aim.TargetRow,12,Cue.Ember),
                    B(102,AttackKind.White,Aim.OtherRow,12,Cue.Ember,group:2)),
                Card("twin","离弦",2,"上下邻排各受 20 伤，当前行安全。",ChargeRule.Hit,
                    B(48,AttackKind.Red,Aim.AdjacentRows,20,Cue.Laser)),
                Card("jolt","断路",2,"对应列 14 伤，换牌冷却增加 1 秒。横移可避。",ChargeRule.Hit,
                    B(60,AttackKind.White,Aim.Column,14,Cue.Thunder),
                    B(60,AttackKind.White,Aim.Column,1,Cue.Burst,Effect.DelaySwap,duration:120)),
                Card("drone","纸鸢",2,"部署浮游炮，三发白圈各 5 伤。逐发可挡。",ChargeRule.Hit,
                    B(18,AttackKind.Blue,Aim.Self,1,Cue.Drone,Effect.Summon,duration:174),
                    B(72,AttackKind.Basic,Aim.TargetRow,5,Cue.Laser,group:2,warn:39),
                    B(132,AttackKind.Basic,Aim.TargetRow,5,Cue.Laser,group:3,warn:99),
                    B(192,AttackKind.Basic,Aim.TargetRow,5,Cue.Laser,group:4,warn:159)),
                Card("rift","裂界",2,"封锁相邻空格 1.5 秒。阻止移动后蓄能。",ChargeRule.BlockMove,
                    B(48,AttackKind.Grey,Aim.EmptyPair,2,Cue.Burst,Effect.Fracture,duration:180)),
                Card("lance","流星刺",2,"前进一格后刺穿起手行，造成 23 伤。",ChargeRule.Hit,
                    B(12,AttackKind.Blue,Aim.Self,1,Cue.Dash,Effect.Move),
                    B(42,AttackKind.Red,Aim.Row,23,Cue.Slash,group:2)),
                Card("wave","环城脉冲",3,"预告两行各受 30 伤。可挡或换行。",ChargeRule.Hit,
                    B(66,AttackKind.Red,Aim.PairRows,30,Cue.Thunder))
            };
            book.Find("ember").upgradeHaste = 30;
            book.Find("rift").releaseTick = 36;
            book.Find("lance").tint = ColorFor(AttackKind.Red);
            book.Find("wave").after = 30;
        }
    }
}
