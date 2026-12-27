using System.Collections.Generic;
using UnityEngine;
using Neon.MotionLab;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        struct Particle
        {
            public Notice Event;
            public int Handle,Mask,Variant,Value,Lane;
            public float Age,Life;
            public Vector2 End;
            public Color Tone;
            public bool Contact;
        }
        readonly List<Particle> particles=new(64);
        float contactStrength,lastPunch;
        Vector2 contactPoint;
        Color contactTint;

        // Simultaneous hits compete for one camera response. A fresh shock must
        // not restart the entire camera animation every frame of a multi-hit.
        void RequestContact(Notice e,bool right,Color tint,float strength)
        {
            if(strength<=contactStrength)return;
            contactStrength=strength;
            contactPoint=Home(e.Cell,right);
            contactTint=tint;
        }
        void ApplyContact()
        {
            if(contactStrength<=0)return;
            if(!Reduced&&t-lastPunch>=Style.impactGap)
            {
                punch=PlayCue(MotionIds.Critical,0,Min(1,contactStrength));
                lens.Contact(contactPoint,contactTint,contactStrength);
                lastPunch=t;
            }
            contactStrength=0;
        }
        static bool Captioned(PulseEvent kind)=>kind is PulseEvent.Perfect or PulseEvent.Block or PulseEvent.Miss
            or PulseEvent.Link or PulseEvent.Dodge or PulseEvent.Shield;
        bool MergeOrPlace(ref Particle v)
        {
            var e=v.Event;
            bool damage=e.Kind==PulseEvent.Damage;
            if(!damage&&!Captioned(e.Kind))return false;
            int lanes=0;
            for(int i=particles.Count-1;i>=0;i--)
            {
                var old=particles[i];
                var prev=old.Event;
                if(e.Source!=prev.Source||e.Cell!=prev.Cell)continue;
                if(damage && prev.Kind==PulseEvent.Damage)
                {
                    if(e.Tick-prev.Tick<=9 && (v.Value<0)==(old.Value<0))
                    {
                        old.Value+=v.Value;
                        particles[i]=old;
                        return true;
                    }
                }
                else if(damage||!Captioned(prev.Kind))continue;
                else if(prev.Kind==e.Kind&&prev.Tick==e.Tick)return true;
                lanes|=1<<old.Lane;
            }
            while(v.Lane<3 && (lanes&(1<<v.Lane))!=0)v.Lane++;
            return false;
        }
        public void Receive(Notice e)
        {
            var source=match.Units[e.Source];
            bool right=source.Side!=side;
            var v=new Particle{Event=e,Value=e.Value,Life=.24f,Tone=e.Hit!=null?Of(e.Hit.Kind):Snow};
            switch(e.Kind)
            {
                case PulseEvent.Strike:
                    if(e.Hit==null)return;
                    if(e.Hit.Beat.effect==Effect.Summon)
                    {
                        v.Tone=Ice;
                        v.Life=Max(1,e.Hit.Beat.durationTicks)/(float)Fight.Hz;
                        break;
                    }
                    if(!e.Hit.Attack)return;
                    v.Mask=VisibleMask(e.Hit);
                    if(v.Mask==0)return;
                    v.Variant=source.Variant;
                    if(e.Hit.Cast.Skill!=null)
                        v.Variant=Max(0,e.Hit.Cast.Skill.beats.IndexOf(e.Hit.Beat));
                    v.Contact=e.Hit.Landed!=0;
                    foreach(var ev in match.Events)
                        if(ev.Hit==e.Hit && (ev.Kind==PulseEvent.Perfect||ev.Kind==PulseEvent.Block||
                            ev.Kind==PulseEvent.Damage&&ev.Value!=0))v.Contact=true;
                    v.Life=Style.trailSeconds*(v.Contact?1:.63f);
                    break;
                case PulseEvent.Dash:
                case PulseEvent.Step:
                    if(Reduced)return;
                    v.Life=Style.trailSeconds*(e.Kind==PulseEvent.Dash?1:.63f);v.Tone=right?Rose:Ice;
                    break;
                case PulseEvent.Shield:case PulseEvent.Charge:
                    v.Tone=Ice;v.Life=.33f;break;
                case PulseEvent.Damage:
                    // Strike describes the attack path. Only nonzero damage (or
                    // absorbed damage) generates debris, heat and a damage label.
                    if(e.Value==0)return;
                    v.Life=.49f;
                    if(e.Value<0)v.Tone=Ice;
                    int index=e.Cell+(right?16:0);
                    attackHeat[index]=e.Tick;
                    heatColor[index]=v.Tone;
                    if(Abs(e.Value)>=12)RequestContact(e,right,v.Tone,Clamp(.48f+Abs(e.Value)*.02f,.5f,1.1f));
                    break;
                case PulseEvent.Drop:
                    v.Tone=right?Crimson:Ice;
                    v.Life=.56f;
                    RequestContact(e,right,v.Tone,1);break;
                case PulseEvent.Point:
                    if(right&&Screen?.Mode!=Mode.Local)return;
                    v.Handle=PlayCue(MotionIds.Point);
                    v.Life=CueDuration(MotionIds.Point);
                    int slot=source.Sp-1;
                    foreach(var prior in particles)
                        if(prior.Event.Kind==PulseEvent.Point&&prior.Event.Tick==e.Tick&&prior.Event.Source==e.Source)slot--;
                    float fraction=(Max(0,slot)+.5f)/Max(1,match.Rules.maxPoints);
                    v.End=Screen?.Mode==Mode.Local?new Vector2((right?937:177)+147*fraction,711):
                        new Vector2(71+255f*fraction,766);
                    v.Tone=Ice;break;
                case PulseEvent.Perfect:
                    v.Tone=Ice;v.Handle=PlayCue(MotionIds.Parry);
                    v.Life=Max(.38f,CueDuration(MotionIds.Parry));
                    RequestContact(e,right,Ice,1.12f);break;
                case PulseEvent.Link:case PulseEvent.Dodge:case PulseEvent.Block:case PulseEvent.Miss:
                    v.Tone=e.Kind==PulseEvent.Block||e.Kind==PulseEvent.Miss?Fog:Ice;v.Life=.38f;break;
                default:return;
            }
            if(MergeOrPlace(ref v))return;
            if(particles.Count>=96)particles.RemoveAt(0);
            particles.Add(v);
        }

        // Project both endpoints using this frame's lens and board elevation.
        // The path goes under the fighters, the actual contact goes over them.
        void DrawPaths()
        {
            foreach(var v in particles)
            {
                var e=v.Event;
                if(e.Kind!=PulseEvent.Strike && e.Kind!=PulseEvent.Dash && e.Kind!=PulseEvent.Step)continue;
                bool right=match.Units[e.Source].Side!=side;
                float z=Clamp01(v.Age/v.Life);
                if(e.Kind==PulseEvent.Strike)
                {
                    if(e.Hit.Beat.effect==Effect.Summon)Drone(e,right,z);
                    else StrikePath(v,right,z);
                    continue;
                }
                if(Reduced)continue;
                var center=Floor(e.Cell,right,-9);
                var end=Floor(e.Value,right,-9);
                var unit=match.Units[e.Source];
                float k=unit.Moving&&unit.Depart==e.Tick?Travel(unit):1;
                Vector2 delta=end-center,mid=center+delta*k;
                float alpha=1-z*z;
                for(int m=-1;m<=1;m++)
                {
                    var off=Vector2.Perpendicular(delta.normalized)*(m*6);
                    p.Line(center+delta*(z*k)+off,mid+off,2,Alpha(v.Tone,.55f*alpha));
                }
                p.Ellipse(center,24+z*20,7+z*3,Alpha(v.Tone,.12f*alpha));
            }
        }

        // UI is painted after the opaque bottom bar. Composite the points there
        // so their flight is visible all the way into the actual SP segments.
        internal void DrawPointTrails()
        {
            foreach(var v in particles)
            {
                if(v.Event.Kind!=PulseEvent.Point)continue;
                var point=motion.Sample(v.Handle);
                var center=Floor(v.Event.Cell,match.Units[v.Event.Source].Side!=side,19);
                var loc=Style.PointPath(center,v.End,point,Reduced);
                p.Disc(loc,12*point.Scale,Alpha(Ice,.19f));
                p.Diamond(loc,7*point.Scale,Ice);
                p.Diamond(loc,3,Snow);
            }
        }
        void DrawEffects(float dt)
        {
            int count=0;
            for(int i=0;i<particles.Count;i++)
            {
                var v=particles[i];
                var e=v.Event;
                bool right=match.Units[e.Source].Side!=side;
                bool summoned=e.Kind==PulseEvent.Strike && e.Hit.Beat.effect==Effect.Summon;
                float z=Clamp01(v.Age/v.Life);
                float alpha=1-z*z;
                Color color=Alpha(v.Tone,alpha);
                var center=Floor(e.Cell,right,21);
                switch(e.Kind)
                {
                    case PulseEvent.Perfect:
                        var guard=motion.Sample(v.Handle);
                        if(!guard.Done&&guard.Alpha>0)
                        {
                            p.Ring(center,guard.Scale*54,3,Alpha(Ice,guard.Alpha));
                            p.Ring(center,guard.Scale*59,1,Alpha(Snow,guard.Alpha));
                            if(!Reduced)Burst(center,v.Tone,z,15,94);
                        }
                        break;
                    case PulseEvent.Damage:
                    case PulseEvent.Drop:
                        bool down=e.Kind==PulseEvent.Drop;
                        if(!Reduced)Burst(center,v.Tone,down?z:Min(1,z*1.7f),down?21:9,down?132:60);
                        if(down)p.Ring(center,20+80*(1-Pow(1-z,3)),3*(1-z),Alpha(color,.8f*(1-z)));
                        else
                        {
                            int sign=right?1:-1;
                            if((v.Lane&1)!=0)sign=-sign;
                            float rise=Reduced?0:Sin(z*2.25f)*35;
                            var pt=center+new Vector2(sign*(72+(Reduced?0:z*13)),-36-rise);
                            pt.y=Max(187,pt.y)+(v.Lane/2)*37;
                            string text=v.Value<0?"盾 "+(-v.Value):v.Value.ToString();
                            float k=Reduced?1:1+.28f*Sin(Min(1,z*4)*PI);
                            int size=RoundToInt((v.Value>=16?31:24)*k);
                            p.Text(text,pt.x+2,pt.y+2,size,Alpha(Void,alpha),TextAnchor.MiddleCenter,true);
                            p.Text(text,pt.x,pt.y,size,color,TextAnchor.MiddleCenter,true);
                        }
                        break;
                    case PulseEvent.Shield:
                    case PulseEvent.Charge:
                        p.Arc(center,40+18*z,3,PI*(1+z),PI*(2+z),color);break;
                }
                if(Captioned(e.Kind))Caption(center,v,right,z);
                if(summoned)v.Age=(match.Tick-e.Tick)/(float)Fight.Hz;
                else v.Age+=dt;
                bool alive=e.Kind==PulseEvent.Point?motion.IsPlaying(v.Handle):v.Age<v.Life;
                if(alive&&(!summoned||match.Units[e.Source].Alive))particles[count++]=v;
            }
            if(count<particles.Count)particles.RemoveRange(count,particles.Count-count);
        }
        void Caption(Vector2 at,Particle v,bool right,float phase)
        {
            string caption=v.Event.Kind switch
            {
                PulseEvent.Link=>"变招命中",PulseEvent.Dodge=>"精准闪避",PulseEvent.Miss=>"格挡落空",
                PulseEvent.Perfect=>"完美格挡",PulseEvent.Shield=>"护盾 +"+v.Value,_=>"格挡"
            };
            float x=Clamp(at.x+(right?-1:1)*81,66,1534);
            float y=Max(185,at.y-63-(Reduced?0:phase*21))+v.Lane*30;
            float opacity=Clamp01((1-phase)*4);
            p.Rect(x-51,y-14,102,28,Alpha(Void,.9f*opacity));
            p.Text(caption,x,y,17,Alpha(v.Tone,opacity),TextAnchor.MiddleCenter,true);
        }
        void Burst(Vector2 center,Color c,float z,int count,float radius)
        {
            if(z>=1)return;
            count=Style.Fragments(count,Reduced);
            for(int j=0;j<count;j++)
            {
                Vector2 dir=Polar(j*2.4f,1);Vector2 ortho=Vector2.Perpendicular(dir);
                var end=center+dir*((.47f+Hash(j+3)*.53f)*radius*(1-Pow(1-z,3)))+Vector2.up*(z*z*22);
                float size=(1-z)*(j%3==0?3:1.7f);
                p.Tri(end+ortho*size,end-ortho*size,end-dir*(size*6*Style.fragmentLength),Alpha(j%3==0?Snow:c,1-z*z));
            }
            float q=Clamp01(1-4*z);
            if(q>0)
            {
                p.Disc(center,16*q,Alpha(c,q));
                for(int k=0;k<4;k++)
                {
                    var dir=Polar(PI*k*.5f-.35f,1);var v=Vector2.Perpendicular(dir)*6*q;
                    p.Tri(center-v,center+v,center+dir*44*q,Snow);
                }
            }
        }
        Vector2 DroneOrigin(Cast cast,bool right)
        {
            float scale=lens.Scale(Home(cast.Origin,right).y);
            return Floor(cast.Origin,right,54)+new Vector2((right?1:-1)*39,Reduced?0:Sin(t*6)*3)*scale;
        }
        void Drone(Notice e,bool right,float phase)
        {
            if(!match.Units[e.Source].Alive)return;
            var a=DroneOrigin(e.Hit.Cast,right);
            float size=Reduced?1:Clamp01(Min(phase*16,(1-phase)*20));
            float facing=right?-1:1;
            p.Diamond(a,14*size,Void);
            p.Diamond(a,10*size,Rule);
            p.Diamond(a,7*size,Deep);
            p.Diamond(a+Vector2.right*(3*facing*size),4*size,Ice);
            for(int j=-1;j<2;j+=2)
                p.Line(a+new Vector2(-11*facing,9*j)*size,a+new Vector2(6*facing,6*j)*size,2*size,Snow);
        }

        void StrikePath(Particle v,bool right,float z)
        {
            var e=v.Event;
            var h=e.Hit;
            float power=Clamp01(1-z);
            float strength=v.Contact?1:.5f;
            float width=Reduced?2:1+power*strength*(h.Kind==AttackKind.Red?8:5);
            Color color=Alpha(v.Tone,power*strength);
            float sign=right?-1:1;
            bool drone=h.Cast.Skill?.beats[0].effect==Effect.Summon;
            Vector2 source=drone?DroneOrigin(h.Cast,right):Floor(e.Cell,right,24);
            bool vertical=h.Beat.cue==Cue.Thunder||h.Beat.cue==Cue.Ember;
            for(int c=0;c<16;c++)
            {
                if(!Board.Has(v.Mask,c))continue;
                int row=Board.Y(c);
                float scale=lens.Scale(Home(c,!right).y);
                var far=Floor(c,!right,17);
                if(vertical)
                {
                    // Short strokes stay inside the indicated lane. Empty tiles
                    // never spawn an impact ring, sparks or residual heat.
                    var from=far+new Vector2(9,-54)*scale*power;
                    var to=far+Vector2.up*(18*scale);
                    p.Line(to,from,width+7,Alpha(color,.19f*color.a));
                    p.Line(to,from,width,color);
                    continue;
                }
                // Scan local X from the back to the front. A gap in a custom
                // mask or an untargeted row must not be bridged by a hot beam.
                while(Board.X(c)<3&&Board.Has(v.Mask,c+1))c++;
                var end=far+Vector2.right*(sign*63*scale);
                var start=Floor(c,!right,17)-Vector2.right*(sign*65*scale);
                bool sweep=Board.X(c)==3 && Board.Y(e.Cell)==row && h.Beat.cue==Cue.Slash && v.Contact && !drone;
                if(sweep)
                {
                    // A connected slash originates at the leading hand. Other
                    // rows and disjoint masks still use the dim lane connector.
                    float lift=h.Cast.Action==Act.Blade && v.Variant==1?20:37;
                    start=Floor(e.Cell,right,lift)+Vector2.right*(sign*32*scale);
                }
                else if(Board.X(c)==3)
                {
                    var joint=Floor(Board.At(3,row),right,17)+Vector2.right*(sign*61*scale);
                    p.Line(source,joint,Max(1,width*.51f),Alpha(color,.41f*color.a));
                    p.Line(joint,start,Max(1,width*.66f),Alpha(color,.67f*color.a));
                }
                if(h.Beat.cue==Cue.Slash)
                {
                    float arc=(v.Variant==2?13:v.Variant%2==0?27:-27)*power*scale;
                    var last=start;
                    int segments=sweep?28:18;
                    float blade=width*Style.arcWidth;
                    for(int j=1;j<=segments;j++)
                    {
                        float k=(float)j/segments,bow=Sin(k*PI);
                        float curve=sweep?bow:bow*(1-2.9f*k);
                        var next=Vector2.Lerp(start,end,k)+Vector2.up*(arc*curve);
                        p.Line(last,next,(1+bow*2)*blade,Alpha(color,(sweep?.42f:.33f)*color.a));
                        p.Line(last,next,Max(1,blade*bow),color);
                        last=next;
                    }
                }
                else
                {
                    p.Line(start,end,width*3,Alpha(color,.13f*color.a));
                    p.Line(start,end,width,color);
                    p.Line(start,end,width*.36f,Alpha(Snow,color.a));
                }
            }
        }
    }
}
