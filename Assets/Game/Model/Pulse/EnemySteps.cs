using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    public sealed partial class Fight
    {
        // Per-encounter state only. No prediction of a hero's order, deck, or pending attacks.
        sealed class Footwork
        {
            public int Attacks, Steps, PhaseSkills, Direction=1;
            public int PlanAt=-1, Target=-1, Begin, Depart, Via=-1;
        }
        Dictionary<Unit,Footwork> footwork;

        public bool SecondPhase(Unit u)
        {
            if(Duel || Training || u==null || !u.Alive || u.Enemy==null)return false;
            int threshold=u.Enemy.phaseAt;
            return threshold>0 && (long)u.Hp*100<=(long)u.Max*threshold;
        }

        // Local enemy-board coordinates, absolute simulation ticks. During travel use Unit.Destination.
        public bool TryEnemyStep(Unit u,out int target,out int begin,out int depart)
        {
            target=-1;begin=depart=0;
            if(Ended || Duel || Training || u==null || !u.Alive || footwork==null ||
                !footwork.TryGetValue(u,out var s) || s.Target<0 || Tick>=s.Depart)return false;
            target=s.Target;begin=s.Begin;depart=s.Depart;
            return true;
        }

        Footwork EnemyPattern(Unit u)
        {
            var e=u.Enemy;
            if(Duel || Training || (e.phaseAt<=0 && (e.footwork==EnemyFootwork.Fixed || e.stepEvery<=0)))return null;
            footwork??=new Dictionary<Unit,Footwork>();
            if(!footwork.TryGetValue(u,out var s))footwork.Add(u,s=new Footwork());
            return s;
        }

        void ScheduleStep(Unit u,Footwork s,bool phase)
        {
            var e=u.Enemy;
            if(s==null || e.footwork==EnemyFootwork.Fixed || e.stepEvery<=0)return;
            // Movement is announced near impact and uses the existing recovery gap where possible.
            int interval=phase || (u.Elite && e.footwork==EnemyFootwork.Flank)?1:e.stepEvery;
            if(s.Attacks++%interval==0)s.PlanAt=Math.Max(Tick+1,u.ActionEnd-18);
        }

        bool FreeForStep(Unit u,int cell)
        {
            if(!Vacant(u.Side,cell))return false;
            foreach(var entry in footwork)
                if(entry.Key!=u && entry.Key.Alive && entry.Key.Side==u.Side &&
                    (entry.Value.Target==cell || entry.Value.Via==cell))return false;
            return true;
        }

        bool PlanStep(Unit u,Footwork s)
        {
            int cell=u.Cell;
            int x=Board.X(cell),y=Board.Y(cell),foeRow=Board.Y(A.Cell);
            if(y==0)s.Direction=1;
            if(y==3)s.Direction=-1;
            int dx=0,dy=0,span=1;
            switch(u.Enemy.footwork)
            {
                case EnemyFootwork.Patrol:
                    dy=s.Direction;
                    break;
                case EnemyFootwork.Range:
                    if(x>0)dx=-1;
                    else dy=s.Direction;
                    break;
                case EnemyFootwork.Chase:
                    if(y!=foeRow){dy=Math.Sign(foeRow-y);span=Math.Abs(foeRow-y);}
                    else if(x<3)dx=1;
                    else dy=s.Direction;
                    break;
                case EnemyFootwork.Flank:
                    // Pivot between lanes. After transition the boss changes flanks in a two-cell dash.
                    if(SecondPhase(u)){dy=y<2?1:-1;span=2;}
                    else if((s.Steps&1)==1)dx=x>1?-1:1;
                    else dy=s.Direction;
                    break;
                default:return false;
            }
            int next=Board.Step(cell,dx,dy);
            if(next==cell || !FreeForStep(u,next))return false;
            s.Begin=Tick;
            s.Depart=Math.Max(u.Lock,Tick+Math.Max(1,u.Enemy.stepTell));
            s.Via=-1;
            s.Target=next;
            if(span>=2 && Rules.dashDistance==2 && u.DashReady<=s.Depart)
            {
                int far=Board.Step(next,dx,dy);
                if(far!=next && FreeForStep(u,far))
                {
                    s.Via=next; s.Target=far;
                }
            }
            return true;
        }

        bool AdvanceEnemy(Unit u,Footwork s)
        {
            if(s==null)return false;
            if(s.PlanAt>=0 && Tick>=s.PlanAt)
            {
                s.PlanAt=-1;
                if(!PlanStep(u,s))return false;
            }
            if(s.Target<0)return false;
            if(Tick<s.Depart)return true;
            int target=s.Target,via=s.Via;
            s.Target=s.Via=-1;
            s.Steps++;
            // A new wall can cancel the announced movement. Never pick a different destination at departure.
            if(!u.Moving && Tick>=u.StunUntil && Tick>=u.Lock &&
                (via<0 || !Blocked(u,via,true)) && !Blocked(u,target,true))
            {
                int dx=Board.X(target)-Board.X(u.Cell),dy=Board.Y(target)-Board.Y(u.Cell);
                Move(u,new Order(via<0?Act.Step:Act.Dash,dx,dy));
            }
            u.AiAt=Math.Max(u.AiAt,Math.Max(Tick,u.Arrival)+Math.Max(1,u.Enemy.stepRest));
            return true;
        }
    }
}
