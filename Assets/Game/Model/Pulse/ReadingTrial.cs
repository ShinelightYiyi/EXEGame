using System;

namespace Neon.Pulse
{
    public enum ReadingMark
    {
        Waiting, Perfect, Block, Moved, Avoided, WrongGuard, Early, Late, Missed, Busy, Stayed
    }

    public struct ReadingAttempt
    {
        public AttackKind Kind;
        public ReadingMark Mark;
        public int At, Offset;
        public bool Correct=>Mark is ReadingMark.Perfect or ReadingMark.Block or ReadingMark.Moved;
        public bool Safe=>Correct||Mark==ReadingMark.Avoided;
    }

    // This is a normal training fight, driven by the same movement, guard, wall,
    // hit and order processing as combat. Only the questions and scoring differ.
    public sealed class ReadingTrial
    {
        public const int Count=20, Target=18, LateWindow=22;
        public readonly int Seed;
        public readonly Fight Fight;
        public readonly ReadingAttempt[] Attempts=new ReadingAttempt[Count];
        readonly Skill[] questions=new Skill[Count];
        readonly int[] delay=new int[Count];
        int next=84,guard,move;
        public int Done {get;private set;}
        public int Correct {get;private set;}
        public int Perfect {get;private set;}
        public int BestChain {get;private set;}
        public int Chain {get;private set;}
        public int LastHit {get;private set;}
        public bool Slowed {get;private set;}
        public Strike Active {get;private set;}
        public bool Complete=>Done==Count&&Fight.Tick>=LastHit+106;
        public int Number=>Math.Min(Count,Done+(Active==null?0:1));
        public int Total(ReadingMark mark)
        {
            int n=0;
            for(int i=0;i<Done;i++)if(Attempts[i].Mark==mark)n++;
            return n;
        }

        public ReadingTrial(CombatBook book,int seed)
        {
            Seed=seed;
            Fight=new Fight(book,seed,false,true);
            Fight.AddHero(0,6);
            Fight.AddEnemy(0,6);
            // Keep seven basic rings, seven blades and six red attacks. Reusing
            // the seed also reproduces the gaps and progressively shorter tells.
            var order=new int[Count];
            for(int i=0;i<Count;i++)order[i]=i%3;
            for(int i=Count-1;i>0;i--)
            {
                int k=Fight.Next(i+1);
                (order[k],order[i])=(order[i],order[k]);
            }
            for(int i=0;i<Count;i++)
            {
                int type=order[i];
                var enemy=book.enemies[type==2?1:0].ForEncounter();
                var skill=type==0?enemy.normal:enemy.special;
                var kind=type switch{0=>AttackKind.Basic,1=>AttackKind.White,_=>AttackKind.Red};
                if(skill?.beats==null||skill.beats.Count!=1||skill.beats[0].kind!=kind||
                    skill.beats[0].effect!=Effect.Damage)
                    throw new ArgumentException("混合练习需要浮游哨的单段白圈和白刃，以及轨道炮的单段红弧。");
                // The range always locks on the current location when shown.
                // Use copies so the exercise never rewrites authored attacks.
                var hit=skill.beats[0];
                hit.aim=type==1?Aim.TargetCell:Aim.TargetRow;
                int floor=type==1?Math.Max(36,book.rules.moveTicks+24):Math.Max(36,book.rules.perfectTicks+20);
                int pace=i<6?100:i<14?86:74;
                hit.tick=Math.Max(floor,(hit.tick-hit.warn)*pace/100);
                hit.warn=hit.lockAt=0;
                questions[i]=skill;
                delay[i]=Math.Max(54,book.rules.guardRecovery+22)+Fight.Next(31);
                Attempts[i].Kind=kind;
            }
        }

        public void Step(Order input,bool slow=false)
        {
            if(Complete)return;
            Slowed|=slow;
            if(input.Key is not (Act.Guard or Act.Step or Act.Dash))input=default;
            var f=Fight;
            f.Step(input);
            int now=f.Tick;
            if(Active==null)
            {
                if(Done>0&&now-LastHit<=LateWindow)
                {
                    ref var last=ref Attempts[Done-1];
                    bool relevant=last.Kind==AttackKind.White?input.Key is Act.Step or Act.Dash:input.Key==Act.Guard;
                    if(relevant&&last.Mark==ReadingMark.Missed)
                    {
                        last.Mark=ReadingMark.Late;
                        last.Offset=now-LastHit;
                    }
                }
                if(Done==Count||now<next)return;
                guard=move=0;
                f.Preview(f.B,questions[Done]);
                Active=f.Pending[f.Pending.Count-1];
                return;
            }
            if(input.Key==Act.Guard)guard=now;
            if(input.Key is Act.Step or Act.Dash)move=now;
            if(now<Active.At)return;

            ref var a=ref Attempts[Done];
            a.At=LastHit=now;
            a.Mark=Grade(f,ref a);
            if(a.Correct)
            {
                Correct++;
                if(a.Mark==ReadingMark.Perfect)Perfect++;
                BestChain=Math.Max(BestChain,++Chain);
            }
            else Chain=0;
            next=now+delay[Done++];
            Active=null;
        }

        ReadingMark Grade(Fight f,ref ReadingAttempt attempt)
        {
            foreach(var e in f.Events)
            {
                if(e.Source!=0||e.Hit!=Active)continue;
                if(e.Kind==PulseEvent.Perfect||e.Kind==PulseEvent.Block)
                {
                    attempt.Offset=-e.Value;
                    return e.Kind==PulseEvent.Perfect?ReadingMark.Perfect:ReadingMark.Block;
                }
            }
            bool white=Active.Kind==AttackKind.White;
            if(!Active.Hits(f.A))
            {
                attempt.Offset=f.A.MovedAt-f.Tick;
                return white?ReadingMark.Moved:ReadingMark.Avoided;
            }
            if(white)
            {
                if(guard>0)return ReadingMark.WrongGuard;
                if(move==0)return ReadingMark.Missed;
                if(f.A.Moving)
                {
                    attempt.Offset=f.A.Arrival-f.Tick;
                    return ReadingMark.Late;
                }
                return ReadingMark.Stayed;
            }
            if(guard==0)return ReadingMark.Missed;
            attempt.Offset=guard-f.Tick;
            return f.A.LastGuard>=Active.Warn&&f.Tick-f.A.LastGuard>=f.Rules.guardTicks?
                ReadingMark.Early:ReadingMark.Busy;
        }
    }
}
