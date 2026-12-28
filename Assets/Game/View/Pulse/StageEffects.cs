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
            public int Handle,Mask,Variant,Value,Lane,ImpactMask;
            public SkillFx Fx;
            public float Age,Life;
            public Vector2 End;
            public Color Tone;
            public string Label;
            public int ContactMask;
        }
        readonly List<Particle> particles=new(96);
        int shardBudget;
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
                motion.Stop(punch);
                punch=PlayCue(MotionIds.Critical,0,Min(1,contactStrength));
                lens.Contact(contactPoint,contactTint,contactStrength);
                lastPunch=t;
            }
            contactStrength=0;
        }
        static bool Captioned(PulseEvent kind)=>kind is PulseEvent.Perfect or PulseEvent.Block or PulseEvent.Miss
            or PulseEvent.Link or PulseEvent.Dodge or PulseEvent.Shield;
        static string DamageLabel(int value)=>value<0?"盾 "+(-value):value.ToString();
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
                        old.Label=DamageLabel(old.Value);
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
        static int CutIndex(Strike h)
        {
            if(h?.Beat?.cue!=Cue.Slash)return 0;
            return h.Cast?.Skill!=null?Max(0,h.Cast.Skill.beats.IndexOf(h.Beat)):h.Owner.Variant;
        }
        public void Receive(Notice e)
        {
            if(e.Kind is PulseEvent.Perfect or PulseEvent.Shield or PulseEvent.Damage)
                actors.ObserveContact(match.Units[e.Source],e);
            if(ConfirmSupport(e))return;
            var source=match.Units[e.Source];
            bool right=source.Side!=side;
            if(e.Kind==PulseEvent.Cast){DirectFinisher(e,right);return;}
            var v=new Particle{Event=e,Value=e.Value,Life=.24f,Tone=e.Hit!=null?Of(e.Hit.Kind):Snow};
            switch(e.Kind)
            {
                case PulseEvent.Strike:
                    if(e.Hit==null)return;
                    v.Fx=new SkillFx(e.Hit.Beat,Style.trailSeconds,Reduced);
                    if(e.Hit.Beat.effect==Effect.Summon)
                    {
                        v.Tone=Ice;
                        v.Life=Max(1,e.Hit.Beat.durationTicks)/(float)Fight.Hz;
                        v.Handle=StartFx(v.Fx,v.Fx.Life);
                        break;
                    }
                    if(!e.Hit.Attack)return;
                    v.Mask=VisibleMask(e.Hit);
                    if(v.Mask==0)return;
                    v.Variant=CutIndex(e.Hit);
                    v.ImpactMask=SkillFx.ResolveContacts(e.Hit,match.Events,out v.ContactMask)&v.Mask;
                    v.ContactMask&=v.Mask;
                    v.Life=v.Fx.Life*(v.ContactMask!=0?1:.63f);
                    v.Handle=StartFx(v.Fx,v.Life);
                    break;
                case PulseEvent.Dash:
                case PulseEvent.Step:
                    if(Reduced)return;
                    v.Life=Style.trailSeconds*(e.Kind==PulseEvent.Dash?1:.63f);v.Tone=right?Rose:Ice;
                    break;
                case PulseEvent.Shield:case PulseEvent.Charge:
                    if(e.Kind==PulseEvent.Shield)v.Label="护盾 +"+v.Value;
                    v.Tone=Ice;v.Life=.33f;break;
                case PulseEvent.Break:
                    // Multiple stacked barriers can empty in one hit. Their
                    // fragments share one silhouette, even if HP was also lost.
                    foreach(var old in particles)
                        if(old.Event.Kind==PulseEvent.Break&&old.Event.Tick==e.Tick&&old.Event.Source==e.Source)return;
                    v.Tone=Ice;v.Life=Reduced?.14f:.26f;break;
                case PulseEvent.Damage:
                    // Strike describes the attack path. Only nonzero damage (or
                    // absorbed damage) generates debris, heat and a damage label.
                    if(e.Value==0)return;
                    v.Life=.49f;
                    v.Variant=CutIndex(e.Hit);
                    v.Fx=new SkillFx(e.Hit?.Beat,v.Life/1.7f,Reduced);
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
            if(e.Kind==PulseEvent.Damage)v.Label=DamageLabel(v.Value);
            if(particles.Count>=96){motion.Stop(particles[0].Handle);particles.RemoveAt(0);}
            particles.Add(v);
        }

        // Project both endpoints using this frame's lens and board elevation.
        // The path goes under the fighters, the actual contact goes over them.
        void DrawPaths()
        {
            spriteBudget=Reduced?3:8;
            DrawSupport();
            foreach(var v in particles)
            {
                var e=v.Event;
                if(e.Kind!=PulseEvent.Strike && e.Kind!=PulseEvent.Dash && e.Kind!=PulseEvent.Step)continue;
                bool right=match.Units[e.Source].Side!=side;
                float z=Clamp01(v.Age/v.Life);
                if(e.Kind==PulseEvent.Strike)
                {
                    if(e.Hit.Beat.effect==Effect.Summon)
                    {
                        if(v.Age<v.Fx.Life && match.Units[e.Source].Alive)
                        {
                            float phase=v.Age/v.Fx.Life;
                            var frame=FxFrame(v.Fx,v.Handle,phase);
                            var at=DroneOrigin(e.Hit.Cast,right);
                            var tint=Alpha(v.Tone,frame.Alpha);
                            DrawLocal(v.Fx.Shape,at,1,frame.Scale,tint,phase,true,e.Tick);
                            Stamp(v.Fx,at,1,frame.Scale,tint);
                        }
                        Drone(e,right,z);
                    }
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
            shardBudget=Reduced?0:64;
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
                    case PulseEvent.Break:
                        Shatter(center,lens.Scale(Home(e.Cell,right).y),z);
                        break;
                    case PulseEvent.Drop:
                        // Damage has already drawn the contact. Let the exit
                        // fragments follow it without a second flash or reticle.
                        if(!Reduced)Burst(center,v.Tone,z,16,107,false);
                        else for(int s=-1;s<=1;s+=2)
                        {
                            var edge=center+Vector2.right*(24*s);
                            p.Tri(edge+Vector2.up*10,edge-Vector2.up*10,
                                edge+Vector2.right*(12*s),Alpha(color,.78f*alpha));
                        }
                        break;
                    case PulseEvent.Damage:
                        {
                            if(!Reduced)ImpactSparks(center,v,right);
                            int sign=right?1:-1;
                            if((v.Lane&1)!=0)sign=-sign;
                            float rise=Reduced?0:Sin(z*2.25f)*35;
                            var pt=center+new Vector2(sign*(72+(Reduced?0:z*13)),-36-rise);
                            pt.y=Max(187,pt.y)+(v.Lane/2)*37;
                            string text=v.Label;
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
                else motion.Stop(v.Handle);
            }
            if(count<particles.Count)particles.RemoveRange(count,particles.Count-count);
        }
        void Caption(Vector2 at,Particle v,bool right,float phase)
        {
            string caption=v.Event.Kind switch
            {
                PulseEvent.Link=>"变招命中",PulseEvent.Dodge=>"精准闪避",PulseEvent.Miss=>"格挡落空",
                PulseEvent.Perfect=>"完美格挡",PulseEvent.Shield=>v.Label,_=>"格挡"
            };
            float x=Clamp(at.x+(right?-1:1)*81,66,1534);
            float y=Max(185,at.y-63-(Reduced?0:phase*21))+v.Lane*30;
            float opacity=Clamp01((1-phase)*4);
            p.Rect(x-51,y-14,102,28,Alpha(Void,.9f*opacity));
            p.Text(caption,x,y,17,Alpha(v.Tone,opacity),TextAnchor.MiddleCenter,true);
        }
        int Fragments(int requested)
        {
            if(shardBudget<=0)return 0;
            int n=Min(shardBudget,Effects.Fragments(Style.Fragments(requested,Reduced)));
            shardBudget-=n;
            return n;
        }
        void Burst(Vector2 center,Color c,float z,int count,float radius,bool flash=true)
        {
            count=Fragments(count);
            for(int j=0;j<count;j++)
            {
                var dir=Polar(j*2.4f,1);
                var ortho=Vector2.Perpendicular(dir);
                float start=flash?0:.20f;
                float travel=start+(1-start)*(1-Pow(1-z,3));
                var end=center+dir*((.47f+Hash(j+3)*.53f)*radius*travel)+Vector2.up*(z*z*22);
                float size=(1-z)*(j%3==0?3:1.7f);
                p.Tri(end+ortho*size,end-ortho*size,end-dir*(size*6*Style.fragmentLength),
                    Alpha(j%3==0?Snow:c,(1-z*z)*(flash?1:.82f)));
            }
            if(!flash||Reduced||Effects.Light<=0||match.Book.feel.flash<=0)return;
            float q=Clamp01((1-4*z)*Effects.Light);
            if(q<=0)return;
            p.Disc(center,16*q,Alpha(c,q));
            for(int k=0;k<4;k++)
            {
                var dir=Polar(PI*k*.5f-.35f,1);var v=Vector2.Perpendicular(dir)*6*q;
                p.Tri(center-v,center+v,center+dir*44*q,Snow);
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
            var frame=FxFrame(v.Fx,v.Handle,z);
            float power=Reduced?.62f:Clamp01(1-z);
            if(frame.Alpha<.015f)return;
            Color color=Alpha(v.Tone,frame.Alpha);
            float sign=right?-1:1;
            bool drone=h.Cast.Skill?.beats[0].effect==Effect.Summon;
            Vector2 source=drone?DroneOrigin(h.Cast,right):Floor(e.Cell,right,24);
            var cue=v.Fx.Shape;
            bool local=cue!=Cue.Slash && cue!=Cue.Laser;
            for(int c=0;c<16;c++)
            {
                if(!Board.Has(v.Mask,c))continue;
                int row=Board.Y(c);
                float scale=lens.Scale(Home(c,!right).y);
                var far=Floor(c,!right,17);
                if(local)
                {
                    bool landed=Board.Has(v.ImpactMask,c);
                    var tint=landed?color:Alpha(v.Tone,frame.Alpha*.37f);
                    if(h.Cast.Action==Act.Finish&&cue==Cue.Thunder&&h.Kind==AttackKind.White)
                        FinishBolt(far,scale,frame.Scale,tint,z,landed);
                    else DrawLocal(cue,far,scale,frame.Scale,tint,z,landed,h.Cast.Id*31+c);
                    if(landed)AttackStamp(v.Fx,far,sign,scale,frame.Scale,color);
                    continue;
                }
                // Scan local X from the back to the front. A gap in a custom
                // mask or an untargeted row must not be bridged by a hot beam.
                int first=c;
                while(Board.X(c)<3&&Board.Has(v.Mask,c+1))c++;
                var end=far+Vector2.right*(sign*63*scale);
                var start=Floor(c,!right,17)-Vector2.right*(sign*65*scale);
                int run=((1<<(c-first+1))-1)<<first;
                bool touch=(v.ContactMask&run)!=0;
                float strength=touch?1:.48f;
                float width=Min(12,frame.Scale*(Reduced?2:1+power*strength*(h.Kind==AttackKind.Red?8:5)));
                color=Alpha(v.Tone,frame.Alpha*strength);
                bool sweep=Board.X(c)==3 && Board.Y(e.Cell)==row && cue==Cue.Slash && touch && !drone;
                if(sweep)
                {
                    // A connected slash originates at the leading hand. Other
                    // rows and disjoint masks still use the dim lane connector.
                    start=h.Cast.Action==Act.Blade?NormalGrip(v,right):
                        Floor(e.Cell,right,37)+Vector2.right*(sign*32*scale);
                }
                else if(Board.X(c)==3)
                {
                    var joint=Floor(Board.At(3,row),right,17)+Vector2.right*(sign*61*scale);
                    if(h.Cast.Action==Act.Shot)
                    {
                        source=NormalGrip(v,right);
                        joint=Vector2.Lerp(source,start,.7f);
                    }
                    p.Line(source,joint,Max(1,width*.51f),Alpha(color,.41f*color.a));
                    p.Line(joint,start,Max(1,width*.66f),Alpha(color,.67f*color.a));
                }
                if(cue==Cue.Slash)
                {
                    int contact=c;
                    while(touch&&contact>first&&!Board.Has(v.ContactMask,contact))contact--;
                    SlashRibbon(start,end,Floor(contact,!right,21),v,scale,width,color,z,sweep,touch);
                }
                else
                {
                    p.Line(start,end,width*3,Alpha(color,.13f*color.a));
                    p.Line(start,end,width,color);
                    p.Line(start,end,width*.36f,Alpha(Snow,color.a));
                    if(!Reduced)
                    {
                        var normal=Vector2.Perpendicular((end-start).normalized)*(width*.78f+2);
                        for(int j=0;j<3;j++)
                        {
                            float k=.09f+j*.26f+z*.19f;
                            var offset=j==1?-normal:normal;
                            p.Line(Vector2.Lerp(start,end,k)+offset,Vector2.Lerp(start,end,k+.14f)+offset,
                                1.5f,Alpha(v.Tone,.78f*color.a));
                        }
                    }
                }
                for(int cell=first;cell<=c;cell++)
                    if(Board.Has(v.ImpactMask,cell))
                        AttackStamp(v.Fx,Floor(cell,!right,17),sign,scale,frame.Scale,color);
            }
        }
    }
}
