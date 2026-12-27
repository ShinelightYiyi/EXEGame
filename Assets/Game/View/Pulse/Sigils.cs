using UnityEngine;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    /// <summary>Transparent vector crests. All coordinates are inside a 100-unit stamp.</summary>
    public static class Sigils
    {
        public static void Draw(Ink p, Skill skill, Vector2 center, float size, float t, bool reduced=false)
        {
            if (p==null || skill==null || !(size>0)) return;
            var art=new Glyph(p,center,size,t,reduced,skill.Category);
            switch (skill.id)
            {
                case "arc": art.DoubleCut(); break;
                case "guard": art.Shield(); break;
                case "tag": art.LockOn(); break;
                case "volta": art.Bolt(); break;
                case "wisp": art.Return(); break;
                case "ember": art.Rain(); break;
                case "twin": art.Twin(); break;
                case "jolt": art.Circuit(); break;
                case "drone": art.Kite(); break;
                case "rift": art.Fault(); break;
                case "lance": art.Spear(); break;
                case "wave": art.Pulse(); break;
                case "ultimate": case "ultimate_2": case "ultimate_3": art.Final(); break;
                default: art.Custom(skill); break;
            }
        }

        // The value type keeps concurrent HUD and card previews independent and allocation free.
        readonly struct Glyph
        {
            readonly Ink p;
            readonly Vector2 center;
            readonly float scale,phase,glint;
            readonly Color main,lit,shade;
            readonly bool detail;
            public Glyph(Ink ink,Vector2 origin,float size,float t,bool reduced,AttackKind kind)
            {
                p=ink; center=origin; scale=size*.01f; detail=size>=56;
                phase=reduced?0:Mathf.Sin(3.7f*t);
                glint=reduced?.5f:.5f+.5f*Mathf.Sin(5.3f*t+.62f);
                main=kind==AttackKind.None?Dust:Of(kind);
                lit=kind==AttackKind.Red?Rose:kind==AttackKind.Grey||kind==AttackKind.None?Fog:Snow;
                shade=kind==AttackKind.Blue?Blue:Color.Lerp(Deep,main,.57f);
            }

            Vector2 At(float x,float y) => center+new Vector2(x,y)*scale;
            void L(float x,float y,float u,float v,float w,Color c) =>
                p.Line(At(x,y),At(u,v),Mathf.Max(.9f,w*scale),c);
            void T(float x,float y,float u,float v,float a,float b,Color c) =>
                p.Tri(At(x,y),At(u,v),At(a,b),c);
            void Q(float x,float y,float u,float v,float a,float b,float h,float k,Color c) =>
                p.Quad(At(x,y),At(u,v),At(a,b),At(h,k),c);
            void D(float x,float y,float r,Color c) => p.Diamond(At(x,y),scale*r,c);
            void Spark(float x,float y,float r,Color c)
            {
                D(x,y,r*.55f,c);
                T(x-r,y,x,y-r*.25f,x+r,y,c);
                T(x,y-r,x+r*.25f,y,x,y+r,c);
            }
            // A weighted sliver rather than a constant-width brush stroke.
            void Sweep(Vector2 a,Vector2 handle,Vector2 b,float width,Color tint)
            {
                Vector2 last=a,outer=a;
                const int segments=12;
                for (int i=1;i<=segments;i++)
                {
                    float t=(float)i/segments,s=1-t;
                    Vector2 point=s*s*a+2*s*t*handle+t*t*b;
                    Vector2 normal=Vector2.Perpendicular((s*(handle-a)+t*(b-handle)).normalized);
                    Vector2 edge=point+normal*(Mathf.Sin(t*Mathf.PI)*width*scale);
                    p.Quad(last,point,edge,outer,tint);
                    last=point;outer=edge;
                }
            }

            public void DoubleCut()
            {
                float n=phase*2;
                Sweep(At(-45,22+n),At(9,19+n),At(30,-43),13,main);
                Sweep(At(-31,43),At(26,29-n),At(44,-27-n),10,main);
                L(-26,18+n,-12,12+n,2.3f,lit);
                L(-8,33,6,25,2.3f,lit);
                D(-14,-16,6+glint,lit);
                if (detail) { L(-33,-3,-21,-12,2,shade); D(29,22,3,shade); }
            }
            public void Shield()
            {
                float pulse=glint*2;
                for (int s=-1;s<=1;s+=2)
                {
                    Q(0,-43,s*35,-28,s*31,12,0,43,s<0?main:shade);
                    T(0,-43,s*35,-28,s*25,-24,lit);
                    Q(0,-31,s*25,-21,s*22,8,0,30,Deep);
                    T(0,43,s*31,12,s*20,16,main);
                    if (detail) L(s*38,-17,s*35,6,1.8f,shade);
                }
                D(0,-3,18+pulse,main);
                T(0,-21-pulse,0,15+pulse,18+pulse,-3,shade);
                D(0,-4,6,lit);
            }
            public void LockOn()
            {
                float q=phase*2;
                for (int s=-1;s<=1;s+=2)
                {
                    L(8+s*12,-5-s*31,8+s*30,-5-s*13,6,main);
                    L(8+s*30,-5-s*13,8+s*30,-5+s*1,5,main);
                    L(8+s*12,-5-s*31,8-s*1,-5-s*31,5,main);
                    L(8,-5+s*22,8,-5+s*39,3,lit);
                    L(8+s*22,-5,8+s*38,-5,3,lit);
                }
                D(8,-5,15+q,main); D(8,-5,7+q,Deep);D(8,-5,3,lit);
                T(-42,35,-25,12,4,-2,main);
                T(-42,35,-13,27,4,-2,shade);
                L(-39,33,-1,2,2.5f,lit);
                if (detail) L(-38,18,-29,11,1.8f,shade);
            }
            public void Bolt()
            {
                float q=phase*1.8f;
                Q(0,-42,26,-42,-1,0,-23,0,main);
                Q(-23,0,21,-9,12,5,-25,9,main);
                T(0,1,22,-10,-12,43,main);
                T(-1,9,11,4,-12,43,shade);
                L(11,-24,-5,-1,2.4f,shade);
                L(-33,28,-19,28,3,shade);L(5,28,27,28,3,shade);
                Spark(-22,-24+q,7+glint*2,lit); D(30,8-q,4,main);
                if (detail) {D(-35,12,2,lit);L(27,-15,36,-29,2,shade);}
            }
            public void Return()
            {
                float q=phase*2;
                Sweep(At(-24,25),At(44,46),At(33,-7),-10,shade);
                Sweep(At(33,-7),At(28,-36),At(-17+q,-18),-13,main);
                T(-44+q,-9,-14+q,-36,-10+q,4,main);
                T(-44+q,-9,-12+q,-16,-10+q,4,shade);
                T(-7,5,26,5,11,16,main);
                T(26,5,10,-6,11,9,lit);
                if (detail) L(-20,37,2,41,2,main);
            }
            public void Rain()
            {
                for(int j=-1;j<=1;j++)
                {
                    float x=j*24-8,y=(j==0?25:9)+phase*2;
                    float r=j==0?12:8;
                    T(x-r,y,x+r,y,x+19,y-(j==0?65:42),main);
                    T(x-r,y,x+r,y,x-4,y+r,main);
                    T(x+19,y-(j==0?65:42),x+r,y,x-4,y+r,shade);
                    D(x+1,y-3,j==0?5:3,lit);
                }
                if (detail) { D(-31,31,3,shade);D(12,36,3,shade);L(-30,-8,-17,-37,2.2f,shade); }
            }
            public void Twin()
            {
                float q=phase*2;
                for(int s=-1;s<=1;s+=2)
                {
                    float y=s*20;
                    Q(-43,y,-14,y-6,20+q,y-6,24+q,y,main);
                    T(-43,y,20+q,y,19+q,y+6,shade);
                    T(44+q,y,12+q,y-12,18+q,y,main);
                    T(44+q,y,18+q,y,12+q,y+12,shade);
                    L(2,y-2,26+q,y-2,2,lit);
                    if (detail) L(-29,s*30,0,s*30,2,shade);
                }
                D(-6,0,6,main);D(-6,0,2.8f,Deep);
            }
            public void Circuit()
            {
                float v=phase*1.5f;
                for (int s=-1;s<=1;s+=2)
                {
                    L(6*s,s*11,6*s,s*(30+v),8,main);
                    L(6*s,s*11,20*s,s*11,8,main);
                    L(20*s,s*11,20*s,-s*3,8,main);
                    D(6*s,s*(34+v),10,main);D(6*s,s*(34+v),4,Deep);
                    L(27*s,15*s,36*s,27*s,3,shade);
                }
                T(-37,8,6,-5,5,2,main);
                T(37,-8,-6,5,-5,-2,main);
            }
            public void Kite()
            {
                float h=phase*3;
                for (int s=-1;s<=1;s+=2)
                {
                    T(0,-8,s*45,-31+h,s*20,-1,main);
                    T(s*45,-31+h,s*11,-10,s*10,-2,lit);
                    T(s*6,6,s*30,-1+h,s*12,20,shade);
                    if (detail) L(s*21,18,s*30,6+h,2,main);
                }
                D(0,-6,23,Deep); D(0,-6,18,main); D(0,-6,10,Deep); D(0,-6,4+glint*2,lit);
                for(int i=-1;i<=1;i++) D(i*10,30+Mathf.Abs(i)*4-h,3.8f,main);
            }
            public void Fault()
            {
                float split=5+1.5f*phase;
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*(4+split);
                    Q(x,-35*s,x+36*s,-16*s,x+11*s,0,x-5*s,-8*s,main);
                    Q(x-5*s,-8*s,x+11*s,0,x+11*s,14*s,x-5*s,4*s,shade);
                    Q(x+11*s,0,x+36*s,-16*s,x+36*s,-3*s,x+11*s,14*s,shade);
                    L(x+36*s,-16*s,x+11*s,0,2.4f,lit);
                    if (detail) L(x+9*s,-39*s,x+33*s,-26*s,2,shade);
                }
                D(-31,-16-split,4,lit); D(31,16+split,4,lit);
            }
            public void Spear()
            {
                float q=phase*1.7f;
                L(-36,34,9,-11,7,shade);
                L(-37,32,5,-10,3,main);
                T(42+q,-42-q,6,9,-10,-8,main);
                T(42+q,-42-q,-1,0,6,9,shade);
                Q(-22,-7,-5,-3,9,21,-10,8,main);
                L(-20,-8,7,18,2,lit);
                L(-41,13,-24,-4,2.7f,main);
                L(-12,40,1,27,3,shade);
                if (detail) Spark(22+q,-6-q,5,lit);
            }
            public void Pulse()
            {
                float n=phase*2;
                for (int s=-1;s<=1;s+=2)
                {
                    float a=s*(36+n),b=s*(23+n);
                    L(a,-16,a,16,6,main);L(a,-15,s*21,-30,6,main);L(a,15,s*21,30,6,main);
                    L(b,-10,b,10,4,shade);
                    if (detail) {L(b,-10,s*12,-21,4,shade);L(b,10,s*12,21,4,shade);}
                }
                D(0,0,14+glint*2,main);
                T(-8,0,0,-39,5,0,main);
                T(8,0,0,39,-5,0,main);
                D(0,0,5,lit);
            }
            public void Final()
            {
                float q=phase*1.6f;
                for (int s=-1;s<=1;s+=2)
                {
                    T(0,-9,s*46,0,s*15,6,Crimson);
                    T(0,11,s*46,0,s*15,6,Rose);
                    Q(s*13,-17,s*37,-29-q,s*27,-13,s*14,-10,Crimson);
                    Q(s*13,17,s*37,29+q,s*27,13,s*14,10,Crimson);
                }
                D(0,0,19,Deep);
                T(-10,0,0,-47,10,0,Snow);
                T(-10,0,0,47,10,0,Snow);
                D(0,0,12,Snow);D(0,0,7,Deep);D(0,0,3+glint,Crimson);
            }
            public void Custom(Skill skill)
            {
                D(0,0,33,main); D(0,0,24,Deep);
                D(0,0,13+glint*2,shade);D(0,0,7,lit);
                // Signature ticks reflect the number of beats, up to four.
                int count=Mathf.Clamp(skill.beats?.Count??0,1,4);
                for(int s=-1;s<=1;s+=2)
                {
                    L(9*s,36*s,36*s,9*s,3,shade);
                    for(int i=0;i<count;i++) D((-29+7*i)*s,(9+7*i)*s,3,main);
                }
            }
        }
    }
}
