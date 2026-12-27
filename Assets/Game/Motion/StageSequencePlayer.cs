using System;

namespace Neon.MotionLab
{
    /// <summary>
    /// One named take, with parallel steps. The host advances this before
    /// StageDirector.Tick using the same delta. It never ticks a shared clock.
    /// </summary>
    public sealed class StageSequencePlayer
    {
        struct Part
        {
            public string Key, Override;
            public MotionClip Clip;
            public StageCue Cue;
            public int Cell, Handle;
            public bool Right;
            public float At, Seconds, Gain;
        }
        readonly Part[] parts=new Part[StageSequence.MaxSteps];
        readonly MotionPlayer player;
        readonly StageDirector director;
        StageStyle style;
        int count,next,serial;
        public bool Active {get;private set;}
        public int Handle {get;private set;}
        public float Time {get;private set;}
        public float Duration {get;private set;}
        public int MissedDirections {get;private set;}

        public StageSequencePlayer(MotionPlayer player,StageDirector director)
        {
            this.player=player??throw new ArgumentNullException(nameof(player));
            this.director=director??throw new ArgumentNullException(nameof(director));
        }

        // Validation precedes interruption. An invalid replacement leaves the
        // live take and all independent director jobs untouched.
        public int Play(StageSequence sequence,StageStyle scene,int cell=0,bool right=false,float strength=1)
        {
            if(sequence==null || (uint)cell>=16 || !MotionRules.In(strength,.001f,2) ||
                sequence.Error(scene,player)!=null)return 0;
            Stop(true);
            Array.Clear(parts,0,count);
            count=next=MissedDirections=0;
            Time=Duration=0;
            style=scene;
            foreach(var step in sequence.steps)
            {
                var part=new Part
                {
                    Key=step.key, At=step.at*60/sequence.bpm,
                    Seconds=step.Seconds(sequence.bpm,style,player),
                    Gain=MotionSampler.Bound(step.strength*strength,.001f,2),
                    Cell=step.follow?cell:step.cell, Right=step.follow?right:step.right,
                    Cue=step.Direction, Override=step.motion
                };
                if(step.action==StageAction.Motion)part.Clip=player.Resolve(step.ResolveId(scene,player));
                Duration=Math.Max(Duration,part.At+part.Seconds);
                int j=count++;
                while(j>0&&parts[j-1].At>part.At){parts[j]=parts[j-1];j--;}
                parts[j]=part;
            }
            Handle=serial=serial==int.MaxValue?1:serial+1;
            Active=true;
            Advance(0);
            return Handle;
        }

        public bool IsPlaying(int handle)=>Active&&handle==Handle;
        public bool Stop(int handle,bool immediate=false)=>IsPlaying(handle)&&Stop(immediate);

        public bool Stop(bool immediate=false)
        {
            bool running=Active;
            Active=false;
            // Retain handles during a soft release so a subsequent hard reset
            // can still retire those jobs. Never reset the shared director.
            for(int i=0;i<next;i++)
                if(parts[i].Handle!=0)director.Cancel(parts[i].Handle,immediate);
            return running;
        }

        public void Advance(float dt)
        {
            if(!Active || !(dt>=0) || float.IsInfinity(dt))return;
            float previous=Time;
            Time=Math.Min(Duration,Time+dt);
            while(next<count && parts[next].At<=Time)
            {
                ref var part=ref parts[next++];
                if(part.Clip!=null || player.ReducedMotion || !(player.Strength>0))continue;
                // Schedule only the current frame, not the entire show. This
                // keeps all six slots available to unrelated gameplay cues.
                float delay=Math.Max(0,part.At-previous);
                if(Time<part.At+part.Seconds && delay<=2)
                    part.Handle=director.Play(style,part.Cue,part.Cell,part.Right,
                        part.Seconds,part.Gain,delay,part.Override);
                if(part.Handle==0)MissedDirections++;
            }
            if(Time>=Duration)Active=false;
        }

        public bool TrySample(string key,out MotionFrame frame,int part=0)
        {
            frame=MotionFrame.Rest;
            if(!Active)return false;
            for(int i=0;i<next;i++)
            {
                ref var item=ref parts[i];
                if(item.Key!=key || item.Clip==null)continue;
                float local=Time-item.At;
                if(local>=item.Seconds)return false;
                float seconds=item.Clip.Length*(local/item.Seconds);
                float strength=MotionSampler.Bound(player.Strength,0,2,1)*item.Gain;
                frame=MotionSampler.Sample(item.Clip,seconds,part,strength,player.ReducedMotion);
                return true;
            }
            return false;
        }
        public MotionFrame Sample(string key,int part=0)
        {
            TrySample(key,out var frame,part);
            return frame;
        }
    }
}
