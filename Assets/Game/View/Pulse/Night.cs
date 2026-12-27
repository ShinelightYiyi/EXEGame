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

    // The top strip and the two outer edges remain visible behind the board.
    // Landmarks sit there. All scenery uses the same vector batch as the field.
    public sealed class Night
    {
        readonly Ink p;
        public Night(Ink ink){p=ink;}

        readonly struct Palette
        {
            public readonly Color Sky,Haze,Light,Far,Mid,Near;
            public Palette(int sky,int haze,int light)
            {
                Sky=Rgb(sky);Haze=Rgb(haze);Light=Rgb(light);
                Far=Color.Lerp(Haze,Pigment.Void,.28f);
                Mid=Color.Lerp(Haze,Pigment.Void,.60f);
                Near=Color.Lerp(Haze,Pigment.Void,.83f);
            }
        }

        public void Draw(float t,int zone,Vector2 horizontal,bool cover=false)
        {
            var c=zone switch
            {
                1=>new Palette(0x443954,0xa36e6a,0xffc080),
                2=>new Palette(0x243352,0x40657b,0x79bbbc),
                3=>new Palette(0x482538,0x984653,0xffac78),
                _=>new Palette(0x24385b,0x557a9c,0xb4d3e6)
            };
            float h=cover?515:270;
            var far=horizontal*.13f;
            var mid=horizontal*.38f;
            var front=horizontal*.82f;
            // Time and camera motion belong to the caller. A zero clock and
            // zero horizon therefore freeze every layer, including the train.
            p.Rect(-900,-600,3400,2200,Pigment.Void);
            p.Gradient(-900,-4,3400,h*.65f+4,Pigment.Void,c.Sky);
            p.Gradient(-900,h*.65f,3400,h*.35f,c.Sky,c.Haze);
            p.Gradient(-900,h,3400,398,c.Haze,c.Near);
            for(int i=0;i<(cover?40:15);i++)
            {
                float x=Pigment.Hash(i+52)*1620;
                float y=Pigment.Hash(i+147)*h*.75f;
                p.Rect(x+far.x,y+far.y,1.5f,1.5f,Alpha(Pigment.Snow,.25f));
            }
            if(zone==2)
            {
                // A broad reflection through the high-rise haze. Keep the
                // central duel lanes free of bright accents or moving lights.
                p.Quad(new(-160,h-41),new(507,h-151),new(766,h-156),new(-160,h+22),Alpha(c.Light,.064f));
                p.Quad(new(1144,h-143),new(1587,h-42),new(1720,h+41),new(1326,h-58),Alpha(c.Light,.043f));
            }
            if(!cover&&zone!=2)Orb(new Vector2(1454,h-59)+far,zone,c);
            Clouds(t,h,far,c);
            if(zone==3)
            {
                Ridge(h-15,far,91,c.Far,72);
                Ridge(h+45,mid,22,c.Mid,101);
            }
            else
            {
                Blocks(h+47,far,zone,0,c);
                p.Gradient(-900,h-42,3400,109,Alpha(c.Haze,0),Alpha(c.Haze,.72f));
            }
            Blocks(h+147,mid,zone,1,c);
            switch(zone)
            {
                case 1:
                    Rail(t,h,mid,c);
                    Station(h,front,c);
                    break;
                case 2:
                    Exchange(88,h-90,mid,c);
                    Exchange(1482,h-79,mid,c);
                    Exchange(570,h-67,far,c,true);
                    Viaduct(46,h+96,1,front,c);
                    Viaduct(1556,h+53,-1,front,c);
                    break;
                case 3:
                    Crown(443,h-92,far,c,.48f);
                    Crown(80,h-112,mid,c,1);
                    Crown(1552,h-83,front,c,.83f);
                    break;
                default:
                    Beacon(cover?671:102,h-(cover?219:110),mid,c,cover?1.34f:1);
                    Beacon(cover?1460:1244,h-88,far,c,.53f);
                    Bridge(cover?42:25,h+13,1,front,c);
                    Bridge(1558,h+26,-1,front,c);
                    break;
            }
            // The foreground decks close the edges. Slight mist between the
            // midground and deck keeps the board seam dark in all four zones.
            p.Gradient(-900,h+76,3400,206,Alpha(c.Near,0),Alpha(c.Near,.72f));
            Blocks(h+245,front,zone,2,c);
            p.Gradient(-900,cover?510:427,3400,cover?310:255,Alpha(Pigment.Void,0),Pigment.Void);
            p.Rect(-900,cover?820:682,3400,920,Pigment.Void);
        }

        void Orb(Vector2 at,int zone,Palette c)
        {
            float radius=zone==3?42:zone==1?36:29;
            for(int i=3;i>0;i--)p.Disc(at,radius+i*13,Alpha(c.Light,.035f));
            p.Disc(at,radius,Color.Lerp(c.Sky,c.Light,zone==3?.83f:.77f));
            if(zone==0)p.Disc(at+new Vector2(8,-4),radius-1,Color.Lerp(c.Sky,c.Haze,.38f));
            if(zone==1)
                for(int i=0;i<3;i++)
                    p.Rect(at.x-radius,at.y+6+i*8,radius*2,2+i,Alpha(c.Haze,.92f));
            if(zone==3)p.Disc(at+new Vector2(1.5f,-1),radius-3,Color.Lerp(c.Sky,Pigment.Void,.4f));
        }

        void Clouds(float t,float h,Vector2 drift,Palette c)
        {
            for(int i=0;i<10;i++)
            {
                float x=Repeat(247*i+32+t*(1+i%3)*1.4f,2500)-510+drift.x;
                float y=h-28-(i*37%99)+drift.y;
                float width=165+Pigment.Hash(70+i)*240;
                var tone=Alpha(i%3==0?c.Sky:c.Light,i%3==0?.22f:.094f);
                p.Quad(new(x,y),new(x+width*.52f,y-6),new(x+width,y-3),new(x+width*.77f,y+1),tone);
                p.Rect(x+width*.35f,y-8,width*.27f,3,tone);
            }
        }
        void Ridge(float y,Vector2 drift,int seed,Color tone,float height)
        {
            var last=new Vector2(-550+drift.x,y);
            for(int i=0;i<27;i++)
            {
                var next=new Vector2(last.x+82+45*Pigment.Hash(seed+3*i),y+drift.y-height*(.12f+Pigment.Hash(seed+i)*.88f));
                p.Quad(last,next,new(next.x,y+240),new(last.x,y+240),tone);
                if(next.y<last.y)p.Tri(last,next,next+new Vector2(-22,45),Alpha(Pigment.Void,.15f));
                last=next;
            }
        }
        void Blocks(float y,Vector2 shift,int zone,int layer,Palette c)
        {
            int pitch=layer==0?43:layer==1?69:102;
            Color wall=layer==0?c.Far:layer==1?c.Mid:c.Near;
            int seed=zone*521+layer*174;
            for(int j=-480/pitch;j<=2080/pitch;j++)
            {
                int i=seed+j+65;
                float x=j*pitch+shift.x;
                float top=y+shift.y-(layer==0?115:layer==1?134:118)*Pigment.Hash(7*i);
                float w=pitch*(.5f+Pigment.Hash(31*i)*.49f);
                p.Rect(x,top,w,962-top,wall);
                p.Rect(x+w*.71f,top,w*.29f,962-top,Alpha(Pigment.Void,layer==0?.09f:.27f));
                if(i%3==0)p.Rect(x+w*.14f,top-8,w*.58f,8,wall);
                if(layer==0)continue;
                if(i%4==0)
                {
                    p.Rect(x+6,top-23,2,23,wall);
                    p.Rect(x+6,top-24,2,2,Alpha(c.Light,.5f));
                }
                p.Rect(x+1,top,w*.6f,1,Alpha(c.Light,.26f));
                for(int floor=0;floor<3;floor++)
                {
                    float band=Pigment.Hash(i*107+floor);
                    if(band<.29f)continue;
                    p.Rect(x+5,top+8+10*floor,w*(.15f+band*.37f),2,Alpha(c.Light,band*.19f));
                }
            }
        }

        void Beacon(float x,float y,Vector2 shift,Palette c,float k)
        {
            x+=shift.x;y+=shift.y;
            var lit=Color.Lerp(c.Mid,c.Light,.53f);
            var wall=k<.7f?Color.Lerp(c.Mid,c.Far,.55f):c.Mid;
            p.Rect(x-1,y,2,80*k,wall);
            p.Rect(x-3*k,y+20*k,6*k,61*k,wall);
            p.Rect(x-1.5f,y,3,3,lit);
            p.Quad(new(x-7*k,y+45*k),new(x+7*k,y+45*k),new(x+21*k,y+230*k),new(x-21*k,y+230*k),wall);
            p.Rect(x-24*k,y+181*k,48*k,300*k,wall);
            p.Rect(x-13*k,y+93*k,26*k,77*k,wall);
            for(int i=0;i<2;i++)
            {
                float w=(24-i*6)*k,py=y+(47+23*i)*k;
                p.Quad(new(x-w,py),new(x+w,py),new(x+w*.72f,py+12*k),new(x-w*.72f,py+12*k),wall);
                p.Rect(x-w,py-3*k,2*w,4*k,wall);
                p.Rect(x-w*.89f,py+2*k,w*1.53f,2*k,lit);
                p.Rect(x-w*.72f,py+10*k,w*1.44f,4*k,Alpha(Pigment.Void,.36f));
            }
            p.Rect(x-4*k,y+84*k,2*k,72*k,Alpha(c.Light,.3f));
        }
        void Bridge(float x,float h,int side,Vector2 shift,Palette c)
        {
            x+=shift.x;h+=shift.y;
            float deck=h+133;
            p.Rect(x-6,h-28,12,442,c.Near);
            p.Rect(x-15,h+20,30,300,c.Near);
            p.Rect(x-17,h+28,34,6,c.Mid);
            p.Rect(x-5,h-28,10,3,Alpha(c.Light,.58f));
            for(int i=0;i<4;i++)
                p.Line(new(x,h+i*9),new(x+side*(94+59*i),deck),2,c.Near);
            p.Line(new(x,h+5),new(x-side*104,deck),3,c.Near);
            x-=side==1?130:332;
            p.Rect(x,deck,462,16,c.Near);
            p.Rect(x,deck+1,462,2,Alpha(c.Light,.29f));
            for(int i=0;i<5;i++)p.Rect(x+i*93,deck+15,12,284,c.Near);
        }

        static float TrackY(float x,float h)
        {
            float offset=x-318;
            return h-65+.00017f*offset*offset;
        }
        void Rail(float time,float h,Vector2 shift,Palette c)
        {
            h+=shift.y;
            var wall=Color.Lerp(c.Mid,c.Far,.3f);
            for(int i=-4;i<=15;i++)
            {
                float x=i*96,y=TrackY(x,h),next=TrackY(x+96,h);
                float at=x+shift.x;
                if(i%2==0)
                {
                    p.Rect(at-6,y,12,386,wall);
                    p.Line(new(at,y+37),new(at+29,y+7),7,wall);
                }
                var a=new Vector2(at,y);var b=new Vector2(at+96,next);
                p.Quad(a,b,b+Vector2.up*11,a+Vector2.up*11,wall);
                p.Line(a,b,1.6f,Alpha(c.Light,.59f));
            }
            // One distant three-car service, following the vertical curve.
            // It re-enters beyond the left edge; neither end pops into view.
            float lead=Repeat(time*25+496,2360)-292;
            for(int i=0;i<3;i++)
            {
                float x=lead-i*55;
                var a=new Vector2(x+shift.x,TrackY(x,h)-3);
                var b=new Vector2(x+shift.x+53,TrackY(x+53,h)-3);
                var up=Vector2.down*14;
                p.Quad(a,b,b+up-Vector2.right*(i==0?11:0),a+up,wall);
                for(int j=0;j<4;j++)
                {
                    var start=Vector2.Lerp(a,b,.08f+j*.19f)+Vector2.down*8;
                    p.Line(start,start+(b-a)*.14f,3,Alpha(c.Light,.68f));
                }
                p.Line(a+Vector2.down*3,b+Vector2.down*3,1.6f,Alpha(c.Light,.4f));
            }
        }
        void Station(float h,Vector2 shift,Palette c)
        {
            float y=h+61+shift.y;
            for(int side=0;side<2;side++)
            {
                float x=(side==0?45:1550)+shift.x;
                float sign=side==0?1:-1;
                var mast=new Vector2(x,y);
                var roof=mast+new Vector2(121*sign,-65);
                p.Rect(x-8,y-20,16,356,c.Near);
                p.Line(mast,roof,10,c.Near);
                p.Line(mast+Vector2.up*32,roof+new Vector2(-57*sign,31),7,c.Near);
                p.Quad(mast+new Vector2(-80*sign,-18),roof,roof+Vector2.up*10,mast+new Vector2(-80*sign,6),c.Near);
                p.Line(mast+new Vector2(8*sign,-17),roof+Vector2.up*4,2,Alpha(c.Light,.63f));
                p.Rect(x-9,y+22,18,8,c.Mid);
                p.Rect(x-185,y+66,370,26,c.Near);
                p.Rect(x-185,y+66,370,2,Alpha(c.Light,.37f));
            }
        }
        void Exchange(float x,float y,Vector2 shift,Palette c,bool distant=false)
        {
            x+=shift.x;y+=shift.y;
            float k=distant?.52f:1;
            var wall=distant?c.Far:c.Mid;
            for(int i=-1;i<=1;i++)
            {
                float left=x+(i*30-13)*k;
                float top=y+Abs(i)*(25+i*17)*k;
                float right=left+25*k;
                p.Quad(new(left,top+15*k),new(right,top),new(right,top+326*k),new(left,top+326*k),wall);
                p.Rect(left+16*k,top+9*k,9*k,307*k,Alpha(Pigment.Void,.23f));
                p.Rect(left+3*k,top+18*k,3*k,77*k,Alpha(c.Light,distant?.24f:.45f));
                for(int j=0;j<4;j++)p.Rect(left+8*k,top+(20+j*19)*k,8*k,2*k,Alpha(c.Light,.26f));
            }
            p.Rect(x-49*k,y+109*k,98*k,15*k,wall);
            p.Rect(x-47*k,y+112*k,72*k,2*k,Alpha(c.Light,.42f));
            p.Rect(x-45*k,y+124*k,90*k,138*k,wall);
            p.Rect(x-32*k,y+124*k,9*k,87*k,Alpha(Pigment.Void,.18f));
            p.Rect(x+26*k,y+124*k,7*k,87*k,Alpha(Pigment.Void,.18f));
        }
        void Viaduct(float x,float y,int sign,Vector2 shift,Palette c)
        {
            x+=shift.x;y+=shift.y;
            var a=new Vector2(x-sign*140,y-28);
            var b=new Vector2(x+sign*349,y+70);
            var foot=new Vector2(x,y+124);
            p.Line(a,b,28,c.Near);
            p.Line(a-Vector2.up*9,b-Vector2.up*9,3,Alpha(c.Light,.38f));
            p.Line(a+Vector2.up*4,b+Vector2.up*4,5,Alpha(Pigment.Void,.62f));
            p.Line(foot,Vector2.Lerp(a,b,.16f),20,c.Near);
            p.Line(foot,Vector2.Lerp(a,b,.46f),20,c.Near);
            p.Rect(x-14,foot.y-19,28,290,c.Near);
        }
        void Crown(float x,float y,Vector2 shift,Palette c,float k)
        {
            x+=shift.x;y+=shift.y;
            Color stone=k<.6f?c.Mid:c.Near;
            p.Tri(new(x,y),new(x+12*k,y+69*k),new(x-12*k,y+69*k),stone);
            p.Rect(x-4*k,y+26*k,8*k,3*k,Alpha(c.Light,.76f));
            for(int floor=0;floor<4;floor++)
            {
                float r=(29+12*floor)*k;
                float at=y+(56+45*floor)*k;
                p.Rect(x-r*.64f,at-3*k,r*1.28f,(floor==3?335:62)*k,stone);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var a=new Vector2(x,at-19*k);
                    var b=new Vector2(x+sign*r,at);
                    var tip=b+new Vector2(sign*12*k,-7*k);
                    var foot=b+new Vector2(0,9*k);
                    p.Quad(a,b,foot,new(x,foot.y),stone);
                    p.Tri(b,tip,foot,stone);
                    p.Line(b,tip,1.4f,Alpha(c.Light,.53f));
                    p.Line(a,b,1.5f,Alpha(c.Light,.32f));
                }
                p.Rect(x-r*.59f,at+10*k,r*1.18f,8*k,Alpha(Pigment.Void,.56f));
                for(int j=-1;j<=1;j++)p.Rect(x+(j*7-2)*k,at+14*k,4*k,7*k,Alpha(c.Light,.51f));
            }
        }
    }
}
