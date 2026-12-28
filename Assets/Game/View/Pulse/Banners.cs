using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        // Two travelling edges close over the aisle between the platforms.
        // All distances are in the design plane, independent of world shake.
        void Wing(int sign,float radius,float arrival,float glow,Color c)
        {
            float x=800+sign*(radius+(1-arrival)*218);
            float tail=x+sign*(310+114*arrival);
            var edge=new Vector2(x,401);
            Vector2 far=new(tail,401);
            p.Line(edge,far,1.6f,Alpha(c,.52f));
            p.Line(edge,new Vector2(x+sign*(93+125*glow),401),3,c);
            for(int j=0;j<5;j++)
            {
                float i=sign*(j*13+24);
                p.Line(new(tail-i,395),new(tail-i-5*sign,407),3,Alpha(c,(j+1)*.16f));
            }
            p.Diamond(edge,8+3*glow,c);
            p.Diamond(edge,4,Void);
            p.Diamond(edge,2,Snow);
            if(glow<=0)return;
            p.Line(edge+Vector2.up*(14*glow),edge-Vector2.up*(14*glow),1.2f,Alpha(Snow,.7f*glow));
            p.Disc(edge,18*glow,Alpha(c,.13f*glow));
        }
        void Ribbon(float k,Color left,Color right)
        {
            float half=32+36*k;
            p.Rect(-520,401-half,2640,half*2,Alpha(Void,.9f));
            for(int sign=-1;sign<=1;sign+=2)
            {
                float mid=800+sign*half*.45f,y=401+half*sign;
                float width=k*365+34;
                Color tone=sign<0?left:right;
                p.Quad(new(mid-width,y),new(mid+width,y),new(mid+width-18,y+4*sign),
                    new(mid-width-18,y+4*sign),tone);
                p.Line(new(mid-width-19,y),new(mid-width-35,y),2,tone);
                p.Line(new(mid+width+3,y),new(mid+width+19,y),2,tone);
            }
        }
        void Opening()
        {
            var o=motion.Sample(field.Ready);
            bool timed=d.Countdown>0||d.Paused;
            float k=Reduced?1:1-Pow(1-Clamp01(o.Progress*1.8f),3);
            float exit=Reduced||timed?0:SmoothStep(0,1,(o.Progress-.77f)/.23f);
            float alpha=timed?1:o.Alpha*(1-exit);
            var middle=new Vector2(800,401);
            p.Group(middle,new(o.X,o.Y),o.Scale,alpha);
            Ribbon(k,Ice,Crimson);
            float pulse=Reduced?0:o.Glow;
            if(timed)
            {
                float q=1-((Max(1,d.Countdown)-1)%Fight.Hz)/(float)Fight.Hz;
                pulse=Reduced?0:1-q;
                p.Ring(middle,47,2,Rule);
                if(!Reduced)p.Arc(middle,47,3,-PI*.5f,PI*(q*2-.5f),Ice);
                if(!d.Paused)
                {
                    Label(((d.Countdown+119)/120).ToString(),800,398,RoundToInt(49+8*pulse),Snow,C,true);
                    Label(d.Rehearsing?"回到第 "+d.PracticeStart+" 刻":d.Mode==Mode.Local?"玩家 1":"我方",512,380,20,Ice,C,true);
                    Label(d.Rehearsing?"准备接手":d.Mode==Mode.Local?"玩家 2":d.Mode==Mode.Cpu?"训练机":"对方",1088,380,20,d.Rehearsing?Snow:Rose,C,true);
                }
                else Label("重连",800,399,23,Snow,C,true);
            }
            else
            {
                string caption=d.Mode==Mode.Journey?d.Trip.Zone:d.Mode==Mode.Reading?"混合判读":d.Mode==Mode.Drill?"防守训练":d.Mode==Mode.Offence?OffenceName():"交战";
                string note=d.Mode==Mode.Journey?(d.Trip.Danger?"危险路线":"常规路线")+"     /     0"+(d.Sector+1):
                    d.Mode==Mode.Reading?"白圈红弧要挡    /    白刃移位":d.Mode==Mode.Offence?"进攻训练    /    0"+(1+d.Offence.Index):d.Mode==Mode.Drill?"练习    0"+(d.Lesson+1):"准备就绪";
                Label(caption,800,388,42,Snow,C,true);
                Label(note,800,435,16,d.Trip!=null&&d.Trip.Danger?Rose:Ice,C,true);
            }
            Wing(-1,timed?99:157,k,pulse,Ice);Wing(1,timed?99:157,k,pulse,Crimson);
            p.EndGroup();
        }
        void Closing()
        {
            var o=motion.Sample(field.Result);
            int final=d.Fight.Winner;
            bool win=final==d.Side, tie=final==2;
            Color tint=win?Ice:tie?Fog:Crimson;
            Vector2 source=field.FinishPoint;
            float k=o.Progress;
            int count=field.Effects.Fragments(field.Style.Fragments(26,Reduced));
            for(int i=0;i<count;i++)
            {
                var to=new Vector2(800+(i%2==0?-1:1)*(147+(i/2)*14),401);
                float bend=Hash(i+7);
                Vector2 away=Polar(i*2.4f,52+135*Hash(i+15));
                Vector2 travel=Vector2.Lerp(source+away,to,k)+Vector2.up*(Sin(k*PI)*(bend-.64f)*223);
                float scale=(2+bend*7)*(1-k);
                var drift=(to-travel).normalized*(scale*field.Style.fragmentLength);
                var side=Vector2.Perpendicular(drift)*.51f;
                p.Tri(travel+drift,travel+side,travel-side,Alpha(i%4==0?Snow:tint,o.Trail));
                p.Line(travel,travel-drift*3.1f,1.6f,Alpha(tint,.52f*o.Trail));
            }
            if(o.Alpha<=0)return;
            p.FadeLabels(1-o.Alpha*.86f);
            p.Group(new(800,401),new(o.X,o.Y),o.Scale,o.Alpha);
            Ribbon(k,tint,tint);
            Wing(-1,163,k,o.Trail,tint);Wing(1,163,k,o.Trail,tint);
            string title=tie?"平局":d.PlayingDuel?(d.Mode==Mode.Local?"P"+(final+1)+" 胜出":win?"本局胜利":"本局失利"):
                win?(d.Sector==3?"远征完成":"区域肃清"):"信号中断";
            string note=d.PlayingDuel?"第 "+d.Round+" 局     /     "+d.ScoreA+"   —   "+d.ScoreB:
                win?"完美挡  "+d.Player.Stats.Perfect+"     /     失血  "+d.Player.Stats.Lost:"即将回看最后一击";
            Label(title,800,387,44,win?Snow:tint,C,true);
            Label(note,800,435,17,win?Ice:Fog,C,true);
            p.EndGroup();
        }
    }
}
