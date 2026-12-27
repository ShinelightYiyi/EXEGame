using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon.MotionLab
{
    public enum StageCue { Focus, Push, Wave }

    /// <summary>A bounded, additive offset from this frame's normal camera and floor pose.</summary>
    public struct StagePose
    {
        public Vector2 Pan { get; private set; }
        public float ZoomDelta { get; private set; }
        Vector4 left,right;

        public float Lift(int row,bool farSide)=>(uint)row>=4?0:(farSide?right:left)[row];

        internal void Focus(int cell,bool other,float amount)
        {
            // X=3 is always the forward column. Keep the selected side in frame.
            float x=(555-(cell&3)*150)/555f;
            float y=(1.5f-(cell>>2))*.29f;
            Pan+=new Vector2(other?-x:x,y)*amount;
        }
        internal void Push(float amount)=>ZoomDelta+=amount*.01f;
        internal void Wave(int cell,bool other,float progress,float amount)
        {
            for(int i=0;i<4;i++)
            {
                float lag=Abs(i-(cell>>2))*.095f;
                left[i]+=Ripple(progress-lag-(other?.055f:0))*amount;
                right[i]+=Ripple(progress-lag-(other?0:.055f))*amount;
            }
        }
        static float Ripple(float t)
        {
            if(t<=0 || t>=.66f)return 0;
            float u=t/.66f;
            float arc=Sin(PI*u);
            return arc*arc*(1.8f-2.5f*u);
        }
        static void LimitRows(ref Vector4 rows)
        {
            rows.x=Clamp(rows.x,-8,8);
            for(int i=1;i<4;i++)rows[i]=Clamp(rows[i],Max(-8,rows[i-1]-5),Min(8,rows[i-1]+5));
        }
        internal void Limit()
        {
            Pan=new Vector2(Clamp(Pan.x,-18,18),Clamp(Pan.y,-8,8));
            ZoomDelta=Clamp(ZoomDelta,0,.03f);
            LimitRows(ref left);LimitRows(ref right);
        }
    }

    /// <summary>
    /// A separate clock for stage directions. Sampling an authored progress track
    /// never consumes markers or playhead slots in the game's motion player.
    /// </summary>
    public sealed class StageDirector
    {
        struct Job
        {
            public StageCue Cue;
            public int Cell,Handle;
            public bool Right;
            public float Age,Length,Gain,Release,Left;
            public MotionClip Clip;
        }
        const int Capacity=6;
        readonly Job[] jobs=new Job[Capacity];
        readonly MotionPlayer player;
        int serial;
        public StagePose Pose { get; private set; }
        public StageDirector(MotionPlayer player)=>this.player=player??throw new ArgumentNullException(nameof(player));

        public static float Duration(StageCue cue)=>cue switch
        {
            StageCue.Focus=>.48f,StageCue.Push=>.38f,StageCue.Wave=>.58f,_=>0
        };

        /// <summary>Zero seconds selects the default. Empty ID uses the scene binding.</summary>
        public int Play(StageStyle style,StageCue cue,int cell=0,bool right=false,float seconds=0,
            float strength=1,float delay=0,string motionId=null)
        {
            if(style==null || player.ReducedMotion || !(player.Strength>0) ||
                (uint)cue>(uint)StageCue.Wave || (uint)cell>=16)return 0;
            if(seconds==0)seconds=Duration(cue);
            if(!MotionRules.In(seconds,.12f,2) || !MotionRules.In(delay,0,2) ||
                !MotionRules.In(strength,.001f,2))return 0;
            int place=-1,count=0;
            for(int i=0;i<Capacity;i++)
            {
                ref var old=ref jobs[i];
                if(old.Handle==0){if(place<0)place=i;continue;}
                if(old.Cue!=cue)continue;
                // Limit starts of the same type, including scheduled cues.
                if(Abs(old.Age+delay)<.10f || ++count>=2)return 0;
            }
            if(place<0)return 0;
            string id=string.IsNullOrEmpty(motionId)?style.DirectionId(cue):motionId;
            var clip=player.Resolve(id);
            if(clip==null && !string.IsNullOrEmpty(motionId))return 0;
            serial=serial>=int.MaxValue?1:serial+1;
            jobs[place]=new Job
            {
                Handle=serial,Cue=cue,Right=right,Cell=cell,Length=seconds,Age=-delay,
                Gain=style.DirectionAmount(cue)*strength,Clip=clip
            };
            return serial;
        }

        public bool Active(int handle)
        {
            if(handle>0)foreach(var job in jobs)if(job.Handle==handle)return true;
            return false;
        }

        static void Stop(ref Job job,bool immediate)
        {
            if(immediate || job.Age<=0){job=default;return;}
            if(job.Release>0)return;
            job.Left=job.Release=Min(.1f,job.Length-job.Age);
        }
        public bool Cancel(int handle,bool immediate=false)
        {
            if(handle<=0)return false;
            for(int i=0;i<Capacity;i++)
            {
                if(jobs[i].Handle!=handle)continue;
                Stop(ref jobs[i],immediate);
                if(immediate)Tick(0);
                return true;
            }
            return false;
        }
        public void Reset(bool immediate=false)
        {
            for(int i=0;i<Capacity;i++)Stop(ref jobs[i],immediate);
            if(immediate)Pose=default;
        }

        public StagePose Tick(float seconds)
        {
            if(player.ReducedMotion || !(player.Strength>0))
            {
                Reset(true);return default;
            }
            float dt=seconds>0 && !float.IsInfinity(seconds)?seconds:0;
            StagePose pose=default;
            for(int i=0;i<Capacity;i++)
            {
                ref var job=ref jobs[i];
                if(job.Handle==0)continue;
                float gain=job.Gain*Min(2,player.Strength);
                if(job.Release>0)
                {
                    // Hold phase during recovery so a deliberate cancellation
                    // cannot grow into a larger movement on the next frame.
                    job.Left-=dt;
                    if(job.Left<=.000001f){job=default;continue;}
                    gain*=SmoothStep(0,1,job.Left/job.Release);
                }
                else job.Age+=dt;
                if(job.Age<0)continue;
                if(job.Age+.000001f>=job.Length){job=default;continue;}
                float t=job.Age/job.Length;
                float u=job.Clip==null?t:MotionSampler.Sample(job.Clip,t*job.Clip.duration).Progress;
                // Always begin and end at rest, even with a discontinuous or
                // reversed authored progress channel. Ignore X/Y/Shake entirely.
                gain*=SmoothStep(0,1,Min(t,1-t)/.18f);
                if(job.Cue==StageCue.Wave)pose.Wave(job.Cell,job.Right,u,gain);
                else
                {
                    float level=SmoothStep(0,1,u/.34f)*SmoothStep(0,1,(1-u)/.46f);
                    if(job.Cue==StageCue.Focus)pose.Focus(job.Cell,job.Right,level*gain);
                    else pose.Push(level*gain);
                }
            }
            pose.Limit();
            return Pose=pose;
        }
    }
}
