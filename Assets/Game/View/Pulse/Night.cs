using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;

namespace Neon.Pulse
{
    public static class Pigment
    {
        public static readonly Color Void=Rgb(0x080d17),Deep=Rgb(0x101927), Deck=Rgb(0x1b293a),
            Rule=Rgb(0x42516a), Dust=Rgb(0x94a7bd), Fog=Rgb(0xc1cddd), Snow=Rgb(0xf4f8ff),
            Ice=Rgb(0x68c3ff), Blue=Rgb(0x317afa), Crimson=Rgb(0xff4658), Rose=Rgb(0xff8790);
        public static Color Of(AttackKind k)=>k switch
        {
            AttackKind.Red=>Crimson, AttackKind.Blue=>Ice, AttackKind.Grey=>Dust, _=>Snow
        };
        public static string Type(AttackKind k)=>k switch
        {
            AttackKind.Red=>"红弧  /  可挡",AttackKind.White=>"白刃  /  移位",AttackKind.Blue=>"增益",
            AttackKind.Basic=>"白圈  /  可挡",_=>"地形"
        };
        public static float Hash(int index)
        {
            uint n=unchecked((uint)(index*34913+631));
            n^=n>>16;n*=0x7feb352du;n^=n>>15;n*=0x846ca68bu;n^=n>>16;
            return (n&0xffff)/65535f;
        }
    }

    // Six parallax layers. Geometry is stable per sector; no simulation RNG.
    public sealed class Night
    {
        readonly Ink p;
        public Night(Ink ink){p=ink;}

        public void Draw(float t,int zone,Vector2 horizontal,bool cover=false)
        {
            Color near=Pigment.Void;
            Color haze=Rgb(zone switch{1=>0x685466,2=>0x4e5677,3=>0x7b414e,_=>0x405e83});
            float center=cover?520:316;
            p.Rect(-900,-600,3400,2200,near);
            p.Gradient(-900,-4,3400,center+4,near,haze);
            p.Gradient(-900,center,3400,580,haze,near);
            Vector2 moon=new(cover?1132:1084+124*zone,center-(cover?136:100));
            moon+=horizontal*.24f;
            int k=zone*113;
            for(int i=0;i<120;i++)
            {
                var point=new Vector2(Pigment.Hash(i+18)*1630,Pigment.Hash(3*i+410)*center)+horizontal*.3f;
                float size=i%18==0?2.2f:1.15f;
                p.Diamond(point,size,Alpha(Pigment.Snow,.3f+Sin(i*134+t*1.6f)*.17f));
            }
            if(!cover)
            {
                for(int i=0;i<6;i++)p.Disc(moon,65+i*14,Alpha(Pigment.Snow,.023f));
                p.Disc(moon,56,Rgb(0xc7d8ed));
                p.Disc(moon+new Vector2(10,-4),53,Color.Lerp(haze,near,.42f));
                p.Ring(moon,64,1,Alpha(Pigment.Snow,.24f));
            }
            for(int i=0;i<24;i++)
            {
                float x=Repeat(Pigment.Hash(111+i)*2100+t*(1+i%4)*2,2100)-410;
                float y=center*(.38f+Pigment.Hash(230+i)*.6f);
                float w=120+Pigment.Hash(71+i)*300;
                var c=Alpha(Pigment.Snow,.027f+i%3*.009f);
                p.Quad(new(x,y),new(x+w*.71f,y-6),new(x+w,y-3),new(x+w*.41f,y+1),c);
            }
            for(int layer=0;layer<3;layer++)
            {
                int stride=31+layer*20;
                Color tone=Color.Lerp(haze,near,.35f+.23f*layer);
                float horizon=center+60+layer*82;
                for(int j=-4;j<1600/stride+5;j++)
                {
                    int h=j+21+layer*393+k;
                    float x=stride*j+horizontal.x*(.45f+layer*.5f);
                    float y=horizon-Pigment.Hash(11*h)*(108+layer*54)+horizontal.y*.8f;
                    float w=stride*(.42f+Pigment.Hash(7*h)*.65f);
                    p.Rect(x,y,w,935-y,tone);
                    p.Rect(x+w*.74f,y,w*.26f,935-y,Alpha(near,.32f));
                    p.Rect(x+1,y+1,w*.6f,1,Alpha(Pigment.Fog,.23f));
                    if(h%3==1)p.Rect(x+w*.22f,y-12,w*.35f,12,tone);
                    if(h%5==0)
                    {
                        p.Rect(x+w*.5f,y-35,1.5f,35,tone);
                        p.Diamond(new(x+w*.5f,y-36),2,Alpha(Pigment.Rose,.55f+.43f*Sin(t*3+h)));
                    }
                    for(int m=0;m<6;m++)
                    {
                        float wx=x+w*(.08f+m%3*.2f),wy=y+9+13*(m/3)+Pigment.Hash(h*m+4)*34;
                        p.Rect(wx,wy,3+layer,2,Alpha(m==3?Pigment.Rose:Pigment.Ice,Pigment.Hash(h*13+m)*.38f));
                    }
                }
                if(layer==0)p.Gradient(-900,center,3400,140,Alpha(haze,0),haze);
            }
            for(int side=-1;side<=1;side+=2)
            {
                float x=800+side*(cover?738:765)+horizontal.x*1.5f;
                float y=center+100+horizontal.y;
                Color steel=Rgb(0x101928);
                for(int i=0;i<4;i++)
                {
                    var a=new Vector2(x+side*(i*4+3),y-132+i*15);
                    var b=new Vector2(x-side*300,y+204+i*18);
                    p.Line(a,b,1.5f,steel);
                }
                p.Rect(x-4,y-184,8,700,steel);
                p.Rect(x-14,y-110,28,600,steel);
                p.Rect(x-18,y-57,36,7,Pigment.Rule);
                p.Rect(x-2,y-186,4,4,Pigment.Crimson);
                p.Rect(x-8,y-82,16,2,Pigment.Ice);
            }
            p.Gradient(-900,cover?480:470,3400,340,Alpha(near,0),near);
            p.Rect(-900,cover?820:810,3400,800,near);
        }
    }
}
