using UnityEditor;
using UnityEngine;

namespace Neon.MotionLab.Editor
{
    // A small, deterministic mock stage. No camera, loaded scene or game controller.
    static class MotionStage
    {
        static Color C(int hex,float a=1) => new Color(((hex>>16)&255)/255f,((hex>>8)&255)/255f,(hex&255)/255f,a);
        static readonly Color Ink=C(0x182839), Blue=C(0x379eff), Paper=C(0xf6f6f0);
        static void Box(float x,float y,float w,float h,Color c)
        {
            if (w>0 && h>0 && c.a>0) EditorGUI.DrawRect(new Rect(x-w/2,y-h/2,w,h),c);
        }
        static Color Tint(Color c,float a){c.a=Mathf.Clamp01(a);return c;}
        static void Text(float x,float y,string value,int size,Color color)
        {
            var style=new GUIStyle(EditorStyles.boldLabel) {fontSize=size,alignment=TextAnchor.MiddleCenter};
            style.normal.textColor=color;
            GUI.Label(new Rect(x-125,y-14,250,28),value,style);
        }
        static void Card(float x,float y,MotionFrame f)
        {
            Matrix4x4 saved=GUI.matrix;
            x+=f.X; y+=f.Y;
            GUIUtility.RotateAroundPivot(f.Angle,new Vector2(x,y));
            float scale=Mathf.Clamp(f.Scale,.01f,3),a=f.Alpha,w=76*scale,h=104*scale;
            float bright=Mathf.Clamp01(f.Glow);
            Box(x+4,y+5,w,h,Tint(Ink,.17f*a));
            Box(x,y,w,h,Tint(Color.Lerp(Ink,Blue,bright),a));
            Box(x,y+3*scale,67*scale,89*scale,Tint(Paper,a));
            Box(x,y-9*scale,53*scale,43*scale,C(0xd6dce1,a));
            for (int i=-1;i<=1;i++) Box(x+i*16*scale,y-10*scale,9*scale,21*scale,Tint(i==0?Blue:Ink,a));
            Box(x,y+24*scale,45*scale,4*scale,Tint(Ink,a));
            Box(x-6*scale,y+32*scale,33*scale,3*scale,C(0x778899,a));
            GUI.matrix=saved;
        }
        public static void Paint(Rect r,MotionClip clip,float time,float strength,bool reduced)
        {
            if (Event.current.type!=EventType.Repaint) return;
            GUI.BeginGroup(r);
            float x=r.width*.5f,y=r.height*.5f;
            EditorGUI.DrawRect(new Rect(0,0,r.width,r.height),C(0xe7eaeb));
            for (float i=x%24;i<r.width;i+=24)
                for (float j=y%24;j<r.height;j+=24) Box(i,j,2,2,C(0xa7b3c0,.46f));
            var f=MotionSampler.Sample(clip,time,0,strength,reduced);
            float span=Mathf.Min(x*.67f,157);
            switch (clip.id)
            {
                case MotionIds.Board:
                    for (int row=0;row<Mathf.Min(clip.parts,8);row++)
                    {
                        var p=MotionSampler.Sample(clip,time,row,strength,reduced);
                        for (int col=-4;col<4;col++)
                        {
                            float tx=x+(col+.5f)*35+(col<0?-5:5)+p.X,ty=y+(row-1.5f)*24+p.Y;
                            Box(tx,ty,33*p.Scale,22*p.Scale,Tint(Ink,p.Alpha));
                            Box(tx,ty-2,31*p.Scale,19*p.Scale,Tint(Paper,p.Alpha));
                            Box(tx,ty+7,29*p.Scale,3,Tint(Blue,p.Glow*p.Alpha));
                        }
                    }
                    break;
                case MotionIds.Scene:
                    Text(x,y,time<.1f?"天际线":"环线月台",24,Ink);
                    float cover=x*f.Alpha;
                    Box(cover*.5f,y,cover,r.height,Ink);
                    Box(r.width-cover*.5f,y,cover,r.height,Ink);
                    Box(cover,y,3,r.height,Tint(Blue,f.Trail));
                    Box(r.width-cover,y,3,r.height,Tint(Blue,f.Trail));
                    break;
                case MotionIds.Opening:
                case MotionIds.Result:
                    Box(x+f.X,y+f.Y,228*f.Scale*f.Zoom,61*f.Scale,Tint(Ink,f.Alpha));
                    Text(x+f.X,y+f.Y,clip.id==MotionIds.Result?"战斗结算":"天际线",Mathf.RoundToInt(21*f.Scale),Tint(Paper,f.Alpha));
                    Box(x,y+34+f.Y,230*f.Progress,4,Tint(Blue,.4f*f.Alpha+.6f*f.Glow));
                    break;
                case MotionIds.Point:
                    for (int j=-2;j<=2;j++) Box(x+span*.71f+20*j,y+30,17,20,j<0?Blue:Ink);
                    float px=x+Mathf.Lerp(-span,span*.71f,reduced?1:f.Progress);
                    Box(px+f.X,y+30+f.Y,16*f.Scale,16*f.Scale,Tint(Blue,f.Alpha));
                    Box(px+f.X,y+30+f.Y,7,7,Tint(Paper,f.Glow));
                    break;
                case MotionIds.Critical:
                case MotionIds.Parry:
                    x+=Mathf.Sin(time*155)*f.Shake;
                    Box(x,y,51*f.Zoom,51*f.Zoom,Ink);
                    Box(x,y,33*f.Zoom,33*f.Zoom,Paper);
                    for (int i=0;i<12;i++)
                    {
                        var d=new Vector2(Mathf.Cos(i*Mathf.PI/6),Mathf.Sin(i*Mathf.PI/6));
                        var c=new Vector2(x,y)+d*(41+21*f.Progress)*f.Scale;
                        Box(c.x,c.y,5+f.Glow*5,5+f.Glow*5,Tint(clip.id==MotionIds.Parry?Blue:Ink,f.Alpha*f.Trail));
                    }
                    Box(x,y,16,16,Tint(Blue,f.Glow));
                    break;
                case MotionIds.Deal:
                    for (int i=0;i<Mathf.Min(clip.parts,8);i++)
                    {
                        var part=MotionSampler.Sample(clip,time,i,strength,reduced);
                        Card(x+(i-(clip.parts-1)*.5f)*102*(reduced?1:part.Progress),y,part);
                    }
                    break;
                case MotionIds.Panel:
                    Box(x+f.X,y+f.Y,232*f.Scale,110*f.Scale,Tint(Ink,f.Alpha));
                    Box(x+f.X-108+108*f.Progress,y+f.Y-33,216*f.Progress,2,Tint(Blue,f.Alpha));
                    Text(x+f.X,y+f.Y,"配牌与整备",18,Tint(Paper,f.Alpha));
                    break;
                case MotionIds.Focus:
                    for(int i=-1;i<=1;i++)Box(x,y+i*38,198,30,Ink);
                    Box(x-107,y+38*(2*(reduced?1:f.Progress)-1),6,29*f.Scale,Blue);
                    break;
                case MotionIds.Trade:
                    float cross=(reduced?1:f.Progress)*2-1;
                    Card(x+span*.66f*cross,y,f);
                    var opposite=f;opposite.Y=-f.Y;
                    Card(x-span*.66f*cross,y,opposite);
                    break;
                case MotionIds.Tally:
                    for(int i=0;i<Mathf.Min(clip.parts,7);i++)
                    {
                        var line=MotionSampler.Sample(clip,time,i,strength,reduced);
                        float amount=(reduced?1:line.Progress)*(135-i*10);
                        Box(x-82+amount*.5f,y+(i-3)*21,amount,7,Color.Lerp(Ink,Blue,line.Glow));
                        Text(x+76,y+(i-3)*21,Mathf.RoundToInt(amount).ToString(),13,Ink);
                    }
                    break;
                case MotionIds.Confirm:
                    Box(x+span,y+37,34,36,Ink);
                    Card(x+span*(reduced?1:f.Progress),y+37*(reduced?1:f.Progress),f);
                    break;
                default:
                    Card(x,y+4,f);
                    break;
            }
            GUI.EndGroup();
        }
    }
}
