using Neon.MotionLab;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        StageSequencePlayer sequencePlayer;

        /// <summary>Plays a presentation-only take on this battle's shared director.</summary>
        public int PlaySequence(StageSequence sequence,int cell=0,bool right=false,float strength=1)
        {
            if(match==null||result!=0)return 0;
            sequencePlayer??=new StageSequencePlayer(motion,directions);
            return sequencePlayer.Play(sequence,Style,cell,right,strength);
        }

        public int PlaySequence(StageSequenceAsset asset,int cell=0,bool right=false,float strength=1)
            =>asset?PlaySequence(asset.sequence,cell,right,strength):0;

        public bool SequenceActive=>sequencePlayer?.Active??false;
        public bool IsSequenceActive(int handle)=>sequencePlayer?.IsPlaying(handle)??false;
        public bool StopSequence(bool immediate=false)=>sequencePlayer?.Stop(immediate)??false;
        public bool StopSequence(int handle,bool immediate=false)=>sequencePlayer?.Stop(handle,immediate)??false;

        public MotionFrame SequenceFrame(string key,int part=0)=>sequencePlayer?.Sample(key,part)??MotionFrame.Rest;
        public bool TrySequenceFrame(string key,out MotionFrame frame,int part=0)
        {
            frame=MotionFrame.Rest;
            return sequencePlayer!=null&&sequencePlayer.TrySample(key,out frame,part);
        }

        void AdvanceSequence(float dt)=>sequencePlayer?.Advance(dt);
    }
}
