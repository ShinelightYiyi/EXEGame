using System;
using System.Collections.Generic;

namespace Neon.MotionLab
{
    public struct MotionFrame
    {
        public float X, Y, Angle, Scale, Alpha, Progress, Glow, Shake, Zoom, Trail;
        public bool Done;
        public static MotionFrame Rest => new MotionFrame { Scale=1, Alpha=1, Zoom=1, Progress=1, Done=true };
    }

    /// <summary>Absolute sampling in authored seconds. No scene, timer or event dependency.</summary>
    public static class MotionSampler
    {
        internal static float Bound(float v,float min,float max,float fallback=0) =>
            float.IsNaN(v) || float.IsInfinity(v) ? fallback : Math.Min(max,Math.Max(min,v));

        public static float Ease(MotionTrack track,float t)
        {
            t=Bound(t,0,1);
            if (t<=0 || t>=1) return t;
            float inv=1-t;
            switch (track.easing)
            {
                case Easing.Smooth: return t*t*(3-2*t);
                case Easing.OutCubic: return 1-inv*inv*inv;
                case Easing.InCubic: return t*t*t;
                case Easing.BackOut: return 1+1.45f*inv*inv-2.45f*inv*inv*inv;
                case Easing.Custom: return track.curve==null?t:Bound(track.curve.Evaluate(t),-4,4,t);
                default: return t;
            }
        }

        static float Value(MotionTrack track,float at)
        {
            float fraction=Ease(track,(at-track.start)/Math.Max(.001f,track.duration));
            float value=track.from+(track.to-track.from)*fraction;
            float neutral=track.channel==Channel.Scale || track.channel==Channel.Zoom || track.channel==Channel.Alpha?1:0;
            return neutral+(value-neutral)*track.intensity;
        }

        struct Candidate
        {
            public MotionTrack Track;
            // Before its first start a channel holds its first 'from'. During a
            // gap it holds the preceding 'to'. List reordering cannot alter this.
            public void Consider(MotionTrack next,float time)
            {
                if (Track==null || (Track.start>time ? next.start<Track.start : next.start<=time && next.start>Track.start))
                    Track=next;
            }
            public float Read(float time,float fallback=0) => Track==null?fallback:Value(Track,time);
        }

        public static MotionFrame Sample(MotionClip clip,float seconds,int part=0,float strength=1,bool reduced=false)
        {
            if (clip==null || clip.duration<=0 || clip.tracks==null) return MotionFrame.Rest;
            int index=Math.Max(0,Math.Min(part,clip.parts-1));
            float time=Bound(seconds-index*clip.stagger,0,clip.duration);
            if (time+.000001f>=clip.duration) time=clip.duration;
            float progress=time/clip.duration;
            Candidate x=default,y=default,angle=default,scale=default,alpha=default,
                flight=default,glow=default,shake=default,zoom=default,trail=default;
            for (int i=0;i<clip.tracks.Count;i++)
            {
                var track=clip.tracks[i];
                if (track==null || !track.enabled) continue;
                switch (track.channel)
                {
                    case Channel.X:x.Consider(track,time);break;
                    case Channel.Y:y.Consider(track,time);break;
                    case Channel.Angle:angle.Consider(track,time);break;
                    case Channel.Scale:scale.Consider(track,time);break;
                    case Channel.Alpha:alpha.Consider(track,time);break;
                    case Channel.Progress:flight.Consider(track,time);break;
                    case Channel.Glow:glow.Consider(track,time);break;
                    case Channel.Shake:shake.Consider(track,time);break;
                    case Channel.Zoom:zoom.Consider(track,time);break;
                    case Channel.Trail:trail.Consider(track,time);break;
                }
            }
            float k=reduced?0:Bound(strength*clip.intensity,0,2);
            return new MotionFrame {
                X=x.Read(time)*k, Y=y.Read(time)*k, Angle=angle.Read(time)*k,
                Scale=Bound(1+(scale.Read(time,1)-1)*k,.001f,12,1),
                Alpha=Bound(alpha.Read(time,1),0,1,1),
                Progress=Bound(flight.Read(time,progress),0,1),
                Zoom=Bound(1+(zoom.Read(time,1)-1)*k,.1f,4,1),
                Glow=Bound(glow.Read(time)*k,0,2), Trail=Bound(trail.Read(time)*k,0,2),
                Shake=Bound(shake.Read(time)*k,0,6), Done=time>=clip.duration
            };
        }
    }

    /// <summary>Independent playheads. Tick is the sole time source. No gameplay callbacks.</summary>
    public sealed class MotionPlayer
    {
        struct Slot
        {
            public MotionClip Clip;
            public int Handle;
            public float Elapsed, Delay, Speed, Strength;
            public uint Consumed;
            public bool Active => Clip!=null && (Delay>0 || Elapsed<Clip.Length);
        }

        const int Capacity=128;
        readonly Slot[] slots=new Slot[Capacity];
        readonly Dictionary<string,MotionClip> index=new Dictionary<string,MotionClip>(StringComparer.Ordinal);
        int cursor,version;
        public bool ReducedMotion { get; set; }
        public float Strength { get; set; } = 1;

        public MotionPlayer() : this(UnityEngine.Resources.Load<MotionLibrary>(MotionLibrary.ResourcePath)) { }
        public MotionPlayer(MotionLibrary library) : this(library ? library.clips : null, true) { }

        /// <summary>Allows tests and tools to run without Resources.Load. First valid ID wins.</summary>
        public MotionPlayer(IEnumerable<MotionClip> clips,bool includeDefaults)
        {
            if (clips!=null) Register(clips);
            if (includeDefaults) Register(MotionDefaults.Catalog());
        }
        void Register(IEnumerable<MotionClip> clips)
        {
            foreach (var clip in clips)
                if (clip!=null && clip.Error()==null && !index.ContainsKey(clip.id)) index.Add(clip.id,clip);
        }

        public bool Has(string id) => id!=null && index.ContainsKey(id);
        internal MotionClip Resolve(string id)=>id!=null && index.TryGetValue(id,out var clip)?clip:null;
        float Seconds(MotionClip clip) => ReducedMotion?Math.Min(clip.Length,.08f):clip.Length;
        public float Duration(string id) => id!=null && index.TryGetValue(id,out var c)?Seconds(c):0;
        public int Play(string id,float delay=0,float strength=1,float speed=1)
        {
            if (id==null || !index.TryGetValue(id,out var clip)) return 0;
            // Prefer empty slots. Keep the last sample available until capacity is exhausted.
            int pos=-1;
            for (int j=0;j<Capacity;j++)
            {
                int i=(cursor+j)&(Capacity-1);
                if (slots[i].Clip==null) { pos=i; break; }
                if (pos<0 && !slots[i].Active) pos=i;
            }
            if (pos<0) return 0; // never evict a live presentation
            cursor=(pos+1)&(Capacity-1);
            version=version>=0x00ffffff?1:version+1;
            int h=version*Capacity+pos;
            slots[pos]=new Slot { Handle=h, Clip=clip, Delay=MotionSampler.Bound(delay,0,600),
                Speed=MotionSampler.Bound(speed,.01f,100,1), Strength=MotionSampler.Bound(strength,0,2,1) };
            return h;
        }
        public void Tick(float dt)
        {
            if (!(dt>0) || float.IsInfinity(dt)) return;
            for (int i=0;i<slots.Length;i++)
            {
                ref var slot=ref slots[i];
                if (!slot.Active) continue;
                float advance=dt;
                if (slot.Delay>0)
                {
                    float spent=Math.Min(advance,slot.Delay);
                    slot.Delay-=spent; advance-=spent;
                }
                if (advance<=0) continue;
                float end=slot.Clip.Length;
                slot.Elapsed+=advance*slot.Speed*(end/Seconds(slot.Clip));
                if (slot.Elapsed+.000001f>=end) slot.Elapsed=end;
            }
        }
        static int Position(int h) => h & (Capacity-1);
        public bool Valid(int h) => h>0 && slots[Position(h)].Handle==h;
        public bool IsPlaying(int h) => Valid(h) && slots[Position(h)].Active;
        public MotionFrame Sample(int h,int part=0)
        {
            if (!Valid(h)) return MotionFrame.Rest;
            ref var slot=ref slots[Position(h)];
            MotionFrame f=MotionSampler.Sample(slot.Clip,slot.Elapsed,part,
                MotionSampler.Bound(Strength,0,2,1)*slot.Strength,ReducedMotion);
            if (slot.Delay>0) f.Done=false;
            return f;
        }
        public void Skip(int h)
        {
            if (!Valid(h)) return;
            ref var slot=ref slots[Position(h)];
            slot.Delay=0; slot.Elapsed=slot.Clip.Length;
        }
        public void SkipAll()
        {
            for (int i=0;i<slots.Length;i++) if (slots[i].Active) Skip(slots[i].Handle);
        }
        public void Stop(int h) { if (Valid(h)) slots[Position(h)]=default; }
        public void Clear() { Array.Clear(slots,0,slots.Length); cursor=0; }

        // Markers can only be polled. Seeking or skipping cannot invoke arbitrary code.
        uint Reached(int h,string id)
        {
            if (!Valid(h) || string.IsNullOrEmpty(id)) return 0;
            ref var s=ref slots[Position(h)];
            if (s.Delay>0) return 0;
            var markers=s.Clip.markers;
            for (int i=0;i<markers.Count && i<32;i++)
                if (markers[i].id==id && s.Elapsed+.00001f>=markers[i].time) return 1u<<i;
            return 0;
        }
        public bool Marker(int h,string id) => Reached(h,id)!=0;
        public bool Consume(int h,string id)
        {
            uint bit=Reached(h,id);
            if (bit==0) return false;
            ref var s=ref slots[Position(h)];
            if ((s.Consumed&bit)!=0) return false;
            s.Consumed|=bit;
            return true;
        }
    }
}
