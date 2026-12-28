using System.Collections.Generic;
using Neon.MotionLab;
using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    /// <summary>Read-only VFX settings. Neither the beat nor the simulation is modified.</summary>
    public readonly struct SkillFx
    {
        public readonly float Intensity, Width, Life;
        public readonly string Motion;
        public readonly Sprite Image;
        public readonly Cue Shape;

        static float Limit(float n,float min,float max,float fallback) =>
            n>0 && !float.IsInfinity(n) ? Clamp(n,min,max) : fallback;

        public SkillFx(Beat beat,float inherited=.19f,bool reduced=false)
        {
            Intensity=Limit(beat?.fxIntensity??0,.25f,1.6f,1);
            Width=Limit(beat?.fxWidth??0,.4f,2,1);
            Life=Limit(beat?.fxLife??0,.04f,.60f,Limit(inherited,.04f,.60f,.19f));
            Motion=MotionRules.ValidId(beat?.fxMotion)?beat.fxMotion:null;
            Image=beat?.sprite;
            Shape=beat?.cue??Cue.Laser;
            if(reduced)
            {
                Life=Min(.10f,Life);
                Intensity=Min(.66f,Intensity);
                Width=Min(1,Width);
                Motion=null;
            }
        }

        // A perfect guard is a contact, but must never produce damage debris or
        // the custom impact sprite. A shield absorption is actual negative damage.
        public static int ImpactCells(Strike strike,List<Notice> events,out bool contact)
        {
            int mask=ResolveContacts(strike,events,out int touch);
            contact=touch!=0;
            return mask;
        }

        // A guard on another row must not light up a missed lane.
        internal static int ResolveContacts(Strike strike,List<Notice> events,out int touch)
        {
            int mask=0;
            touch=0;
            if(strike==null || events==null)return mask;
            foreach(var e in events)
            {
                if(e.Hit!=strike || e.Tick!=strike.At)continue;
                if((uint)e.Cell>=16 || !Board.Has(strike.Mask,e.Cell) || (strike.Nullified&(1<<e.Source))!=0)continue;
                if(e.Kind==PulseEvent.Perfect || e.Kind==PulseEvent.Block)touch|=1<<e.Cell;
                if(e.Kind!=PulseEvent.Damage || e.Value==0)continue;
                touch|=1<<e.Cell;
                mask|=1<<e.Cell;
            }
            return mask;
        }
    }

    public sealed partial class Playfield
    {
        // Support effects have no Strike notice. Keep a bounded watch list from
        // the cast and confirm each outcome using the model's actual result.
        struct SupportFx
        {
            public Strike Plan;
            public int Mask, Handle, Origin;
            public float Started;
            public SkillFx Fx;
            public bool Active;
        }
        readonly List<SupportFx> supportFx=new(16);
        Fight watched;
        int spriteBudget;
        void WatchSupport()
        {
            if(watched!=match)
            {
                watched=match;
                supportFx.Clear();
            }
            foreach(var h in match.Pending)
            {
                if(h.Attack || h.Beat.effect==Effect.Summon)continue;
                bool known=false;
                foreach(var item in supportFx)if(item.Plan==h){known=true;break;}
                if(!known && supportFx.Count<48)supportFx.Add(new SupportFx{Plan=h});
            }
        }
        bool ConfirmSupport(Notice e)
        {
            if(e.Kind==PulseEvent.Cast){ WatchSupport(); return false; }
            if(watched!=match || e.Kind is not (PulseEvent.Shield or PulseEvent.Dash or PulseEvent.Heal or PulseEvent.Strike))return false;
            for(int i=0;i<supportFx.Count;i++)
            {
                var item=supportFx[i];
                var h=item.Plan;
                if(h.At!=e.Tick || h.Owner.Id!=e.Source || item.Active)continue;
                switch(h.Beat.effect)
                {
                    case Effect.Shield when e.Kind==PulseEvent.Shield:
                    case Effect.Heal when e.Kind==PulseEvent.Heal:
                        item.Mask=1<<e.Cell;break;
                    case Effect.Move when e.Kind==PulseEvent.Dash:
                        if(item.Mask!=0 || Board.Step(e.Cell,h.Beat.power,0)!=e.Value)continue;
                        item.Mask=1<<e.Value;item.Origin=e.Cell;
                        supportFx[i]=item;
                        return true; // Replaces the generic dash trail for this move.
                    case Effect.Mark:case Effect.Stun:case Effect.DelaySwap:
                        if(e.Kind!=PulseEvent.Strike || e.Hit?.Cast!=h.Cast || h.Beat.group!=e.Hit.Beat.group)continue;
                        foreach(var unit in match.Units)
                        {
                            if((e.Hit.Landed&(1<<unit.Id))==0)continue;
                            if(h.Beat.effect==Effect.Stun && (h.Kind==AttackKind.White || unit.Stage==3))continue;
                            item.Mask|=1<<unit.Cell;
                        }
                        break;
                }
                supportFx[i]=item;
            }
            return false;
        }

        int StartFx(SkillFx fx,float seconds)
        {
            if(fx.Motion==null || Reduced)return 0;
            float speed=motion.Duration(fx.Motion)/seconds;
            // Keep extremely long authored clips from tying up a shared player
            // slot beyond the end of this short-lived VFX.
            return speed>=.01f && speed<=100?motion.Play(fx.Motion,speed:speed):0;
        }
        void DrawSupport()
        {
            // Preview() can queue a cast between simulation steps, before the
            // first set of notifications has been forwarded to this view.
            if(match.Training || watched!=match)WatchSupport();
            int write=0;
            for(int i=0;i<supportFx.Count;i++)
            {
                var item=supportFx[i];
                var h=item.Plan;
                var b=h.Beat;
                if(h.At>match.Tick)
                {
                    if(h.Owner.Alive)supportFx[write++]=item;
                    continue;
                }
                if(!item.Active)
                {
                    if(b.effect==Effect.Fracture)
                    {
                        int expiry=h.At+b.durationTicks+(h.Cast.Upgraded?60:0);
                        foreach(var wall in match.Walls)
                            if(wall.From==h.Cast && wall.Until==expiry && Board.Has(h.Mask,wall.Cell))item.Mask|=1<<wall.Cell;
                    }
                    if(b.effect==Effect.BoostShot && h.Owner.Boost==h.Cast && h.Owner.BoostUntil==h.At+b.durationTicks)
                        item.Mask=1<<h.Owner.Cell;
                    if(item.Mask==0)continue;
                    item.Active=true;item.Started=t;
                    item.Fx=new SkillFx(b,Style.trailSeconds,Reduced);
                    item.Handle=StartFx(item.Fx,item.Fx.Life);
                }
                float z=Clamp01((t-item.Started)/item.Fx.Life);
                if(z>=1){motion.Stop(item.Handle);continue;}
                supportFx[write++]=item;
                bool right=h.Owner.Side!=side;
                bool target=b.effect is Effect.Fracture or Effect.Mark or Effect.Stun or Effect.DelaySwap;
                if(target)right=!right;
                var frame=FxFrame(item.Fx,item.Handle,z);
                for(int c=0;c<16;c++)
                {
                    if(!Board.Has(item.Mask,c))continue;
                    var at=Floor(c,right,b.effect==Effect.Fracture?4:20);
                    float scale=lens.Scale(Home(c,right).y);
                    var color=Alpha(Of(b.kind),frame.Alpha*(target?.74f:.92f));
                    if(b.effect==Effect.Move && !Reduced)
                        Rails(Floor(item.Origin,right,20),at,color,frame.Scale,z);
                    DrawLocal(item.Fx.Shape,at,scale,frame.Scale,color,z,true,c);
                    if(b.effect!=Effect.Fracture)at.x+=(right?-1:1)*22*scale;
                    Stamp(item.Fx,at,scale,frame.Scale,color);
                }
            }
            if(write<supportFx.Count)supportFx.RemoveRange(write,supportFx.Count-write);
        }

        MotionFrame FxFrame(SkillFx fx,int handle,float z)
        {
            var f=Reduced || handle==0 ? MotionFrame.Rest : motion.Sample(handle);
            float energy=fx.Intensity*Clamp(f.Alpha+.16f*f.Glow,0,1.2f);
            f.Alpha=Min(Reduced?.66f:1,energy*(1-z*z));
            f.Scale=Reduced?Min(1,fx.Width):Clamp(fx.Width*(f.Scale+.14f*f.Trail),.4f,2);
            return f;
        }
        void AttackStamp(SkillFx fx,Vector2 at,float sign,float scale,float width,Color color)
        {
            Stamp(fx,at+new Vector2(-sign*25,-5)*scale,scale,width,color);
        }
        void Stamp(SkillFx fx,Vector2 at,float scale,float width,Color color)
        {
            if(spriteBudget<=0 || color.a<.04f || fx.Image is null)return;
            spriteBudget--;
            float size=Clamp(60*scale*Sqrt(width),34,78);
            p.Sprite(fx.Image,at,size,Alpha(color,color.a*(Reduced?.45f:.78f)));
        }

        void Rails(Vector2 start,Vector2 end,Color color,float width,float z)
        {
            var tangent=(end-start).normalized;
            var normal=Vector2.Perpendicular(tangent);
            for(int i=-1;i<=1;i++)
            {
                var a=Vector2.Lerp(start,end,z)+normal*(12*i);
                var b=end+normal*(8*i);
                var w=normal*((i==0?3:1.5f)*width);
                p.Tri(a,b+w,b-w,Alpha(color,.55f*color.a));
            }
        }

        // Tile-local shapes stay narrow enough to keep warning borders legible.
        // A vacant tile only gets a dying trace, never a radial impact.
        void DrawLocal(Cue cue,Vector2 at,float s,float width,Color tint,float z,bool landed,int seed)
        {
            if(tint.a<.015f)return;
            float life=Reduced?.6f:1-z;
            float k=s*(.75f+.25f*Sqrt(width));
            float w=width*(Reduced?1.7f:1.6f+2.8f*life);
            var white=Alpha(Snow,tint.a*.85f);
            var haze=Alpha(tint,.16f*tint.a);
            switch(cue)
            {
                case Cue.Thunder:
                    // Fixed elbow positions avoid flashing noise from render rates.
                    float dir=Hash(seed+43)<.5f?-1:1;
                    var a=at+new Vector2(22*dir,-38-13*life)*k;
                    var b=at+new Vector2(-14*dir,-15)*k;
                    var c=at+new Vector2(14*dir,-19)*k;
                    var d=at+new Vector2(-9*dir,19)*k;
                    p.Line(a,b,w+7,haze);p.Line(c,d,w+6,haze);
                    p.Line(a,b,w,tint);p.Line(b,c,w,tint);p.Line(c,d,w,tint);
                    if(!Reduced)
                    {
                        p.Line(a,b,1.3f,white);p.Line(c,d,1.3f,white);
                        var fork=b+new Vector2(-15*dir,4)*k;
                        p.Line(b,fork,2,tint);p.Line(fork,fork+new Vector2(-10*dir,16)*k,1.3f,tint);
                        if(landed)
                        {
                            var branch=c+new Vector2(15*dir,-7)*k;
                            p.Line(c,branch,2.5f,tint);
                            p.Line(branch,branch+new Vector2(8*dir,13)*k,1.6f,tint);
                            p.Rect(a.x-2,a.y-2,4,4,tint);
                        }
                    }
                    break;
                case Cue.Ember:
                    for(int j=Reduced?0:-1;j<=(Reduced?0:1);j++)
                    {
                        float offset=Hash(seed*7+j)*13;
                        var tip=at+new Vector2(29*j+7*life,18-22*life+offset)*k;
                        float size=(j==0?1:.62f)*k*w;
                        var tail=tip+new Vector2(17,-38)*(life*(j==0?1:.7f)*k);
                        p.Tri(tail,tip-Vector2.right*size,tip+Vector2.right*size,tint);
                        p.Diamond(tip,size*1.85f,haze);
                        if(!Reduced)
                        {
                            var spark=tip+new Vector2(-8,8-offset)*k;
                            if(landed)p.Rect(spark.x-1.5f,spark.y-1.5f,3,3,tint);
                            p.Rect(tail.x,tail.y-5,2,4,tint);
                            p.Line(tip,tip+new Vector2(8,-9)*k*life,1.3f,tint);
                        }
                        p.Rect(tip.x-size*.6f,tip.y-size*.6f,size*1.2f,size*1.2f,white);
                    }
                    break;
                case Cue.Ward:
                    if(!landed){ Trace(at,k,tint);break; }
                    float r=(37+11*(1-life))*k;
                    for(int j=0;j<6;j++)
                    {
                        var from=at+Polar((j+.5f)*PI/3,r);
                        var to=at+Polar((j+1.5f)*PI/3,r);
                        p.Line(from,to,w+5,haze);
                        p.Line(from,to,w*.7f,tint);
                        p.Line(from,Vector2.Lerp(from,to,.24f),w,white);
                    }
                    break;
                case Cue.Drone:
                    if(!landed){ Trace(at,k,tint);break; }
                    for(int j=-1;j<=1;j+=2)
                    {
                        var cap=at+Vector2.right*(j*27*k);
                        p.Line(cap,cap+new Vector2(-j*8,-9)*k,w,tint);
                        p.Line(cap,cap+new Vector2(-j*8,9)*k,w,tint);
                    }
                    break;
                case Cue.Dash:
                    for(int j=-1;j<=1;j+=2)
                    {
                        var tip=at+new Vector2(j*29,0)*k;
                        p.Line(tip,tip+new Vector2(-10*j,-12)*k,w,tint);
                        p.Line(tip,tip+new Vector2(-10*j,12)*k,w,tint);
                    }
                    break;
                case Cue.Laser:case Cue.Slash:
                    var axis=new Vector2(32,cue==Cue.Slash?-19:0)*k;
                    p.Line(at-axis,at+axis,w*2,haze);p.Line(at-axis,at+axis,w,tint);
                    break;
                default:
                    if(!landed){ Trace(at,k,tint);break; }
                    // Split star with deliberate square tips. Standard hit sparks
                    // are still emitted separately, only on nonzero damage.
                    for(int j=0;j<(Reduced?4:8);j++)
                    {
                        var ray=Polar(j*PI*.25f+.16f,1);
                        float outer=(j%2==0?43:31)*k*(1-life*life*.53f);
                        var edge=at+ray*outer;
                        var side=Vector2.Perpendicular(ray)*w*.86f;
                        p.Tri(at+ray*(outer*(1-.81f*life)),edge-side,edge+side,tint);
                        if(!Reduced)p.Rect(edge.x-1.5f,edge.y-1.5f,3,3,white);
                    }
                    break;
            }
        }
        // Stitch variable-width sections instead of overlapping long line
        // segments. The edge is already at full reach on the resolution tick.
        void SlashRibbon(Vector2 start,Vector2 end,Vector2 contact,in Particle v,float scale,float width,Color tint,float z,
            bool sweep,bool touch)
        {
            var hit=v.Event.Hit;
            bool red=hit.Kind==AttackKind.Red;
            bool finish=hit.Cast.Action==Act.Finish;
            bool thrust=hit.Cast.Action==Act.Blade&&v.Variant==2;
            bool reverse=!thrust && (v.Variant&1)!=0;
            float direction=reverse?-1:1;
            float life=Reduced?.62f:1-z;
            float blade=Min(Reduced?2.5f:10,width*Style.arcWidth);
            float arch=(finish?23:thrust?7:reverse?28:32)*direction*scale*(.5f+.5f*life);
            float k=touch?Clamp(InverseLerp(start.x,end.x,contact.x),.03f,.97f):.62f;
            float correction=touch?contact.y-Lerp(start.y,end.y,k):0;
            float extent=Min(1,Abs(end.x-start.x)/480f);
            float tail=Reduced?0:SmoothStep(0,.85f,Clamp01((z-.12f)/.88f));
            int sections=Reduced?9:sweep?22:13;
            bool detail=touch&&!Reduced;
            Vector2 last=default;
            float previous=0;
            var fade=Alpha(tint,tint.a*(red?.26f:.21f));
            var edge=Alpha(Snow,tint.a*.91f);
            for(int j=0;j<=sections;j++)
            {
                float t=j/(float)sections;
                float at=Lerp(tail,1,t);
                // Two arcs meet at the first actual contact, including a
                // rear-rank hit. Match their tangents across the pivot.
                float leg=at<k?k:k-1;
                float u=at<k?at/k:(at-1)/leg;
                float bend=4*u*(1-u)*leg*extent;
                float offset=correction*u*u*(3-2*u);
                var next=Vector2.Lerp(start,end,at)+Vector2.up*(arch*bend+offset);
                // Thin grip, broad striking third and a needle tip.
                float shape=4*t*(1-t)*(.38f+.94f*t);
                float half=.48f+shape*(thrust||finish?.72f:.52f)*blade;
                if(j!=0)
                {
                    Vector2 a=Vector2.up*(previous*direction);
                    Vector2 b=Vector2.up*(half*direction);
                    p.Quad(last-a*2,next-b*2,next+b*2.4f,last+a*2.4f,fade);
                    p.Quad(last-a,next-b,next+b,last+a,tint);
                    if(detail)
                    {
                        if(red)
                        {
                            p.Quad(last+a*.27f,next+b*.27f,next+b*.67f,last+a*.67f,edge);
                            if(t>.16f && t<.94f)
                                p.Quad(last-a*3.2f,next-b*3.2f,next-b*2.72f,last-a*2.72f,
                                    Alpha(tint,.8f*tint.a));
                        }
                        else if(t>.32f && t<.95f)
                            p.Line(last+a*3.4f,next+b*3.4f,thrust?2:1.3f,Alpha(tint,.65f*tint.a));
                        if((finish||thrust)&&t>.47f && t<.87f)
                            p.Line(last-a*4.7f,next-b*4.7f,1.45f,Alpha(tint,.7f*tint.a));
                    }
                }
                last=next;previous=half;
            }
        }

        // The second hit of the finisher is a vertical white cleave through
        // the original locked column. Each tile keeps a separate silhouette.
        void FinishBolt(Vector2 at,float scale,float width,Color tint,float z,bool landed)
        {
            float life=Reduced?.58f:1-z;
            float k=scale*Sqrt(width);
            float w=Min(8,(landed?6.6f:4.9f)*(.3f+.7f*life)*k);
            var axis=new Vector2(-.23f,1)*scale;
            var a=at-axis*(19+36*life);
            var b=at+axis*(37-11*life);
            var mid=Vector2.Lerp(a,b,.53f);
            var offset=Vector2.right*w;
            p.Quad(a,mid-offset,b,mid+offset,tint);
            if(Reduced)return;
            p.Quad(a,mid-offset*2.4f,b,mid+offset*2.4f,Alpha(tint,.21f*tint.a));
            // Short parallel shears stay dim on vacant cells.
            p.Tri(a-offset*4,mid-offset*2.1f,mid-offset*3,Alpha(tint,.78f*tint.a));
            p.Tri(b+offset*4,mid+offset*2.1f,mid+offset*3,Alpha(tint,.78f*tint.a));
            if(!landed)return;
            for(int i=-1;i<=1;i+=2)
            {
                var shoulder=mid+Vector2.right*(i*(13+14*z)*scale);
                p.Tri(shoulder+axis*(13*i),shoulder-axis*(30*i*life),
                    shoulder+offset*(i*1.1f),Alpha(tint,.86f*tint.a));
                p.Line(shoulder+axis*(13*i),mid+axis*(21*i),2*life,tint);
            }
        }

        // The gap opens at the sides of the barrier. Even on a lethal hit,
        // keep the middle clear for the actor, damage or guard feedback.
        void Shatter(Vector2 center,float scale,float z)
        {
            float slide=Reduced?.1f:1-(1-z)*(1-z);
            float a=1-z*z;
            int shards=Fragments(6);
            for(int side=-1;side<=1;side+=2)
            {
                var edge=center+Vector2.right*(side*(36+14*slide)*scale);
                for(int j=-1;j<=1;j+=2)
                {
                    var tip=edge+new Vector2(-side*(18+slide*5),j*(28+13*slide))*scale;
                    var elbow=edge+new Vector2(side*(5-8*slide),j*(12+11*slide))*scale;
                    var root=edge+new Vector2(-side*3,j*(1+10*slide))*scale;
                    p.Line(tip,elbow,2.4f,Alpha(Ice,a));
                    p.Tri(elbow,root,elbow+new Vector2(-side*6,j)*scale,Alpha(Ice,.8f*a));
                    p.Line(root,elbow,1.5f,Alpha(Snow,a));
                }
            }
            for(int i=0;i<shards;i++)
            {
                int side=(i&1)==0?1:-1;
                float drift=Hash(i+31)-.5f;
                var at=center+new Vector2(side*(38+(14+12*Hash(i))*slide),
                    drift*(31+50*slide)+z*z*18)*scale;
                var axis=Polar(i*2.4f+side*slide,scale*(1-z));
                var cross=Vector2.Perpendicular(axis)*2.8f;
                p.Tri(at-cross,at+cross,at+axis*(11*Style.fragmentLength),Alpha(Ice,a));
            }
        }

        // Direction follows the strike. The long shards kick through the
        // target; the short ones peel back along the incoming edge.
        void ImpactSparks(Vector2 center,in Particle v,bool right)
        {
            float z=v.Age/Min(v.Fx.Life,v.Life);
            if(z>=1)return;
            var h=v.Event.Hit;
            bool shield=v.Value<0;
            bool finish=h?.Cast?.Action==Act.Finish;
            bool slash=v.Fx.Shape==Cue.Slash;
            bool vertical=v.Fx.Shape==Cue.Thunder || v.Fx.Shape==Cue.Ember;
            float sign=right?1:-1;
            float incline=slash?((v.Variant&1)==0?-.46f:.46f):-.13f;
            Vector2 axis=(vertical?new Vector2(-.18f*sign,1):new Vector2(sign,incline)).normalized;
            var ortho=Vector2.Perpendicular(axis);
            float width=Sqrt(v.Fx.Width);
            float glow=Min(1,v.Fx.Intensity)*(1-z*z);
            float duration=Min(.2f,match.Book.feel.flash);
            float snap=duration<=0||Reduced?0:Clamp01(1-v.Age/duration)*Effects.Light;
            if(snap>0)
            {
                float length=(finish?51:slash||vertical?41:30)*snap;
                float weight=width*(finish?6.5f:4.4f)*snap;
                for(int i=-1;i<=1;i+=2)
                {
                    var origin=center+axis*(i*(shield?16:1.3f));
                    p.Tri(origin-ortho*weight,origin+ortho*weight,origin+axis*(i*length),
                        Alpha(v.Tone,glow*.95f));
                    p.Tri(origin-ortho*(weight*.43f),origin+ortho*(weight*.43f),
                        origin+axis*(i*length*1.16f),Alpha(Snow,glow));
                    if(!shield)
                    {
                        var edge=center+ortho*(i*6);
                        p.Tri(edge-axis*weight,edge+axis*weight,edge+ortho*(i*length*.46f),Alpha(Snow,glow));
                    }
                }
            }
            int count=Fragments(RoundToInt((shield?4:finish?13:8)*v.Fx.Intensity));
            float travel=1-(1-z)*(1-z)*(1-z);
            for(int j=0;j<count;j++)
            {
                float seed=Hash(j+31);
                var ray=Polar((j%3==0?PI:0)+(Hash(j+5)-.5f)*2.08f,1);
                var dir=axis*ray.x+ortho*ray.y;
                float reach=(shield?42:finish?74:56)*(.62f+.38f*seed);
                var end=center+dir*(13+reach*travel)+Vector2.up*(z*z*14);
                float size=(1-z)*(j%3==1?2.6f:1.7f)*width;
                var cross=Vector2.Perpendicular(dir)*size;
                var tail=end-dir*Min(11+travel*reach,size*(5+3*seed)*Style.fragmentLength);
                var heel=Vector2.Lerp(tail,end,.68f);
                p.Quad(tail,heel-cross,end,heel+cross,Alpha(j%3==2?Snow:v.Tone,glow));
            }
        }

        void Trace(Vector2 center,float scale,Color color)
        {
            var d=new Vector2(15,-7)*scale;
            p.Line(center-d,center+d,2,Alpha(color,color.a*.65f));
        }
    }
}
