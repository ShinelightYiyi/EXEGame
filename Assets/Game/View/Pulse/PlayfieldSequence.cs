using Neon.MotionLab;
using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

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

        bool skipBattleTake,victoryTake;
        int journeyTake,entryWave;

        // Only the live expedition gets automatic stage directions. A replay,
        // rehearsal, fast entry or spectator view must not inherit them.
        bool Eligible(bool victory)
        {
            if(skipBattleTake||Screen==null||Screen.Mode!=Mode.Journey||Screen.Reviewing||
                match==null||match.Duel||match.Training||Reduced||!(motion.Strength>0)||
                !Style.AllowsSequence(victory))return false;
            return victory?match.Ended&&match.Winner==side:
                !match.Ended&&match.Tick==0&&motion.IsPlaying(opening);
        }

        void StartJourneySequence(bool victory)
        {
            if(!Eligible(victory))return;
            victoryTake=victory;
            Unit focus=match.Units[side];
            var asset=victory?Style.victorySequence:Style.entrySequence;
            if(victory)
            {
                if(!asset)asset=Resources.Load<StageSequenceAsset>(StageStyle.VictoryResource);
            }
            else
            {
                bool boss=false;
                foreach(var u in match.Units)
                {
                    if(!u.Alive||u.Side==side)continue;
                    focus=u;
                    if(u.Stage==3&&u.Enemy!=null){boss=true;break;}
                }
                if(!asset && boss)asset=Resources.Load<StageSequenceAsset>(StageStyle.BossEntryResource);
                if(!asset)
                {
                    // Regular encounters keep the original single ripple,
                    // but now its tail is also inside the control lockout.
                    float span=Style.SequenceLimit(false,motion);
                    if(span>=.12f)
                    {
                        float delay=Min(.11f,span-.12f);
                        entryWave=Direct(StageCue.Wave,0,false,span-delay,.46f,delay);
                    }
                    return;
                }
            }
            if(!asset||Style.SequenceError(asset.sequence,victory,motion,out _)!=null)return;
            // The normal result UI keeps its own handle. No visual take can
            // grant input, delay the result or write to the battle model.
            if(victory)directions.Reset(true);
            sequencePlayer??=new StageSequencePlayer(motion,directions);
            journeyTake=sequencePlayer.Play(asset.sequence,Style,focus.Cell,focus.Side!=side);
        }

        void ClearSequence()
        {
            StopSequence(true);
            if(entryWave!=0)directions.Cancel(entryWave,true);
            entryWave=journeyTake=0;
        }

        void AdvanceSequence(float dt)
        {
            if(entryWave!=0)
            {
                if(!Eligible(false))directions.Cancel(entryWave,true);
                if(!directions.Active(entryWave))entryWave=0;
            }
            if(journeyTake!=0)
            {
                if(!IsSequenceActive(journeyTake))journeyTake=0;
                else if(!Eligible(victoryTake)){StopSequence(journeyTake,true);journeyTake=0;}
            }
            sequencePlayer?.Advance(dt);
        }

        // A single authored track drives the inlaid strips at the top/bottom
        // edges. They sit below warnings and units, outside the title ribbon.
        void DrawSequenceRails()
        {
            if(journeyTake==0||!IsSequenceActive(journeyTake)||!TrySequenceFrame("rails",out var frame))return;
            float phase=frame.Progress,alpha=frame.Alpha*Sin(PI*phase)*Clamp01(motion.Strength);
            if(alpha<.01f)return;
            float width=2+Min(1,frame.Glow)*2;
            for(int i=victoryTake?0:1;i<=1;i++)
            {
                bool right=i==1;
                float sign=right?-1:1;
                Color tone=victoryTake?Style.heroColor:Style.enemyColor;
                for(int row=0;row<=3;row+=3)
                {
                    p.Plane(lens,Lift(row*4,right)+3);
                    var tip=new Vector2((right?1417:183)+sign*568*phase,row==0?208:629);
                    var trail=Vector2.right*(sign*Min(phase*568,156));
                    p.Line(tip-trail,tip,width+5,Alpha(tone,.22f*alpha));
                    p.Line(tip-trail,tip,width,Alpha(tone,alpha));
                    p.Line(tip-trail*.41f,tip,1.7f,Alpha(Snow,alpha));
                    p.Diamond(tip,5.5f,Alpha(Snow,alpha));
                }
            }
            p.Plane(null);
        }
    }
}
