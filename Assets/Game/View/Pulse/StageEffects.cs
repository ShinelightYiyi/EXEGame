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
            public int Handle;
            public float Age,Life;
            public Vector2 Start,End;
            public Color Tone;
        }
        readonly List<Particle> particles=new(64);
        public void Receive(Notice e)
        {
            var source=match.Units[e.Source];
            bool right=source.Side!=side;
            Vector2 at=Floor(e.Cell,right,19);
            int handle=0;
            Color c=e.Hit!=null?Of(e.Hit.Kind):Snow;
            Vector2 end=at;
            float life=.24f;
            switch(e.Kind)
            {
                case PulseEvent.Strike:
                    if(e.Hit==null||!e.Hit.Attack)return;
                    at=Floor(e.Hit.Cast.Origin,right,19);life=.21f;
                    for(int k=0;k<16;k++)if(Board.Has(e.Mask,k))
                        attackHeat[(right?0:16)+k]=match.Tick;
                    break;
                case PulseEvent.Dash:
                case PulseEvent.Step:
                    end=Floor(e.Value,right,-9); at=Floor(e.Cell,right,-9);
                    life=e.Kind==PulseEvent.Dash?.23f:.12f;c=right?Rose:Ice;
                    break;
                case PulseEvent.Shield:case PulseEvent.Charge:
                    c=Ice;life=.33f;break;
                case PulseEvent.Damage:
                    life=.49f;
                    if(e.Value<0)c=Ice;
                    if(Abs(e.Value)>=12)
                    {
                        float impact=Clamp(.48f+Abs(e.Value)*.02f,.5f,1.1f);
                        punch=motion.Play(MotionIds.Critical,0,impact);
                        lens.Contact(Home(e.Cell,right),c,impact);
                    }
                    break;
                case PulseEvent.Drop:
                    c=right?Crimson:Ice;
                    life=.56f;punch=motion.Play(MotionIds.Critical);
                    lens.Contact(Home(e.Cell,right),c,1);break;
                case PulseEvent.Point:
                    if(right)return;
                    handle=motion.Play(MotionIds.Point);
                    life=motion.Duration(MotionIds.Point);end=new Vector2(99+52*(source.Sp-1),777);c=Ice;
                    break;
                case PulseEvent.Perfect:
                    c=Ice; handle=motion.Play(MotionIds.Parry); life=Max(.38f,motion.Duration(MotionIds.Parry));
                    punch=motion.Play(MotionIds.Critical,0,.78f);lens.Contact(Home(e.Cell,right),Ice,1.12f);
                    break;
                case PulseEvent.Link:case PulseEvent.Dodge:case PulseEvent.Block:case PulseEvent.Miss:
                    c=e.Kind==PulseEvent.Block||e.Kind==PulseEvent.Miss?Fog:Ice;life=.38f;break;
                default:return;
            }
            if(particles.Count>=96)particles.RemoveAt(0);
            particles.Add(new Particle{Start=at,End=end,Event=e,Life=Max(.01f,life),Handle=handle,Tone=c});
        }

        void DrawEffects(float dt)
        {
            for(int i=particles.Count-1;i>=0;i--)
            {
                var v=particles[i];
                float z=Clamp01(v.Age/v.Life);
                var e=v.Event;
                float alpha=1-z*z;
                Color color=Alpha(v.Tone,alpha);
                var center=v.Start;
                switch(e.Kind)
                {
                    case PulseEvent.Point:
                        var point=motion.Sample(v.Handle);
                        var loc=Reduced?v.End:Vector2.Lerp(center,v.End,point.Progress)+Vector2.up*point.Y;
                        p.Disc(loc,12*point.Scale,Alpha(Ice,.19f));
                        p.Diamond(loc,7*point.Scale,Ice);
                        p.Diamond(loc,3,Snow);break;
                    case PulseEvent.Dash:
                    case PulseEvent.Step:
                        if(!Reduced)
                        {
                            Vector2 delta=v.End-center;
                            Vector2 mid=Vector2.Lerp(center,v.End,1-Pow(1-z,3));
                            for(int m=-1;m<=1;m++)
                            {
                                var off=Vector2.Perpendicular(delta.normalized)*(m*6);
                                p.Line(center+delta*(z*.75f)+off,mid+off,2,Alpha(color,.55f*alpha));
                            }
                            p.Ellipse(center,24+z*20,7+z*3,Alpha(color,.12f*alpha));
                        }
                        break;
                    case PulseEvent.Strike:StrikePath(e,center,z,color);break;
                    case PulseEvent.Perfect:
                        var guard=motion.Sample(v.Handle);
                        if(guard.Alpha>0)
                        {
                            p.Ring(center,guard.Scale*54,3,Alpha(Ice,guard.Alpha));
                            p.Ring(center,guard.Scale*59,1,Alpha(Snow,guard.Alpha));
                            if(!Reduced)Burst(center,v.Tone,z,15,94);
                        }
                        Caption(center,"完美格挡",z,Ice);break;
                    case PulseEvent.Damage:
                    case PulseEvent.Drop:
                        bool down=e.Kind==PulseEvent.Drop;
                        if(!Reduced)Burst(center,v.Tone,down?z:Min(1,z*1.7f),down?21:9,down?132:60);
                        if(down)
                        {
                            p.Ring(center,20+80*(1-Pow(1-z,3)),3*(1-z),Alpha(color,.8f*(1-z)));
                        }
                        else
                        {
                            int d=e.Tick%2==0?1:-1;
                            var pt=center+new Vector2(d*(28+z*23),-47-(Reduced?0:Sin(z*2.25f)*41));
                            string text=e.Value<0?"盾 "+(-e.Value):e.Value.ToString();
                            float k=Reduced?1:1+.33f*Sin(Min(1,z*4)*PI);
                            int size=RoundToInt((e.Value>=16?31:24)*k);
                            p.Text(text,pt.x+2,pt.y+2,size,Alpha(Void,alpha),TextAnchor.MiddleCenter,true);
                            p.Text(text,pt.x,pt.y,size,color,TextAnchor.MiddleCenter,true);
                        }
                        break;
                    case PulseEvent.Shield:
                    case PulseEvent.Charge:
                        if(e.Kind==PulseEvent.Shield)Caption(center,"护盾 +"+e.Value,z,Ice);
                        p.Arc(center,40+18*z,3,PI*(1+z),PI*(2+z),color);break;
                    default:
                        Caption(center,e.Kind switch{PulseEvent.Link=>"变招 +1 段",PulseEvent.Dodge=>"精准闪避",
                            PulseEvent.Miss=>"落空",_=>"格挡"},z,v.Tone);break;
                }
                v.Age+=dt;
                if(v.Age>=v.Life)particles.RemoveAt(i);else particles[i]=v;
            }
        }
        void Caption(Vector2 at,string caption,float phase,Color color)
        {
            float y=at.y-59-(Reduced?0:phase*27);
            float opacity=Clamp01((1-phase)*4);
            p.Rect(at.x-59,y-15,118,30,Alpha(Void,.9f*opacity));
            p.Text(caption,at.x,y,18,Alpha(color,opacity),TextAnchor.MiddleCenter,true);
        }
        void Burst(Vector2 center,Color c,float z,int count,float radius)
        {
            if(z>=1)return;
            for(int j=0;j<count;j++)
            {
                Vector2 dir=Polar(j*2.4f,1);Vector2 ortho=Vector2.Perpendicular(dir);
                var end=center+dir*((.47f+Hash(j+3)*.53f)*radius*(1-Pow(1-z,3)))+Vector2.up*(z*z*22);
                float size=(1-z)*(j%3==0?3:1.7f);
                p.Tri(end+ortho*size,end-ortho*size,end-dir*(size*6),Alpha(j%3==0?Snow:c,1-z*z));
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
        void StrikePath(Notice e,Vector2 at,float z,Color color)
        {
            bool right=match.Units[e.Source].Side!=side;
            var h=e.Hit;
            float power=Clamp01(1-z);
            float width=(Reduced?2:1+power*(h.Kind==AttackKind.Red?9:5));
            int rowsSeen=0;
            for(int c=0;c<16;c++)if(Board.Has(e.Mask,c))
            {
                var to=Floor(c,!right,17);
                if(h.Beat.cue==Cue.Thunder||h.Beat.cue==Cue.Ember)
                {
                    Vector2 from=to+new Vector2(14,-150*power);
                    p.Line(to,from,width+8,Alpha(color,.23f*power));
                    p.Line(to,from,width,color);
                    p.Ellipse(to+Vector2.up*23,49*power,14*power,Alpha(color,.5f*power));
                    continue;
                }
                int row=Board.Y(c);if((rowsSeen&(1<<row))!=0)continue;
                rowsSeen|=1<<row;
                float sign=right?-1:1;
                Vector2 end=to+Vector2.right*(sign*61);
                if(h.Beat.cue==Cue.Slash)
                {
                    float arc=30*power*(h.Cast.Id%2==0?-1:1);
                    Vector2 last=at+new Vector2(0,arc);
                    for(int j=1;j<=18;j++)
                    {
                        float k=j/18f;
                        Vector2 next=Vector2.Lerp(at,end,k)+Vector2.up*(arc*(1-3*k+2*k*k)-Sin(k*PI)*arc);
                        p.Line(last,next,(1+Sin(k*PI)*2)*width,Alpha(color,.44f*power));
                        p.Line(last,next,Max(1,width*Sin(k*PI)),color);last=next;
                    }
                }
                else
                {
                    p.Line(at,end,width*3,Alpha(color,.13f*power));
                    p.Line(at,end,width,color);
                    p.Line(at,end,width*.36f,Alpha(Snow,power));
                }
            }
        }
    }
}
