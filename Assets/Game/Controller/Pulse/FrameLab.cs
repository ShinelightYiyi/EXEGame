namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        bool advanceOne;
        float labDelta;
        bool InFrameLab=>d.Page==Panel.Field&&d.Mode==Mode.Training&&d.Fight!=null&&
            !d.Reviewing&&!Busy&&!motion.IsPlaying(field.Ready);
        bool HoldingFrame=>d.FrameHold&&InFrameLab;
        void ResetFrameHold()
        {
            d.FrameHold=advanceOne=false;
            d.LabPending=default;labDelta=0;
        }
        public bool SetTrainingPause(bool hold)
        {
            if(!InFrameLab)return false;
            if(d.FrameHold==hold)return true;
            d.FrameHold=hold;advanceOne=false;accumulator=hitStop=0;
            return true;
        }
        public bool RequestTrainingStep()
        {
            // One press from real time also arms the freeze. Multiple edges
            // in one render frame must never skip a simulation instant.
            if(!InFrameLab||advanceOne)return false;
            SetTrainingPause(true);
            advanceOne=true;
            return true;
        }
        public bool ClearTrainingOrder()
        {
            if(!HoldingFrame)return false;
            // This is the pending controller input. An already submitted order
            // remains part of the simulation, including its ordinary expiry.
            first=d.LabPending=default;
            primary.Reset();d.Swap=false;
            return true;
        }
    }
}
