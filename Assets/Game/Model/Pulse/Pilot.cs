using System;

namespace Neon.Pulse
{
    /// <summary>
    /// One pilot per controlled hero. Reads only public positions, visible warnings and its own resources.
    /// Returns a single intent for the NEXT step; never mutates the simulation or advances its RNG.
    /// </summary>
    public sealed class Pilot
    {
        readonly int level;
        readonly uint seed;
        uint random;
        Fight current;
        Unit hero;
        int nextChoice, lastTick = -1;
        Order choice;
        public string Reason { get; private set; } = "观察";

        public Pilot(int seed=1, int level=1)
        {
            this.level = Math.Clamp(level,0,2);
            this.seed = (uint)seed;
        }

        int Roll(int count)
        {
            random = unchecked(random*1664525u+1013904223u);
            return (int)((random>>8)%(uint)count);
        }

        // Sample error once per visible shape. Re-rolling each tick would erase human mistakes.
        int Read(Strike h)
        {
            uint x=unchecked(seed ^ (uint)h.Warn*2654435761u ^ (uint)h.At*1013904223u ^ (uint)h.Mask*747796405u);
            x ^= x>>16;
            x = unchecked(x*2246822519u);
            return (int)((x^(x>>13))&0x7fffffff);
        }
        bool Visible(Fight f,Unit u,Strike h)
        {
            if(h.Warn>f.Tick || h.Owner.Side==u.Side || !h.Attack || (h.Nullified & (1<<u.Id))!=0)return false;
            int sample=Read(h);
            int delay=level==0 ? 18+sample%10 : level==1 ? 16+sample%9 : 14+sample%9;
            int misses=level==0 ? 19 : level==1 ? 13 : 10;
            return f.Tick-h.Warn>=delay && (sample/37)%100>=misses;
        }

        public Order Think(Fight fight,Unit self)
        {
            if(fight==null || self==null || !self.Alive || self.Enemy!=null || fight.Ended)return default;
            if(current!=fight || hero!=self || fight.Tick<lastTick)
            {
                current=fight; hero=self; lastTick=-1; random=seed;
                nextChoice=32-2*level+Roll(14);
                Reason="观察";
            }
            if(fight.Tick==lastTick)return choice;
            lastTick=fight.Tick;
            choice=Choose(fight,self,fight.Tick+1);
            return choice;
        }

        Order Choose(Fight f,Unit u,int now)
        {
            if(u.Moving || u.Guarding || now<u.StunUntil)return default;
            Unit foe=null;
            int best=int.MinValue;
            foreach(var v in f.Units)
            {
                if(!v.Alive || v.Side==u.Side)continue;
                int score=(Board.Y(v.Cell)==Board.Y(u.Cell)?40:0)-5*Board.Dist(u.Cell,v.Cell)-v.Hp/12;
                if(score>best){foe=v;best=score;}
            }
            if(foe==null)return default;
            Strike danger=null;
            foreach(var h in f.Pending)
            {
                if(!Visible(f,u,h) || !Board.Has(h.Mask,u.Cell))continue;
                if(danger==null || h.At<danger.At || h.At==danger.At && !h.Blockable)danger=h;
            }
            var r=f.Rules;
            bool canMove=u.Lock<=now || u.Action==Act.Shot;
            bool canCast=u.CastReady<=now;
            if(danger!=null)
            {
                int left=danger.At-now;
                int sample=Read(danger)/101;
                bool block=danger.Blockable && now<=danger.At && u.GuardReady<=danger.At;
                if(block)
                {
                    // A near-simultaneous unblockable strike makes a stationary guard unsafe.
                    foreach(var h in f.Pending)
                        if(Visible(f,u,h) && !h.Blockable && h.At<=danger.At+r.moveTicks+r.perfectRecovery &&
                            Board.Has(h.Mask,u.Cell)){block=false;break;}
                }
                if(left<=Math.Max(42,r.guardTicks+r.moveTicks+4))
                {
                    bool preferMove=!block || u.Sp>=r.maxPoints || sample%100<(level==0?30:13);
                    if(canMove && (preferMove || u.GuardReady>danger.At))
                    {
                        var move=Route(f,u,foe.Cell,now,danger);
                        if(move.Key!=Act.Idle)
                        {
                            // Wait for tracking to stop when the warning allows enough time to dodge.
                            if(level>0 && left>r.moveTicks+7 && danger.At-danger.Locked>r.moveTicks)return default;
                            return Commit(now,move,"离开预告格");
                        }
                    }
                    if(block && u.GuardReady<=now)
                    {
                        int lead=level==0 ? 6+sample%18 : level==1 ? 4+sample%14 : 3+sample%11;
                        lead=Math.Min(lead,Math.Max(0,r.guardTicks-1));
                        if(left<=lead)return Commit(now,new Order(Act.Guard),"合环格挡");
                        return default;
                    }
                    if(canCast && !f.Overtime && u.Shield==0)
                    {
                        for(int i=0;i<2;i++)
                        {
                            var s=u.Hand[i];
                            if(s==null||s.cost>u.Sp)continue;
                            foreach(var b in s.beats)if(b.effect==Effect.Shield && b.tick<=left)
                                return Commit(now,Play(i),"护盾接招");
                        }
                    }
                    return default;
                }
            }

            if(now<nextChoice || !canCast && u.Lock>now)return default;
            nextChoice=now+Math.Max(2,9-3*level)+Roll(6);
            var enemy=foe.Cell;
            bool aligned=Board.Y(enemy)==Board.Y(u.Cell);
            bool close=Board.X(u.Cell)>=2 || Board.X(enemy)>=2;
            int room=danger==null ? int.MaxValue : danger.At-now;
            bool claim=f.Duel && f.TargetAt>=0 && !u.Claimed && u.Sp<r.maxPoints;
            if(claim && u.Cell!=f.TargetCell && canMove)
            {
                var step=Route(f,u,f.TargetCell,now,null);
                if(step.Key!=Act.Idle)return Commit(now,step,"前沿争点");
            }
            if(canCast && u.Fuel>=r.ultMax && room>f.Book.ultimate.EndTick && (aligned || f.Overtime))
                return Commit(now,new Order(Act.Finish),"终结追击");

            int bestSlot=-1, cardScore=0, expensive=-1;
            bool canBlade=aligned && close;
            for(int i=0;i<2;i++)
            {
                Skill s=u.Hand[i];
                if(s==null)continue;
                if(s.cost>u.Sp)
                {
                    if(expensive<0 || s.cost>u.Hand[expensive].cost)expensive=i;
                    continue;
                }
                if(!canCast || room<=s.EndTick)continue;
                int score=CardScore(f,u,foe,s,aligned,claim);
                if(score<=0)continue;
                score+=Roll(7);
                if(score>cardScore){bestSlot=i;cardScore=score;}
            }
            if(bestSlot>=0 && (cardScore>=16 || !aligned || u.Sp==r.maxPoints || Roll(100)<45))
                return Commit(now,Play(bestSlot),"出牌压制");
            if(u.Lock>now)return default;
            if(expensive>=0 && bestSlot<0 && u.SwapReady<=now && u.Stack.Count>0 &&
                u.Stack[0].cost<=u.Sp && (u.QuickSwap || now-u.Drawn[expensive]>=120))
                return Commit(now,new Order(expensive==0 ? Act.SwapLeft : Act.SwapRight),"换入低费牌");

            if(!aligned && !claim)
            {
                var step=Route(f,u,enemy,now,null);
                if(step.Key!=Act.Idle)return Commit(now,step,"换行瞄准");
            }
            if(!aligned)return default;
            bool switchHit=now<=u.LastNormal+r.switchWindow && u.LinkReady<=now && (u.LastTargets&(1<<foe.Id))!=0;
            bool shot=!canBlade || u.ShotBonus>0 || (switchHit ? u.PreviousNormal==Act.Blade : Roll(100)<27);
            if(!shot && room>r.bladeTicks[u.Combo]+r.guardCancel+(u.Combo==2?r.finisherExtra:0))
                return Commit(now,new Order(Act.Blade),switchHit?"刀枪变招":"近身连击");
            if(room>r.shotTicks+r.guardCancel)return Commit(now,new Order(Act.Shot),switchHit?"刀枪变招":"同排射击");
            return default;
        }

        static Order Play(int slot)=>new Order(slot==0 ? Act.Left : Act.Right);

        Order Commit(int now,Order command,string reason)
        {
            Reason=reason;
            nextChoice=now+7+(2-level)*4+Roll(6);
            return command;
        }

        int CardScore(Fight f,Unit u,Unit v,Skill s,bool aligned,bool claim)
        {
            int score=0, damage=0;
            bool utility=false;
            foreach(var b in s.beats)
            {
                switch(b.effect)
                {
                    case Effect.Damage:
                        // Don't spend a locked single-cell strike on a moving target.
                        if(v.Moving && b.lockAt==0 && (b.aim==Aim.TargetCell || b.aim==Aim.Nearest))break;
                        if(Board.Has(f.PreviewArea(u,b),v.Cell))
                        {
                            damage+=b.power;
                            score+=Math.Min(b.power,30)+(b.kind==AttackKind.White ? 7 : 0);
                        }
                        break;
                    case Effect.Move:
                        if(claim && u.Cell==f.TargetCell)return 0;
                        if(b.power<0)
                        {
                            int to=Board.Step(u.Cell,-1,0);
                            if(to==u.Cell || !Free(f,u,to))return 0;
                        }
                        break;
                    case Effect.Shield:
                        if(f.Overtime || u.Shield>0)return 0;
                        if(aligned)score+=u.Hp<=u.Max/2 ? 18 : 9;
                        utility=true;
                        break;
                    case Effect.Heal:
                        if(!f.Overtime && u.Hp<u.Max)score+=14;
                        utility=true;
                        break;
                    case Effect.Fracture:
                        if(f.PreviewArea(u,b)!=0)score+=12;
                        utility=true;
                        break;
                    case Effect.BoostShot:
                        if(aligned && u.ShotBonus==0)score+=13;
                        utility=true;
                        break;
                }
            }
            if(score==0)return 0;
            if(!utility && v.Guarding && s.Category==AttackKind.White)score+=6;
            if(!utility && v.Hp+v.Shield<=damage)score+=8;
            return score;
        }

        static bool Free(Fight f,Unit u,int cell)
        {
            foreach(var v in f.Units)
                if(v!=u && v.Alive && v.Side==u.Side && (v.Cell==cell || v.Moving && v.Destination==cell))return false;
            foreach(var wall in f.Walls)if(wall.Side==u.Side && wall.Cell==cell)return false;
            return true;
        }

        Order Route(Fight f,Unit u,int target,int now,Strike escape)
        {
            Order answer=default;
            int best=int.MinValue;
            for(int d=0;d<4;d++)
            {
                int x=d==0?-1:d==1?1:0, y=d==2?-1:d==3?1:0;
                int pos=u.Cell;
                for(int n=1;n<=f.Rules.dashDistance;n++)
                {
                    int cell=Board.Step(pos,x,y);
                    if(cell==pos || !Free(f,u,cell))break;
                    pos=cell;
                    bool dash=n>1;
                    if(dash && (n!=f.Rules.dashDistance || u.DashReady>now))continue;
                    int arrival=now+(dash?f.Rules.dashTicks:f.Rules.moveTicks);
                    if(escape!=null && (arrival>escape.At || Board.Has(escape.Mask,cell)))continue;
                    int score=-Board.Dist(cell,target)*3 + (Board.Y(cell)==Board.Y(target)?14:0) - (dash?2:0);
                    foreach(var h in f.Pending)
                        if(Visible(f,u,h) && h.At>=arrival && h.At<arrival+48 && Board.Has(h.Mask,cell))score-=60;
                    if(score>best)
                    {
                        best=score;
                        answer=new Order(dash?Act.Dash:Act.Step,x,y);
                    }
                }
            }
            if(best < -30 && escape==null)return default;
            return answer;
        }
    }
}
