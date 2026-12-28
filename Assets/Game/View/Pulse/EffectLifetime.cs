using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        // After a seek the deployment beat has been consumed. Its queued shots
        // still share a Cast, even if the pilot has moved or started a new action.
        internal void RestoreSummons()
        {
            if(match==null)return;
            foreach(var shot in match.Pending)
            {
                if(particles.Count>=96)break;
                if(!shot.Attack||shot.At<=match.Tick||!shot.Owner.Alive)continue;
                var cast=shot.Cast;
                var beats=cast?.Skill?.beats;
                if(beats==null||beats.Count==0||beats[0]?.effect!=Effect.Summon)continue;
                var deployment=beats[0];
                int at=cast.Start+deployment.tick;
                int elapsed=match.Tick-at;
                int duration=Max(1,deployment.durationTicks);
                if(elapsed<0||elapsed>=duration)continue;

                bool present=false;
                foreach(var item in particles)
                    if(item.Event.Hit?.Cast==cast&&item.Event.Hit.Beat.effect==Effect.Summon)
                    {present=true;break;}
                if(present)continue;

                // This descriptor belongs only to the view. Leave Fx and Handle
                // at zero to draw the body without replaying its launch flash.
                var hit=new Strike{Owner=shot.Owner,Cast=cast,Beat=deployment,At=at};
                particles.Add(new Particle
                {
                    Event=new Notice(PulseEvent.Strike,at,shot.Owner,0,shot.Owner,hit,0),
                    Age=elapsed/(float)Fight.Hz,Life=duration/(float)Fight.Hz
                });
            }
        }

        // The leave prompt covers the arena while a duel continues. The shared
        // MotionPlayer is already advanced by PulseGame, once per update.
        public void AdvanceHidden(float dt)
        {
            if(match==null||!(dt>=0)||float.IsInfinity(dt))return;
            t+=dt;
            contactStrength=0;
            var me=match.Units[side];
            var at=Home(me.Cell,false);
            if(me.Moving)at=Vector2.Lerp(at,Home(me.Destination,false),Travel(me));
            lens.Pose(match.Book.feel,at,dt,Vector2.zero,1,Reduced);

            int write=0;
            for(int i=0;i<particles.Count;i++)
            {
                var v=particles[i];
                var e=v.Event;
                bool summon=e.Kind==PulseEvent.Strike&&e.Hit.Beat.effect==Effect.Summon;
                // Several network ticks can arrive together. A burst from the
                // start of that batch must not wait for another frame to age.
                float age=Max(0,match.Tick-e.Tick)/(float)Fight.Hz;
                v.Age=summon?age:Max(age,v.Age+dt);
                if(v.Age>=v.Life || (summon&&!match.Units[e.Source].Alive) ||
                    (e.Kind==PulseEvent.Point&&!motion.IsPlaying(v.Handle)))
                {
                    motion.Stop(v.Handle);
                    continue;
                }
                particles[write++]=v;
            }
            if(write<particles.Count)particles.RemoveRange(write,particles.Count-write);

            // Support is normally activated lazily in DrawSupport. Consume past
            // beats while hidden, preserving only future plans and live tails.
            write=0;
            for(int i=0;i<supportFx.Count;i++)
            {
                var item=supportFx[i];
                bool keep=item.Active?t-item.Started<item.Fx.Life:item.Plan.At>match.Tick;
                if(keep&&item.Plan.Owner.Alive)supportFx[write++]=item;
                else motion.Stop(item.Handle);
            }
            if(write<supportFx.Count)supportFx.RemoveRange(write,supportFx.Count-write);
        }
    }
}
