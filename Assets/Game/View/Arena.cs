using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Board;
using static UnityEngine.TextAnchor;

namespace Neon
{
    // Drawing in the same design space as the HUD keeps the camera independent of resolution.
    public sealed partial class Arena
    {
        readonly Ink p;
        public Arena(Ink ink){p=ink;}
        public void Ground(float time,bool title)
        {
            p.Rect(0,0,1600,900,Paper);
            Color fine=Rgb(0xdfe6e3,.72f);
            for(int x=0;x<1600;x+=40)p.Rect(x,0,1,900,fine);
            for(int y=10;y<900;y+=40)p.Rect(0,y,1600,1,fine);
            for(int k=0;k<9;k++)
            {
                Vector2 last=default;
                for(int x=0;x<=1600;x+=20)
                {
                    float y=(title?422:442)+Sin(x*.004f+time*.23f+k*.072f)*168+Cos(x*.0072f-k*.05f-time*.11f)*130+k*13;
                    Vector2 n=new(x,y);
                    if(x>0)p.Line(last,n,.9f,Rgb(0x719b9d,title?.25f:.155f));
                    last=n;
                }
            }
            for(int i=0;i<44;i++)
            {
                float x=(1237*i+time*(4+i%9))%1600,y=(i*283)%900;
                p.Rect(x,y,2+i%3,2+i%3,Alpha(Teal,.32f));
            }
            for(int i=0;i<4;i++)
            {
                float x=i%2==0?42:1558,y=i<2?38:862;
                p.Rect(x-8,y,17,1.5f,Navy);p.Rect(x,y-8,1.5f,17,Navy);
            }
        }
        public void Draw(Battle b,float t,BattleLens lens,int pointed=-1)
        {
            Skyline(b,lens,t);
            Foundation(lens,170,false);
            Foundation(lens,830,true);
            p.Plane(lens);
            for(int side=0;side<=1;side++)
            {
                int x0=side==0?170:830;
                p.Rect(x0,203,600,432,side==0?Rgb(0x849da4):Rgb(0xad9994));
                for(int i=0;i<16;i++)Tile(b,side==1,i,t);
                p.Box(x0-2,201,604,436,2.6f,Navy);
                for(int i=0;i<=4;i++)
                {
                    p.Rect(x0+i*150-1,195,2,8,Navy);p.Rect(x0+i*150-1,635,2,8,Navy);
                    p.Rect(x0-8,202+i*108,8,2,Navy);p.Rect(x0+600,202+i*108,8,2,Navy);
                }
                for(int i=0;i<4;i++)
                {
                    float x=side==0?141:1459,y=257+i*108;
                    p.Rect(x-19,y-14,38,28,Alpha(Paper,.82f));
                    p.Text((i+1).ToString("00"),x,y,16,Navy,MiddleCenter,true);
                }
            }
            p.Gradient(776,204,48,432,Rgb(0x829aa6,.47f),Rgb(0x4c6374,.07f));
            for(int i=0;i<39;i++)p.Rect(798,208+i*11,4,i%5==0?7:2,Alpha(Navy,.42f));
            for(int i=0;i<4;i++)
            {
                int y=257+i*108;
                bool live=i==Y(b.Player);
                for(int j=0;j<2;j++)
                {
                    var v=new Vector2(800+j*13,y);
                    var ink=live?Teal:Alpha(Navy,.29f);
                    p.Line(v+new Vector2(-10,-10),v,4,ink);
                    p.Line(v+new Vector2(-10,10),v,4,ink);
                }
            }
            if(pointed>=0&&pointed!=b.Player)
            {
                var center=Pos(pointed,false);
                p.Box(center.x-66,center.y-46,132,92,2.3f,Alpha(Teal,.76f));
            }
            // Distant units are always behind a closer row, even after enemies exchange positions.
            for(int row=0;row<4;row++)
                foreach(var e in b.Foes)if(e.Alive&&Y(e.Cell)==row)EnemyBody(b,e,t);
            Pilot(b,t);
            p.Height(24);
        }
        void Tile(Battle b,bool enemy,int i,float t)
        {
            var center=Pos(i,enemy);float x=center.x-75,y=center.y-54;
            p.Rect(x+2,y+2,146,104,enemy?Rgb(0xd5c5bf):Rgb(0xb4c9cd));
            p.Gradient(x+2,y+2,146,100,enemy?Rgb(0xfaf5f0):Rgb(0xeaf5f5),Rgb(0xffffff));
            p.Rect(x+4,y+3,142,2,Color.white);
            Color steel=Alpha(Soft,.16f);
            p.Line(center-new Vector2(7,0),center+new Vector2(7,0),1.5f,steel);
            p.Line(center-new Vector2(0,7),center+new Vector2(0,7),1.5f,steel);
            p.Rect(x+116,y+9,22,2,steel);
            p.Rect(x+137,y+9,2,9,steel);
            if(Y(i)==Y(b.Player))p.Rect(x+2,y+2,146,100,Alpha(Mint,enemy?.13f:.22f));
            if(!enemy&&X(i)>=2)
            {
                p.Rect(x+9,y+93,21,4,Alpha(Teal,.73f));
                p.Rect(x+33,y+93,6,4,Alpha(Teal,.73f));
            }
            if(enemy&&Y(i)==Y(b.Player))
                for(int k=0;k<5;k++)p.Rect(x+6+k*30,center.y,16,1.3f,Alpha(Teal,.38f));
            if((enemy?b.Broken[i]:b.HostileFloor[i])>0)
            {
                p.Rect(x+2,y+2,146,104,Rgb(0x738794));
                p.Gradient(x+6,y+15,138,87,Rgb(0xaebfc6),Rgb(0xdee1de));
                for(int h=0;h<11;h++)p.Line(new(x+5+h*13,y+101),new(x+12+h*13,y+92),2,Soft);
                p.Line(center-new Vector2(12,12),center+new Vector2(12,12),3,Soft);
                p.Line(center-new Vector2(12,-12),center+new Vector2(12,-12),3,Soft);
            }
            if(!enemy&&i==b.Player)
            {
                p.Rect(x+3,y+3,144,102,Alpha(Mint,.18f));p.Box(x+2,y+2,146,104,2,Teal);
                for(int k=0;k<4;k++)
                {
                    float dx=(k&1)==0?1:-1,dy=k<2?1:-1;
                    Vector2 j=center-new Vector2(71*dx,50*dy);
                    p.Line(j,j+Vector2.right*(dx*17),5,Teal);p.Line(j,j+Vector2.up*(dy*17),5,Teal);
                }
            }
            if(enemy)
            {
                for(int slot=0;slot<2;slot++)
                {
                    var data=b.Hand[slot]?.Data;
                    if(data==null||data.beats.Count==0)continue;
                    var beat=data.beats[0];
                    if(beat==null||beat.aim!=Aim.Mask&&beat.aim!=Aim.Cross||!Has(b.Area(beat),i))continue;
                    p.Diamond(new Vector2(x+12+slot*16,y+13),6,slot==0?Teal:Rgb(0x8360c9));
                }
            }
            else
            {
                int n=0;float left=99,progress=0;
                foreach(var e in b.Foes)
                {
                    if(!Has(e.Mask,i))continue;
                    n++;
                    if(e.Left<left){left=e.Left;progress=e.Charge;}
                }
                if(n>0)
                {
                    bool perfect=left<=b.Tuning.perfect;
                    Color c=perfect?Rgb(0xff5b24):Red;
                    p.Rect(x+2,y+2,146,104,Alpha(c,.13f+progress*.24f));p.Box(x+3,y+3,144,102,perfect?5:2,c);
                    for(int j=0;j<9;j++)p.Line(new(x+10+j*15,y+89),new(x+23+j*15,y+72),2,Alpha(c,.48f));
                    p.Rect(x+9,y+95,132,5,Alpha(c,.25f));
                    p.Rect(x+9,y+95,132*progress,5,c);
                    p.Text(n>1?"!!":"!",x+18,y+22,23,Red,MiddleCenter,true);
                    if(perfect)p.Diamond(new Vector2(x+131,y+18),8,Navy);
                }
            }
            p.Rect(x-3,y-3,6,6,Navy);
        }

        void Pilot(Battle b,float t)
        {
            float slide=b.Slide<=0?1:b.Tuning.ease.Evaluate(1-b.Slide/b.SlideDuration);
            var end=Pos(b.Player,false);var origin=Pos(b.Previous,false);
            Vector2 pos=Vector2.LerpUnclamped(origin,end,slide);
            var dir=(end-origin).normalized;
            bool dash=b.Pose==Motion.Dash;
            float lift=25+Sin(t*4)*2;
            p.Height();Shadow(pos,dash?41:33,lift);
            p.Height(lift);
            if(b.Slide>0)
            {
                for(int i=4;i>0;i--)
                {
                    var c=Vector2.Lerp(origin,pos,1-i*.19f);
                    p.Diamond(c,(dash?30:21)-i*3,Alpha(Teal,.38f*(1-slide)));
                }
            }
            float pulse=Sin(b.PoseTime*PI),swing=0;
            if(b.Pose>=Motion.Slash1&&b.Pose<=Motion.Slash3)
            {
                bool finisher=b.Pose==Motion.Slash3;
                float contact=Max(.01f,b.Tuning.windup*(finisher?1.22f:1));
                float k=Clamp01(b.ActionAge/contact);
                float recover=Clamp01((b.ActionAge-contact)/Max(.05f,b.ActionLength-contact));
                float lead=Sin(k*PI);
                float cut=SmoothStep(0,1,InverseLerp(.5f,1,k));
                float settle=1-SmoothStep(0,1,recover);
                swing=(-lead*1.45f+cut*2.48f*settle)*(b.Pose==Motion.Slash2?-1:1);
                pos.x+=-lead*7+cut*(finisher?24:15)*settle;
                if(k<.84f)p.Arc(pos,45,2,-1.25f,-1.25f+1.9f*k,finisher?Amber:Teal);
            }
            pos.x-=b.Pose==Motion.Fire?pulse*8:0;
            pos+=dir*(dash?pulse*6:0);
            p.Actor(pos,lift);
            Color main=b.PlayerFlash>0?Red:Navy;
            if(b.Shield>0){p.Ring(pos,37,3,Teal);p.Arc(pos,41,2,t*2,t*2+2.5f,Teal);}
            if(b.Invincible>0)p.Ring(pos,34+Sin(t*23)*3,2,Amber);
            if(b.SummonLeft>0)
            {
                var orb=pos+Polar(t*3,45);p.Diamond(orb,10,Navy);p.Diamond(orb,6,Mint);
            }
            Avatar(pos,1.13f,t,main,b.Ready,swing,dash?pulse:0);
        }

        public void Avatar(Vector2 v,float scale,float t,Color main,bool charged,float angle,float squash)
        {
            Vector2 P(float x,float y)=>v+new Vector2(x*(1+.38f*squash),y*(1-.31f*squash))*scale;
            Color lit=charged?Amber:Mint;
            p.Tri(P(-5,5),P(-52,14+5*Sin(t*8)),P(-28,-2),Teal);
            p.Tri(P(-3,2),P(-60,-10+4*Sin(t*7)),P(-14,-12),lit);
            p.Quad(P(0,-30),P(29,0),P(0,30),P(-29,0),main);
            p.Quad(P(0,-22),P(21,0),P(0,22),P(-21,0),Paper);
            p.Quad(P(0,-15),P(15,0),P(0,15),P(-15,0),main);
            p.Disc(P(5,0),4.8f*scale,lit);
            p.Line(P(15,-9),P(23,-1),2*scale,lit);
            Vector2 blade=v+Polar(angle-.85f,34*scale);
            p.Line(v+Polar(angle-.5f,31*scale),blade,3.4f*scale,main);
            p.Tri(blade,blade+Polar(angle-.7f,29*scale),blade+Polar(angle+.8f,6*scale),Teal);
            p.Line(blade,blade+Polar(angle-.7f,26*scale),1.7f*scale,lit);
        }
        void EnemyBody(Battle b,Enemy e,float t)
        {
            var v=Vector2.Lerp(Pos(e.Cell,true),Pos(e.Previous,true),Pow(Clamp01(e.Move/.145f),2));
            v.x+=b.Tuning.knockback*Clamp01(e.Flash/Max(.01f,b.Tuning.flash))-e.Fire*29;
            float lift=(e.Kind==3?32:23)+Sin(t*3+e.Kind)*3;
            p.Height();Shadow(v,e.Kind==3?44:30,lift);
            p.Actor(v,lift);
            var dark=e.Flash>0?Red:Navy;var hot=e.Stun>0?Soft:e.Charge>.8f?Amber:Red;
            float a=t*(e.Enraged?2f:.8f);
            if(e.Mask!=0)p.Arc(v,36,3,-PI/2,e.Charge*PI*2-PI/2,hot);
            switch(e.Kind)
            {
                case 0:
                    p.Disc(v,25,dark);p.Disc(v,18,Paper);p.Disc(v,13,dark);
                    for(int i=0;i<3;i++)
                    {
                        float r=i*2*PI/3+a;
                        p.Tri(v+Polar(r-.3f,22),v+Polar(r+.3f,22),v+Polar(r+.1f,35),dark);
                    }
                    break;
                case 1:
                    p.Rect(v.x-24,v.y-22,48,44,dark);p.Rect(v.x-18,v.y-16,36,32,Paper);
                    p.Rect(v.x-14,v.y-12,28,24,dark);p.Rect(v.x-41,v.y-6,21,12,dark);
                    for(int k=0;k<3;k++)p.Rect(v.x+27,v.y-17+k*13,7,9,hot);
                    break;
                case 2:
                    for(int k=-1;k<=1;k+=2)
                    {
                        var basePos=v+new Vector2(24,k*22);
                        p.Tri(v+new Vector2(-35,0),basePos,v+new Vector2(10,k*3),dark);
                        p.Line(basePos,v+new Vector2(-15,k*(29+e.Charge*9)),4,hot);
                    }
                    p.Diamond(v,16,dark);break;
                default:
                    p.Arc(v,49,2,a,a+2.4f,Red);
                    p.Arc(v,49,2,a+PI,a+PI+2.4f,Red);
                    for(int k=0;k<6;k++)
                    {
                        float r=k*PI/3-a;
                        p.Tri(v+Polar(r-.3f,25),v+Polar(r+.3f,25),v+Polar(r,43+4*Sin(5*t)),dark);
                        p.Diamond(v+Polar(r,34),3,hot);
                    }
                    p.Disc(v,26,dark);p.Ring(v,20,2,hot);p.Diamond(v,15,Paper);p.Diamond(v,11,dark);
                    break;
            }
            p.Disc(v+Vector2.left*4,6,hot);
            p.Disc(v+Vector2.left*5,2.5f,Paper);
            float hpY=v.y+(e.Kind==3?52:40);
            p.Rect(v.x-37,hpY-2,74,9,Navy);
            p.Rect(v.x-35,hpY,70f*e.Hp/e.MaxHp,5,hot);
            if(e.Mark>0)p.Diamond(v+new Vector2(43,-13),7,Amber);
            if(e.Burn>0)p.Diamond(v+new Vector2(43,6),7,Red);
            if(e.Stun>0)p.Text("×",v.x+46,v.y-15,27,Teal,MiddleCenter,true);
        }
    }
}
