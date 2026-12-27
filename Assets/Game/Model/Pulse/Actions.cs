using System;

namespace Neon.Pulse
{
    public sealed partial class Fight
    {
        void Normal(Unit u,Act key)
        {
            bool blade=key==Act.Blade;
            if(Tick>u.ComboUntil)u.Combo=0;
            int i=blade?u.Combo:0;
            int duration=blade?Rules.bladeTicks[i]:Rules.shotTicks;
            int extra=i==2?Rules.finisherExtra:0;
            u.Combo=blade?(i+1)%3:0; u.ComboUntil=Tick+Rules.comboWindow;
            u.Action=key; u.ActionStart=Tick; u.Variant=i;
            Hold(u,blade?duration+Rules.guardCancel+extra:Rules.shotInterval);
            u.GuardReady=Tick+duration+Rules.guardCancel+extra;
            u.CastReady=Tick+duration+Rules.skillCancel+extra;
            var cast=new Cast{Id=++NextId,Start=Tick,Origin=u.Cell,Action=key};
            var beat=new Beat{tick=duration,kind=AttackKind.Basic,effect=Effect.Damage,
                power=blade?Rules.bladeDamage[i]:Rules.shotDamage,
                aim=Aim.Row,cue=blade?Cue.Slash:Cue.Laser};
            Queue(u,cast,beat);
            Emit(PulseEvent.Swing,u,i);
        }

        public void Preview(Unit u,Skill skill)
        {
            if(!Training||skill==null)return;
            Use(u,skill,skill==Book.ultimate?Act.Finish:Act.Left);
        }
        void Use(Unit u,Skill s,Act key,int slot=-1)
        {
            u.Action=key; u.ActionStart=Tick;u.Variant=0;
            Hold(u,s.EndTick);
            var cast=new Cast{Id=++NextId,Start=Tick,Origin=u.Cell,Action=key,Skill=s,Slot=slot,
                Paid=slot<0?0:s.cost, Upgraded=u.Upgrades.Contains(s.id)};
            if(s.Category==AttackKind.Red && u.EchoUntil>=Tick && u.Has(Charm.Echo) && slot>=0)
            {
                cast.Echo=true; u.EchoUntil=0;
            }
            foreach(var beat in s.beats)Queue(u,cast,beat);
            Emit(PulseEvent.Cast,u,slot,null,Pending.Count>0?Pending[Pending.Count-1]:null);
        }
        void Queue(Unit u,Cast cast,Beat beat)
        {
            var h=new Strike{Owner=u,Cast=cast,Beat=beat,At=Tick+beat.tick,
                Warn=Tick+beat.warn,Locked=Tick+beat.lockAt};
            // Reading a same-tick move reservation here would let seat 1 see an input seat 0 could not see.
            h.Mask=Area(u,cast.Origin,beat,out h.AimedAt,atCast:true);
            if(cast.Action==Act.Blade&&Board.X(cast.Origin)<2)h.Mask&=0xcccc;
            Pending.Add(h);
            if(h.Warn==Tick && h.Attack)Emit(PulseEvent.Warn,u,beat.tick,null,h,h.Mask);
        }
        public int PreviewArea(Unit u,Beat b)=>Area(u,u.Cell,b,out _);
        public int PreviewArea(Unit u,Beat b,out int target)=>Area(u,u.Cell,b,out target);
        int Area(Unit u,int origin,Beat b,out int target,bool atCast=false)
        {
            int row=Board.Row(origin);
            int nearest=origin, score=int.MaxValue;
            foreach(var v in Units)
            {
                if(v.Side==u.Side||!v.Alive)continue;
                int distance=Math.Abs(Board.Y(origin)-Board.Y(v.Cell))*8+3-Board.X(v.Cell);
                if(distance<score){score=distance;nearest=v.Cell;}
            }
            target=nearest;
            int other=Board.Row(nearest^4);
            switch(b.aim)
            {
                case Aim.Self:return 1<<origin;
                case Aim.First:
                case Aim.Row:return row;
                case Aim.Nearest:
                case Aim.TargetCell:return 1<<nearest;
                case Aim.Cross:return Board.Cross(nearest);
                case Aim.TargetRow:return Board.Row(nearest);
                case Aim.TargetColumn:return Board.Col(nearest);
                case Aim.Column:return Board.Col(origin);
                case Aim.OtherRow:return other;
                case Aim.PairRows:return Board.Row(nearest)|Board.Row(nearest^8);
                case Aim.AdjacentRows:return ((row<<4)|(row>>4))&65535;
                case Aim.All:return 65535;
                case Aim.Mask:return b.mask&65535;
                case Aim.EmptyPair:
                    int candidate=0, best=int.MaxValue;
                    for(int p=0;p<16;p++)
                    for(int d=1;d<=4;d+=3)
                    {
                        int q=p+d;
                        if(q>=16||Board.Dist(p,q)!=1||!Vacant(1-u.Side,p,atCast)||!Vacant(1-u.Side,q,atCast))continue;
                        int dist=Board.Dist(p,nearest)+Board.Dist(q,nearest);
                        if(dist<best){candidate=(1<<p)|(1<<q);best=dist;}
                    }
                    return candidate;
                default:return 0;
            }
        }
        bool Vacant(int side,int cell,bool atCast=false)
        {
            foreach(var v in Units)if(v.Side==side&&v.Alive&&(v.Cell==cell||v.Moving&&v.Destination==cell&&(!atCast||v.Depart<Tick)))return false;
            foreach(var wall in Walls)if(wall.Side==side&&wall.Cell==cell)return false;
            return true;
        }

        void EnemyTurn(Unit u)
        {
            var pattern=EnemyPattern(u);
            if(AdvanceEnemy(u,pattern) || u.Moving || Tick<u.AiAt || Tick<u.Lock || Tick<u.StunUntil)return;
            bool phase=SecondPhase(u);
            var e=u.Enemy;
            bool ult=e.ultEvery>0&&u.Stacks>=e.ultEvery&&(!e.eliteOnly||u.Elite)&&e.ultimate.beats.Count>0;
            int cost=phase?Math.Max(1,e.skillCost-1):e.skillCost;
            bool special=!ult && u.Sp>=cost;
            bool second=e.alternate?.beats?.Count>0 && (phase ? (pattern.PhaseSkills&1)==0 :
                (e.phaseAt<=0 || Duel) && ((u.Specials+(u.Hp*2<=u.Max ? 1:0))&1)!=0);
            Skill attack=ult?e.ultimate:special?(second?e.alternate:e.special):e.normal;
            bool replacement=false;
            if(!Fair(u,attack))
            {
                u.AiAt=Tick+18;
                // A clash with a pending warning is transient. Keep the authored
                // move queued and retry it rather than stacking another threat.
                if(Fair(u,attack,false)){u.UnsafeRetries=0;return;}
                if(++u.UnsafeRetries<3)return;
                attack=e.normal;
                if(!Fair(u,attack))
                {
                    if(Fair(u,attack,false))return;
                    attack=ConservativeShot(e.normal);
                    if(attack==null || !Fair(u,attack))return;
                }
                replacement=true;
            }
            u.UnsafeRetries=0;
            // A replacement never spends a banked special, phase step or finish.
            if(!ult && !special)u.Sp++;
            else if(!replacement)
            {
                if(ult)u.Stacks=0;
                else {u.Specials++;u.Stacks++;u.Sp=0;if(phase)pattern.PhaseSkills++;}
            }
            Use(u,attack,ult && !replacement?Act.Finish:Act.Left);
            u.AiAt=u.ActionEnd+(phase?Math.Max(1,e.phaseCooldown):e.cooldownTicks);
            ScheduleStep(u,pattern,phase);
        }
        // Last resort for an intrinsically unreachable normal. A single fixed
        // row, at least 700 ms of warning, at most the sentry's six damage.
        // Do not copy any damage, tracking or follow-ups from a special.
        static Skill ConservativeShot(Skill normal)
        {
            foreach(var beat in normal.beats)
            {
                if(beat.effect!=Effect.Damage || beat.kind!=AttackKind.Basic || beat.power<=0)continue;
                return new Skill
                {
                    id="safe_"+normal.id,title="试探射击",cost=0,after=Math.Max(18,normal.after),
                    beats=new(){new Beat
                    {
                        tick=Math.Max(84,beat.tick),kind=AttackKind.Basic,aim=Aim.TargetRow,
                        power=Math.Min(6,beat.power),effect=Effect.Damage,cue=Cue.Laser
                    }}
                };
            }
            return null;
        }

        // Conservative scheduling: intersect all dangers visible for the next
        // 1.2s and require a reachable tile via a short path without using SP.
        bool Fair(Unit u,Skill attack,bool includePending=true)
        {
            if(Duel || Training)return true;
            int unsafeMask=0, time=144;
            if(includePending)foreach(var hit in Pending)
            {
                if(!hit.Attack||hit.Owner.Side!=u.Side||hit.At>Tick+144)continue;
                unsafeMask|=hit.Mask; time=Math.Min(time,hit.At-Tick);
            }
            foreach(var beat in attack.beats)if(beat.effect==Effect.Damage && beat.tick<=144)
            {
                unsafeMask|=PreviewArea(u,beat);time=Math.Min(time,beat.tick);
            }
            int blocked=0;
            foreach(var w in Walls)if(w.Side==A.Side)blocked|=1<<w.Cell;
            int reach=1<<(A.Moving && A.Arrival<=Tick+time?A.Destination:A.Cell);
            int wait=A.Moving?Math.Max(0,A.Arrival-Tick):0;
            for(int i=wait+Math.Max(1,Rules.moveTicks);i<=time;i+=Math.Max(1,Rules.moveTicks))
            {
                int last=reach;
                for(int p=0;p<16;p++)if(Board.Has(last,p))reach|=Board.Cross(p);
                reach&=~blocked;
            }
            return (reach&~unsafeMask)!=0;
        }
    }
}
