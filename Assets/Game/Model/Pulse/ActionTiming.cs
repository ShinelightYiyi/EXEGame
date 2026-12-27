using System;

namespace Neon.Pulse
{
    public enum InputPhase { Locked, Window, Buffered, Stale, Ready }

    // Read-only timing at the next submission. Geometry, resource costs and
    // future incoming attacks are deliberately not predicted here.
    public readonly struct ActionTiming
    {
        public readonly int Submit, ReadyAt, Window;
        public readonly InputPhase Phase;
        public int Left=>ReadyAt-Submit;
        public bool Centre=>Phase==InputPhase.Window&&Left==(Window+1)/2;
        public ActionTiming(Fight f,Unit u,Order order,int delay=1)
        {
            Submit=f.Tick+Math.Max(1,delay);
            var key=order.Key;
            int wait=key switch
            {
                Act.Guard=>u.GuardReady,
                Act.Left or Act.Right or Act.Finish=>u.CastReady,
                Act.Step or Act.Dash when u.Action==Act.Shot=>0,
                _=>u.Lock
            };
            if(u.Guarding)wait=Math.Max(wait,u.GuardAt+f.Rules.guardTicks+f.Rules.missRecovery);
            ReadyAt=Math.Max(Submit,Math.Max(wait,Math.Max(u.Arrival,u.StunUntil)));
            Window=key is Act.Guard or Act.Shot or Act.Idle?0:f.Rules.bufferTicks;
            bool same=Window>0&&u.Buffer.Key!=Act.Idle&&u.Buffer.Code==order.Code&&u.BufferedUntil>=Submit;
            // Repeating the same command while locked keeps its original expiry.
            // Once unlocked, a fresh press is always legal.
            Phase=same&&u.BufferedUntil>=ReadyAt?InputPhase.Buffered:
                ReadyAt==Submit?InputPhase.Ready:same?InputPhase.Stale:
                ReadyAt-Submit<=Window?InputPhase.Window:InputPhase.Locked;
        }
    }
}
