using System;

namespace Neon.Pulse
{
    public sealed partial class Fight
    {
        void Resolve()
        {
            impacts.Clear();guarded.Clear();
            for(int i=0;i<Pending.Count;i++)
            {
                var h=Pending[i];
                if(h.Locked>=Tick && h.Cast.Start!=Tick)
                    h.Mask=Area(h.Owner,h.Cast.Origin,h.Beat,out h.AimedAt);
                if(h.Warn==Tick&&h.Cast.Start!=Tick&&h.Attack)
                    Emit(PulseEvent.Warn,h.Owner,h.At-Tick,null,h,h.Mask);
                if(h.At<=Tick)impacts.Add(h);
            }
            // Both sides finish their movement, buffs and shields before damage.
            foreach(var h in impacts)if(!h.Attack)Support(h);
            foreach(var h in impacts)if(h.Attack)Impact(h);
            foreach(var h in impacts)if(!h.Attack)Secondary(h);
            foreach(var v in guarded)
            {
                bool perfect=Tick-v.GuardAt<Rules.perfectTicks;
                v.GuardAt=-1000;
                Hold(v,perfect?Rules.perfectRecovery:Rules.guardRecovery);
            }
            foreach(var u in Units)
            {
                // A dodge rewards a later attack. Both seats can still spend an older bonus this tick.
                if(u.LastDodge==Tick)u.BonusUntil=Tick+Rules.dodgeBonus;
                if(u.LastHit==Tick)u.LastTargets=0;
                if(u.Hp<=0&&u.HitAt==Tick)Emit(PulseEvent.Drop,u);
            }
            for(int i=Pending.Count-1;i>=0;i--)
            {
                var h=Pending[i];
                if(h.At<=Tick||!h.Owner.Alive)Pending.RemoveAt(i);
            }
        }
        void Credit(Unit u,Cast c,ChargeRule why)
        {
            if(c?.Skill==null||c.Paid<=0||c.Skill.charge!=why||c.Charged)return;
            c.Charged=true;
            Stats.Count(u.Stats.Connected,c.Skill.id);
            int gain=Math.Min(Math.Min(c.Paid,Rules.chargeCap),Rules.ultMax-u.Fuel);
            if(gain<=0)return;
            u.Fuel+=gain; Emit(PulseEvent.Charge,u,gain);
        }
        void Point(Unit u)
        {
            if(u.Sp>=Rules.maxPoints||u.Enemy!=null)return;
            u.Sp++;u.Stats.Earned++;
            Emit(PulseEvent.Point,u,1);
        }
        void NormalIncome(Unit u,Act key,int targets)
        {
            if(targets==0){u.LastTargets=0;return;}
            bool link=(u.LastTargets&targets)!=0 && u.PreviousNormal!=key &&
                Tick-u.LastNormal<=Rules.switchWindow && Tick>=u.LinkReady;
            bool extra=link||Tick<=u.BonusUntil;
            if(link)
            {
                u.LinkReady=Tick+Rules.switchCooldown;u.Stats.Links++;
                if(u.Has(Charm.Adapter))u.QuickSwap=true;
                Emit(PulseEvent.Link,u);
            }
            u.Stats.Hits++;
            u.BonusUntil=0;u.LastTargets=targets;u.LastNormal=Tick;u.PreviousNormal=key;
            if(u.Sp>=Rules.maxPoints)return;
            u.Meter+=extra?2:1;
            int threshold=Math.Max(1,Rules.hitsPerPoint);
            // With a one-hit threshold a link may earn two points in one tick.
            while(u.Meter>=threshold){u.Meter-=threshold;Point(u);}
        }
        void AddShield(Unit u,Cast c,int amount,int duration)
        {
            if(Overtime)return;
            for(int i=u.Shields.Count-1;i>=0;i--)
                if(u.Shields[i].From?.Skill?.id==c?.Skill?.id)u.Shields.RemoveAt(i);
            u.Shields.Add(new Barrier{From=c,Value=amount,Until=Tick+duration});
            Emit(PulseEvent.Shield,u,amount);
        }
        void Support(Strike h)
        {
            var u=h.Owner; var b=h.Beat; var c=h.Cast;
            if(!b.ValidSignalPower)return;
            int bonus=c.Upgraded?3:0;
            switch(b.effect)
            {
                case Effect.Move:
                    if(SkillPath(u,b.power,true,out int t))
                    {
                        Emit(PulseEvent.Dash,u,t);
                        u.From=u.Cell; u.Cell=u.Destination=t; u.MovedAt=Tick;
                    }
                    break;
                case Effect.Shield:AddShield(u,c,b.power+bonus,b.durationTicks);break;
                case Effect.Heal:
                    if(!Overtime){u.Hp=Math.Min(u.Max,u.Hp+b.power+bonus);Emit(PulseEvent.Heal,u,b.power+bonus);}
                    break;
                case Effect.Charge:
                    for(int i=0;i<Math.Min(b.power,Rules.maxPoints);i++)Point(u);
                    break;
                case Effect.BoostShot:u.Boost=c;u.ShotBonus=b.power+bonus;u.BoostUntil=Tick+b.durationTicks;break;
                case Effect.Fracture:
                    int side=1-u.Side;
                    for(int p=0;p<16;p++)
                    {
                        if(!Board.Has(h.Mask,p)||!Vacant(side,p))continue;
                        bool safe=true;
                        foreach(var v in Units)if(v.Alive&&v.Side==side)
                        {
                            int exits=Board.Cross(v.Moving?v.Destination:v.Cell)&~(1<<p);
                            bool exit=false;
                            for(int k=0;k<16;k++)if(Board.Has(exits,k)&&Vacant(side,k)){exit=true;break;}
                            if(!exit){safe=false;break;}
                        }
                        if(safe)Walls.Add(new Obstacle{Owner=u,Side=side,From=c,Cell=p,Until=Tick+b.durationTicks+(c.Upgraded?60:0)});
                    }
                    break;
                case Effect.Summon:Emit(PulseEvent.Strike,u,0,u,h,h.Mask);break;
            }
        }

        void Guard(Unit v,Strike h)
        {
            // One guard covers all blockable attacks arriving at the same
            // instant. Carry the cancellation to follow-ups of this group only.
            foreach(var next in Pending)
                if(next.Cast==h.Cast&&next.Beat.group==h.Beat.group&&next.Blockable&&next.At>Tick)
                    next.Nullified|=1<<v.Id;
            if(guarded.Contains(v))return;
            guarded.Add(v);
            bool perfect=Tick-v.GuardAt<Rules.perfectTicks;
            if(perfect)
            {
                v.Stats.Perfect++;
                if(Tick>=v.GuardReward&&!h.Cast.GuardPaid)
                {
                    Point(v);v.GuardReward=Tick+Rules.pointCooldown; h.Cast.GuardPaid=true;
                }
                if(v.Has(Charm.Echo)&&Tick>=v.EchoReady)v.EchoUntil=Tick+144;
            }
            else v.Stats.Blocks++;
            Emit(perfect?PulseEvent.Perfect:PulseEvent.Block,v,Tick-v.GuardAt,h.Owner,h);
        }

        void Impact(Strike h)
        {
            var u=h.Owner;var c=h.Cast;
            int targets=0;
            Unit first=null;
            if(h.Beat.aim==Aim.First)
                foreach(var v in Units)if(h.Hits(v)&&(v.Alive||v.HitAt==Tick)&&
                    (first==null||Board.X(v.Cell)>Board.X(first.Cell)))first=v;
            Emit(PulseEvent.Strike,u,h.Beat.power,null,h,h.Mask);
            foreach(var v in Units)
            {
                if(u.Side==v.Side||(!v.Alive&&v.HitAt!=Tick)||(h.Nullified&(1<<v.Id))!=0)continue;
                if(!h.Hits(v))
                {
                    if(v.MovedAt>h.Locked && Board.Has(h.Mask,v.From))
                    {
                        if(h.Kind==AttackKind.White&&u.Has(Charm.Skyway)&&Tick>=u.SkyReady)
                            u.SkyBonus=6;
                        if(Tick-v.MovedAt<Rules.dodgeWindow && v.LastDodge!=Tick)
                        {
                            v.LastDodge=Tick;
                            v.Stats.Evades++;Emit(PulseEvent.Dodge,v,0,u,h);
                        }
                    }
                    continue;
                }
                if(first!=null&&v!=first)continue;
                bool block=h.Blockable&&v.Guarding;
                int power=h.Beat.power+(c.Upgraded?2:0);
                if(block)
                {
                    Guard(v,h);
                    if(Tick-v.GuardAt<Rules.perfectTicks)continue;
                    power=(power*(100-Rules.reduction)+50)/100;
                }
                else
                {
                    if(v.Mark>0&&h.Kind!=AttackKind.Basic||v.Mark>0&&c.Normal){power+=v.Mark;v.Mark=0;}
                    if(c.Action==Act.Shot&&u.ShotBonus>0)
                    {
                        power+=u.ShotBonus;Credit(u,u.Boost,ChargeRule.Boost);
                        u.ShotBonus=0;u.Boost=null;
                    }
                    if(h.Kind==AttackKind.Red && u.SkyBonus>0)
                    { power+=u.SkyBonus;u.SkyBonus=0;u.SkyReady=Tick+480; }
                }
                if(power<=0)continue;
                int lost=Hurt(u,v,h,power);
                if(block||lost==0)continue;
                targets|=1<<v.Id;
                h.Landed|=1<<v.Id;
                Credit(u,c,ChargeRule.Hit);
                if(c.Echo)
                {
                    AddShield(u,null,6,240); c.Echo=false;u.EchoReady=Tick+360;
                }
            }
            if(c.Normal)NormalIncome(u,c.Action,targets);
        }

        int Hurt(Unit u,Unit v,Strike h,int power)
        {
            int absorbed=0;
            while(v.Shields.Count>0&&power>0)
            {
                var shield=v.Shields[0];
                int n=Math.Min(shield.Value,power);
                power-=n;shield.Value-=n;absorbed+=n;
                if(n>0)Credit(v,shield.From,ChargeRule.Absorb);
                if(shield.Value==0){v.Shields.RemoveAt(0);Emit(PulseEvent.Break,v);}
            }
            power=Math.Min(v.Hp,power);
            v.HitAt=Tick;
            if(power>0)
            {
                v.LastHit=Tick;quietSince=Tick;
                if(!Training)v.Hp-=power;
                v.Stats.Lost+=power;
            }
            u.Stats.Damage+=power+absorbed;
            Emit(PulseEvent.Damage,v,power>0?power:-absorbed,u,h);
            return power+absorbed;
        }

        void Secondary(Strike h)
        {
            var b=h.Beat;
            if(b.effect!=Effect.Mark&&b.effect!=Effect.DelaySwap&&b.effect!=Effect.Stun)return;
            int affected=0;
            foreach(var other in impacts)
                if(other.Cast==h.Cast&&b.MatchesDamage(other.Beat))affected|=other.Landed;
            foreach(var v in Units)
            {
                if((affected&(1<<v.Id))==0)continue;
                if(b.effect==Effect.Mark){v.Mark=b.power;v.MarkUntil=Tick+b.durationTicks;}
                if(b.effect==Effect.DelaySwap&&Tick>=v.DelayUntil)
                {
                    v.SwapReady=v.DelayUntil=Math.Max(Tick,v.SwapReady)+b.durationTicks;
                }
                if(b.effect==Effect.Stun&&b.kind!=AttackKind.White&&v.Stage!=3)
                    v.StunUntil=Math.Max(v.StunUntil,Tick+b.durationTicks);
            }
        }
    }
}
