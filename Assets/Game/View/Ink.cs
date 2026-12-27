using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Neon
{
    // A 1600 x 900 design surface. All vector geometry shares one dynamic mesh.
    public sealed partial class Ink : IDisposable
    {
        public static readonly Color Paper=Rgb(0xf5f6f1), Navy=Rgb(0x101c2b), Soft=Rgb(0x576778),
            Teal=Rgb(0x008e85), Mint=Rgb(0x20e1c1), Red=Rgb(0xe14b38), Amber=Rgb(0xffb432);
        readonly Mesh mesh;
        readonly Material material;
        readonly Camera camera;
        readonly List<Vector3> verts=new(32768);
        readonly List<Color32> colors=new(32768);
        readonly List<int> triangles=new(65536);
        readonly List<Label> labels=new(110);
        readonly List<(Sprite sprite,Rect pos,Color tint)> icons=new();

        struct Label { public string value;public Vector2 pos;public Color tint;public int size; public TextAnchor anchor;public bool bold; }
        Font font;
        public float Scale {get;private set;}
        public Vector2 Margin {get;private set;}
        BattleLens lens;
        Vector2 anchor, basePoint;
        float lift,unitScale;
        bool upright;
        float opacity=1, localScale=1;
        Vector2 offset;
        // One transient 2D transform per composed element, including its labels.
        public void Group(Vector2 pivot,Vector2 move,float scale=1,float alpha=1)
        {
            localScale=scale;offset=move+pivot*(1-scale);opacity=Mathf.Clamp01(alpha);
        }
        public void EndGroup(){offset=default;opacity=localScale=1;}
        public void FadeLabels(float factor)
        {
            for(int i=0;i<labels.Count;i++)
            {
                var l=labels[i];l.tint.a*=factor;labels[i]=l;
            }
            for(int i=0;i<icons.Count;i++)
            {
                var icon=icons[i];icon.tint.a*=factor;icons[i]=icon;
            }
        }
        public void Plane(BattleLens view,float height=0)
        {
            lens=view;lift=height;upright=false;
        }
        public void Height(float height=0){lift=height;upright=false;}
        public void Actor(Vector2 at,float height=24)
        {
            if(lens==null)return;
            upright=true;
            unitScale=lens.Scale(at.y);anchor=at;basePoint=lens.Ground(at,height);
        }
        Vector2 Project(Vector2 pt)
        {
            if(lens==null)return pt*localScale+offset;
            return upright?basePoint+(pt-anchor)*unitScale:lens.Ground(pt,lift);
        }
        public void Composite()
        {
            var l=lens;
            lens=null;
            if(l==null||l.Intensity<=0)return;
            var center=l.Center;
            material.SetVector("_Wave",new Vector4(center.x,center.y,l.Phase,l.Pulse));
            material.SetVector("_Tone",new Vector4(l.Tint.r,l.Tint.g,l.Tint.b,l.Intensity));
            // The z flag selects the transparent full-field pass before the fixed HUD.
            int n=verts.Count;
            verts.Add(new Vector3(0,-145,.25f));verts.Add(new Vector3(1600,-145,.25f));
            verts.Add(new Vector3(1600,-690,.25f));verts.Add(new Vector3(0,-690,.25f));
            for(int i=0;i<4;i++)colors.Add(Color.white);
            Index(n,n+1,n+2);Index(n,n+2,n+3);
        }
        public Vector2 Pointer;
        public Ink(Camera cam,GameObject host)
        {
            camera=cam;
            camera.orthographic=true;camera.transform.SetPositionAndRotation(new Vector3(800,-450,-10),Quaternion.identity);
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Navy;
            mesh=new Mesh{name="Neon vectors",indexFormat=IndexFormat.UInt32};mesh.MarkDynamic();
            material=new Material(Resources.Load<Shader>("Neon/Ink"));
            host.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=host.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","PingFang SC","Noto Sans CJK SC","Arial"},28);
            CreateType(host);
        }
        public static Color Rgb(int hex,float a=1)=>new Color(((hex>>16)&255)/255f,((hex>>8)&255)/255f,(hex&255)/255f,a);
        public static Color Alpha(Color c,float a){c.a=a;return c;}
        public static Vector2 Pos(int cell,bool enemy)=>new Vector2((enemy?905:245)+(cell&3)*150,257+(cell>>2)*108);
        public static Vector2 Polar(float a,float r)=>new Vector2(Mathf.Cos(a)*r,Mathf.Sin(a)*r);
        public void Begin(Vector2 mouse)
        {
            Scale=Mathf.Max(.01f,Mathf.Min(Screen.width/1600f,Screen.height/900f));
            camera.orthographicSize=Screen.height*.5f/Scale;
            Margin=new Vector2((Screen.width-1600*Scale)*.5f,(Screen.height-900*Scale)*.5f);
            Pointer=(new Vector2(mouse.x,Screen.height-mouse.y)-Margin)/Scale;
            lens=null;EndGroup();
            verts.Clear();triangles.Clear();colors.Clear();labels.Clear();icons.Clear();
        }
        public void End()
        {
            mesh.Clear(false);mesh.SetVertices(verts);mesh.SetColors(colors);mesh.SetTriangles(triangles,0,false);
            mesh.bounds=new Bounds(new Vector3(800,-450,0),new Vector3(1900,1200,1));
            Typeset();
        }
        void V(Vector2 p,Color color)
        {
            var position=Project(p);
            color.a*=opacity;
            verts.Add(new Vector3(position.x,-position.y,0));colors.Add(color);
        }
        void Index(int a,int b,int c){triangles.Add(a);triangles.Add(b);triangles.Add(c);}
        public void Tri(Vector2 a,Vector2 b,Vector2 c,Color tint)
        {
            int n=verts.Count;V(a,tint);V(b,tint);V(c,tint);Index(n,n+1,n+2);
        }
        public void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color tint)
        {
            int n=verts.Count;V(a,tint);V(b,tint);V(c,tint);V(d,tint);
            Index(n,n+1,n+2);Index(n,n+2,n+3);
        }
        public void Gradient(float x,float y,float w,float h,Color top,Color bottom)
        {
            int n=verts.Count;V(new(x,y),top);V(new(x+w,y),top);V(new(x+w,y+h),bottom);V(new(x,y+h),bottom);
            Index(n,n+1,n+2);Index(n,n+2,n+3);
        }
        public void Ellipse(Vector2 center,float x,float y,Color color)
        {
            const int sides=28;
            int n=verts.Count;V(center,color);
            for(int i=0;i<sides;i++)V(center+Vector2.Scale(new Vector2(x,y),Polar(2*Mathf.PI*i/sides,1)),color);
            for(int i=0;i<sides;i++)Index(n,n+1+i,n+1+(i+1)%sides);
        }
        public void HorizontalFade(float x,float y,float w,float h,Color left,Color right)
        {
            int n=verts.Count;
            V(new(x,y),left);V(new(x+w,y),right);V(new(x+w,y+h),right);V(new(x,y+h),left);
            Index(n,n+1,n+2);Index(n,n+2,n+3);
        }
        public void Rect(float x,float y,float w,float h,Color c)
        {
            if(w<=0||h<=0)return;
            Quad(new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h),c);
        }
        public void Box(float x,float y,float w,float h,float weight,Color c)
        {
            Rect(x,y,w,weight,c);Rect(x,y+h-weight,w,weight,c);Rect(x,y,weight,h,c);Rect(x+w-weight,y,weight,h,c);
        }
        public void Line(Vector2 a,Vector2 b,float thickness,Color c)
        {
            var normal=Vector2.Perpendicular((b-a).normalized)*(.5f*thickness);
            Quad(a-normal,b-normal,b+normal,a+normal,c);
        }
        public void Diamond(Vector2 p,float radius,Color c)
        {
            var u=Vector2.up*radius;var r=Vector2.right*radius;
            Quad(p-u,p+r,p+u,p-r,c);
        }
        public void Disc(Vector2 center,float radius,Color c)
        {
            int sides=Mathf.Clamp((int)(radius*1.2f),12,96),n=verts.Count;
            V(center,c);
            for(int i=0;i<sides;i++)V(center+Polar(2*Mathf.PI*i/sides,radius),c);
            for(int i=0;i<sides;i++)Index(n,n+i+1,n+(i+1)%sides+1);
        }
        public void Ring(Vector2 center,float radius,float thickness,Color c)
            =>Arc(center,radius,thickness,0,Mathf.PI*2,c);
        public void Arc(Vector2 p,float r,float w,float from,float to,Color c)
        {
            int steps=Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(to-from)*r*.19f),8,160);
            for(int i=0;i<=steps;i++)
            {
                var dir=Polar(Mathf.Lerp(from,to,(float)i/steps),1);
                int n=verts.Count;V(p+dir*(r-w*.5f),c);V(p+dir*(r+w*.5f),c);
                if(i>0){Index(n-2,n-1,n+1);Index(n-2,n+1,n);}
            }
        }
        public void Text(string s,float x,float y,int size,Color c,TextAnchor anchor=TextAnchor.MiddleLeft,bool bold=false)
        {
            c.a*=opacity;
            if(c.a<.005f||size*localScale<7||string.IsNullOrEmpty(s))return;
            labels.Add(new Label {value=s,pos=Project(new Vector2(x,y)),tint=c,size=Mathf.RoundToInt(size*localScale),anchor=anchor,bold=bold});
        }
        public void Sprite(Sprite sprite,Vector2 center,float size,Color c)
        {
            c.a*=opacity;size*=localScale;
            if(sprite)icons.Add((sprite,new Rect(Project(center)-Vector2.one*size*.5f,Vector2.one*size),c));
        }
        public void Overlay()
        {
            if(Event.current.type!=EventType.Repaint||Scale==0)return;
            var old=GUI.color;
            foreach(var icon in icons)
            {
                var tex=icon.sprite.texture;
                var r=icon.sprite.rect;
                GUI.color=icon.tint;
                GUI.DrawTextureWithTexCoords(new Rect(Margin+icon.pos.position*Scale,icon.pos.size*Scale),tex,
                    new Rect(r.x/tex.width,r.y/tex.height,r.width/tex.width,r.height/tex.height));
            }
            GUI.color=old;
        }
        public void Dispose()
        {
            UnityEngine.Object.Destroy(type);UnityEngine.Object.Destroy(lettering);UnityEngine.Object.Destroy(labelObject);
            UnityEngine.Object.Destroy(mesh);UnityEngine.Object.Destroy(material);if(font)UnityEngine.Object.Destroy(font);
        }
    }
}
