using System;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        // The original fight, its tape and its report belong to the run.
        // This branch owns only a second Fight, rebuilt from the original inputs.
        public bool BeginRehearsal(int leadTicks=Fight.Hz)
        {
            if(!d.CanPractise||Busy||d.Page!=Panel.Field||report==null||leadTicks<0)return false;
            int at=d.Fight.Tick;
            d.PracticeTick=at;
            d.PracticeStart=Math.Max(0,Math.Min(d.ReplayEnd-1,at-leadTicks));
            d.ReferenceHp=d.Fight.A.Hp;
            d.Reviewing=false;d.FreezeReplay=false;
            d.Mode=Mode.Rehearsal;
            return RestartRehearsal();
        }
        public bool RestartRehearsal()
        {
            if(!d.Rehearsing||d.Page!=Panel.Field||Busy)return false;
            var branch=d.Trip.Rebuild(d.PracticeStart);
            SimulatedA=SimulatedB=default;
            StartField(branch,true);
            d.PracticeHp=branch.Tick==d.PracticeTick?branch.A.Hp:-1;
            d.Countdown=Fight.Hz;
            return true;
        }
        public bool ReturnToReplay()
        {
            if(!d.Rehearsing||Busy||d.Page!=Panel.Field)return false;
            d.Mode=Mode.Playback;d.Reviewing=true;
            SimulatedA=SimulatedB=default;
            return FocusReplay(d.PracticeTick);
        }
    }
}
