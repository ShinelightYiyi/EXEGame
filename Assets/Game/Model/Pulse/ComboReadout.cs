using System;

namespace Neon.Pulse
{
    // After-tick HUD snapshot. A switch is an opportunity against the positions
    // already visible, not a prediction of another player's next input.
    public readonly struct ComboReadout
    {
        public readonly int Stage;
        public readonly float Chain;
        public readonly bool Queued, CanChain, DodgeReady;
        public readonly Act SwitchTo;

        public ComboReadout(Fight f,Unit u,int delay=1)
        {
            this=default;
            if(f?.Rules==null || f.Ended || u==null || !u.Alive || u.Enemy!=null ||
               (uint)u.Id>=f.Units.Count || f.Units[u.Id]!=u)return;
            var r=f.Rules;
            bool open=(u.Combo==1 || u.Combo==2) && u.ComboUntil>f.Tick && r.comboWindow>0;
            if(open)
            {
                Stage=u.Combo;
                Chain=Math.Min(1f,(u.ComboUntil-f.Tick)/(float)r.comboWindow);
            }
            else if(u.Action==Act.Blade)Stage=u.Variant+1;

            if(u.Guarding || u.StunUntil>f.Tick)return;
            delay=Math.Max(1,delay);
            // A stored command can execute before a delayed new order reaches
            // the fight. Test the old queue from the very next tick instead.
            if(u.Buffer.Key!=Act.Idle && u.BufferedUntil>f.Tick)
            {
                var old=new ActionTiming(f,u,u.Buffer);
                if(old.ReadyAt<=u.BufferedUntil)
                {
                    Queued=open && u.Buffer.Key==Act.Blade && old.ReadyAt<=u.ComboUntil;
                    return;
                }
                if(u.BufferedUntil>=(long)f.Tick+delay)return;
            }
            if((long)f.Tick+delay>int.MaxValue)return;
            var blade=new ActionTiming(f,u,new Order(Act.Blade),delay);
            bool cut=blade.Phase==InputPhase.Window || blade.Phase==InputPhase.Ready;
            CanChain=open && cut && blade.ReadyAt<=u.ComboUntil;

            // A queued follow-up is still useful at full SP, but there is no
            // extra meter to earn. An unresolved normal can replace LastTargets.
            if(u.Sp>=r.maxPoints || (u.LastTargets==0 && u.BonusUntil<=f.Tick))return;
            foreach(var h in f.Pending)
                if(h.Owner==u && h.Cast.Normal)return;

            int stage=blade.ReadyAt<=u.ComboUntil?u.Combo:0;
            int cutTick=cut && r.bladeTicks?.Length==3 && (uint)stage<3
                ?ImpactTick(blade.ReadyAt,r.bladeTicks[stage]):0;
            var shot=new ActionTiming(f,u,new Order(Act.Shot),delay);
            int shotTick=shot.Phase==InputPhase.Ready?ImpactTick(shot.ReadyAt,r.shotTicks):0;

            // NormalIncome awards only one extra segment even when both apply.
            if(u.BonusUntil>f.Tick &&
               (cutTick>0 && cutTick<=u.BonusUntil && Reach(f,u,blade.ReadyAt,cutTick,true,false) ||
                shotTick>0 && shotTick<=u.BonusUntil && Reach(f,u,shot.ReadyAt,shotTick,false,false)))
            {
                DodgeReady=true;
                return;
            }
            if(u.LastTargets==0 || (u.PreviousNormal!=Act.Shot && u.PreviousNormal!=Act.Blade))return;
            bool toBlade=u.PreviousNormal==Act.Shot;
            int hit=toBlade?cutTick:shotTick;
            if(hit<=u.LastNormal || hit<u.LinkReady || (long)hit-u.LastNormal>r.switchWindow)return;
            if(Reach(f,u,toBlade?blade.ReadyAt:shot.ReadyAt,hit,toBlade,true))
                SwitchTo=toBlade?Act.Blade:Act.Shot;
        }

        static int ImpactTick(int start,int windup)=>
            windup>0 && start<=int.MaxValue-windup ? start+windup : 0;

        // Recover commits an arrival before both the cast and the impact.
        // A normal locks its owner's row on startup. A rear blade reaches
        // only columns 2 and 3 of the other side, matching Fight.Queue.
        static int CellAt(Unit unit,int at)=>unit.Moving && unit.Arrival<=at?unit.Destination:unit.Cell;
        static bool Reach(Fight f,Unit u,int start,int hit,bool blade,bool same)
        {
            int from=CellAt(u,start);
            foreach(var v in f.Units)
            {
                if(v.Side==u.Side || !v.Alive || v.Guarding || v.Shields.Count!=0)continue;
                if(same && (u.LastTargets&(1<<v.Id))==0)continue;
                int to=CellAt(v,hit);
                if(Board.Y(from)!=Board.Y(to) || blade && Board.X(from)<2 && Board.X(to)<2)continue;
                if(Uncertain(f,u,v,start,hit,same))continue;
                return true;
            }
            return false;
        }

        // Only visible attacks can suppress a hint. Never inspect an opponent's
        // input buffer, future choices or unrevealed strike masks.
        static bool Uncertain(Fight f,Unit u,Unit v,int start,int hit,bool same)
        {
            foreach(var h in f.Pending)
            {
                if(h.Warn>f.Tick || h.At>hit)continue;
                if(h.Owner==v && (h.Beat.effect==Effect.Move || h.Beat.effect==Effect.Shield))return true;
                if(h.Owner==u && h.Beat.effect==Effect.Move && h.At<start)return true;
                if(same && h.Attack && h.Owner.Side!=u.Side && h.At<hit &&
                   Board.Has(h.Mask,CellAt(u,h.At)))return true;
            }
            return false;
        }
    }
}
