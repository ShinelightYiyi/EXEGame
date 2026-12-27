using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon
{
    public enum Aim { Row, First, Cross, All, Mask, Self, AdjacentRows, Nearest, TargetCell, TargetRow, TargetColumn, Column, PairRows, OtherRow, EmptyPair }
    public enum Effect { Damage, Shield, Charge, Mark, Stun, Move, Heal, Burn, Fracture, Summon, BoostShot, DelaySwap }
    public enum Cue { Slash, Laser, Thunder, Burst, Ward, Dash, Ember, Drone }
    [Serializable]
    public sealed class Beat
    {
        public AttackKind kind;
        public int tick, warn, lockAt, group = 1, durationTicks;
        internal Beat Copy()=>(Beat)MemberwiseClone();
        public bool Blockable => kind == AttackKind.Basic || kind == AttackKind.Red;
        public float time = .12f;
        public Effect effect;
        public Aim aim;
        public Cue cue;
        public int power = 40;
        // Pulse-only. Signed movement is measured on a four-cell row. Terrain and
        // deployment may legitimately have no magnitude beyond their timeline.
        public bool ValidSignalPower => effect switch
        {
            Effect.Move => power>=-3 && power<=3 && power!=0,
            Effect.Fracture or Effect.Summon => power>=0,
            _ => power>0
        };

        public bool MatchesDamage(Beat b)=>b!=null && b.effect==Effect.Damage && b.tick==tick &&
            b.group==group && b.aim==aim && (aim!=Aim.Mask || b.mask==mask);

        public float duration = 2;
        public int mask = 0x0660;
        public AudioClip sound;
        public Sprite sprite;
        // Pulse presentation only. Zero inherits the scene/default value.
        public float fxIntensity, fxWidth, fxLife;
        public string fxMotion = "";
    }

    [Serializable]
    public sealed class Skill
    {
        public string id = "pulse", title = "脉冲", description = "贯穿当前横排";
        public int cost = 2;
        public int commit, after = 18, releaseTick;
        // Applied to a private copy only after a workshop upgrade.
        public int upgradeHaste;
        public Skill ForEncounter()
        {
            var copy=(Skill)MemberwiseClone();
            copy.beats=new List<Beat>(beats.Count);
            foreach(var beat in beats)copy.beats.Add(beat.Copy());
            return copy;
        }
        public ChargeRule charge;
        // A deploy action releases the caster before its autonomous shots execute.
        // Deployment cards retain their blue class even when the deployed unit fires blockable shots.
        public AttackKind Category
        {
            get
            {
                if (beats == null || beats.Count == 0 || beats[0] == null) return AttackKind.None;
                if (beats[0].effect == Effect.Summon) return AttackKind.Blue;
                foreach (var b in beats)
                    if (b != null && b.effect == Effect.Damage) return b.kind;
                return beats[0].kind;
            }
        }
        // A stray deployment event must never truncate a later active attack.
        // Both automatic and manual release use the same deployment contract.
        public bool ValidDeployment
        {
            get
            {
                if(beats==null)return false;
                foreach(var b in beats)
                    if(b?.effect==Effect.Summon)return beats[0]?.effect==Effect.Summon && CanReleaseEarly;
                return true;
            }
        }
        public int EndTick => releaseTick>0 && ValidRelease ? releaseTick : AutomaticEndTick;
        public bool ValidRelease => releaseTick==0 ? ValidDeployment : CanReleaseEarly &&
            releaseTick>=MinimumReleaseTick && releaseTick<=AutomaticEndTick;
        public int MinimumReleaseTick
        {
            get
            {
                int first=Math.Max(1,commit);
                if(beats!=null && beats.Count>0 && beats[0]?.effect==Effect.Summon)
                    first=Math.Max(first,beats[0].tick);
                return first;
            }
        }
        public bool CanReleaseEarly
        {
            get
            {
                if(beats==null || beats.Count==0 || beats[0]==null)return false;
                var first=beats[0];
                if(first.effect==Effect.Summon)
                {
                    if(first.kind!=AttackKind.Blue || first.aim!=Aim.Self || !first.ValidSignalPower ||
                        first.tick<Math.Max(commit,1) || first.warn<0 || first.lockAt<first.warn ||
                        first.tick<first.lockAt || beats.Count<2)return false;
                    for(int i=1;i<beats.Count;i++)
                    {
                        var shot=beats[i];
                        if(shot==null || shot.effect!=Effect.Damage || shot.aim==Aim.Self || !shot.ValidSignalPower ||
                            shot.tick<beats[i-1].tick ||
                            !(shot.Blockable || shot.kind==AttackKind.White) || shot.warn<first.tick ||
                            shot.lockAt<shot.warn || shot.tick<shot.lockAt ||
                            (shot.kind==AttackKind.White && shot.tick-shot.lockAt<36))return false;
                    }
                    return true;
                }
                foreach(var b in beats)
                    if(b==null || b.effect!=Effect.Fracture || b.kind!=AttackKind.Grey ||
                        (b.aim!=Aim.EmptyPair && b.aim!=Aim.Mask))return false;
                return true;
            }
        }
        public int AutomaticEndTick
        {
            get
            {
                int last = commit;
                if (beats != null)
                    foreach (var b in beats)
                    {
                        if (b == null) continue;
                        last = Math.Max(last,b.tick);
                        if (b.effect == Effect.Summon && ValidDeployment) break;
                    }
                return last + after;
            }
        }
        public float recovery = .32f, cancelAt = .18f;
        public Color tint = new Color(.2f,.94f,.93f);
        public Sprite icon;
        public List<Beat> beats = new List<Beat> { new Beat() };
    }

    [Serializable]
    public sealed class Feel
    {
        public int health = 180, maxEnergy = 6, bullet = 6, blade = 23;
        public float energyRegen = 1.16f, shuffle = 1.25f;
        public float move = .112f, repeat = .15f, buffer = .16f;
        public float dashDuration = .135f, dashCooldown = .93f, invincible = .205f, perfect = .175f;
        public int dashDistance = 2;
        public float shotInterval = .225f, windup = .078f, recovery = .33f, cancel = .155f, comboWindow = .64f;
        public float hitStop = .04f, shake = 3.5f, flash = .092f, knockback = 5, pace = 1;
        public float perspective = 1, cameraFollow = 1, cameraPunch = 1, lensFx = 1;
        public AnimationCurve ease = AnimationCurve.EaseInOut(0,0,1,1);
    }

    public enum EnemyFootwork { Fixed, Patrol, Range, Chase, Flank }

    [Serializable]
    public sealed class EnemySpec
    {
        public string title = "巡逻机";
        public int hp = 135, damage = 13;
        public int delayTicks = 90, cooldownTicks = 84, skillCost = 2, ultEvery;
        public bool eliteOnly;
        public EnemyFootwork footwork;
        public int stepEvery, stepTell, stepRest, phaseAt, phaseCooldown;
        public Skill normal, special, alternate, ultimate;
        public EnemySpec ForEncounter()
        {
            var copy=(EnemySpec)MemberwiseClone();
            copy.normal=normal?.ForEncounter();copy.special=special?.ForEncounter();
            copy.alternate=alternate?.ForEncounter();copy.ultimate=ultimate?.ForEncounter();
            return copy;
        }
        public float delay = 1.25f, warning = .95f, cooldown = 1.65f;
    }

    // Run-only values never alter a duel. Damage deltas leave authored base
    // damage meaningful when an individual skill is edited in the workshop.
    [Serializable]
    public sealed class ExpeditionRules
    {
        public int eliteHealth=45, elitePeriod=1, bossHealth=34;
        public int bossSpecialRelief=2, bossFinishRelief=4;
        public int draftHeal=0, skipHeal=10, lastDraftHeal=5, lastSkipHeal=8;
        public int normalHeal=15, normalRevenue=30, dangerRevenue=48;
        public int repairCost=22, repairHp=25, upgradeCost=38, removeCost=24;
        public bool Valid =>
            eliteHealth>=0&&elitePeriod>=0&&bossHealth>=0&&bossSpecialRelief>=0&&bossFinishRelief>=0&&
            draftHeal>=0&&skipHeal>=0&&lastDraftHeal>=0&&lastSkipHeal>=0&&normalHeal>=0&&
            normalRevenue>=0&&dangerRevenue>=0&&repairCost>=0&&repairHp>0&&upgradeCost>=0&&removeCost>=0;
    }

    [CreateAssetMenu(fileName = "CombatBook", menuName = "霓虹断层/战斗数据库")]
    public sealed class CombatBook : ScriptableObject
    {
        public const string Path = "Assets/Game/Resources/Neon/CombatBook.asset";
        public const string SignalPath = "Assets/Game/Resources/Neon/SignalBook.asset";
        public int version = 1;
        public SignalRules rules;
        public ExpeditionRules journey=new ExpeditionRules();
        public Skill ultimate;
        public List<string> reserve = new List<string>();
        public OpeningSets openings = new OpeningSets();
        public Feel feel = new Feel();
        public List<Skill> skills = new List<Skill>();
        public List<string> deck = new List<string>();
        public List<EnemySpec> enemies = new List<EnemySpec>();
        public Skill Find(string id) => skills.Find(s => s != null && s.id == id);
    }

    // Bound at the application composition root. No UnityEditor dependency at runtime.
    public static class LabBridge
    {
        public static Action<string> Preview; // id or null -> reset a target dummy encounter
        public static Action Exit;
        public static Action<string> PreviewSignal;
        public static Action ExitSignal;
        public static Func<string> Status;
        public static void Unbind() { Preview = null; Exit = null; PreviewSignal = null; ExitSignal = null; Status = null; }
    }
}
