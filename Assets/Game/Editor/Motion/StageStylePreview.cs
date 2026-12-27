using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon.MotionLab.Editor
{
    // A deterministic illustration in design pixels. Seeking never creates a
    // playhead in the game or dispatches a combat or transition marker.
    sealed class StageStylePreview
    {
        readonly MotionClip[] clips=new MotionClip[StageStyle.Semantics.Count];
        readonly float[] start=new float[StageStyle.Semantics.Count];
        const int Board=0,Opening=1,Critical=2,Parry=3,Point=4,Result=5,Scene=6,Deal=7,Draw=8,Hover=9,Confirm=10;
        const float SecondHit=.115f;
        static readonly Color Ink=new Color32(8,13,23,255),Deck=new Color32(29,42,62,255),
            Snow=new Color32(244,248,255,255),Blue=new Color32(105,197,255,255),Red=new Color32(255,70,88,255);
        StageStyle style;
        bool reduced;
        int focus;
        StageDirector director;
        StageCue direction;
        public int Cell=5;
        public bool Right=true;
        bool Directing=>focus>=clips.Length;
        float time;
        public float Duration {get;private set;}
        public string ClipName=>Directing?direction switch
        {
            StageCue.Focus=>"战场调度 · 聚焦格子",StageCue.Push=>"战场调度 · 推进镜头",_=>"战场调度 · 逐排升降"
        }:focus<0?"组合演示":clips[focus].name;
        public string Id=>Directing?string.IsNullOrEmpty(style.DirectionId(direction))?"内置曲线":style.DirectionId(direction)
            :focus<0?"":clips[focus].id;

        float Length(int i)=>reduced?Min(.08f,clips[i].Length):clips[i].Length;
        bool Active(int i)=>time>=start[i]&&time<=start[i]+Length(i);
        MotionFrame Sample(int i,int part=0,float delay=0)
        {
            float seconds=Clamp01((time-start[i]-delay)/Length(i))*clips[i].Length;
            return MotionSampler.Sample(clips[i],seconds,part,1,reduced);
        }
        public void Configure(StageStyle selected,Dictionary<string,MotionClip> catalog,int index,bool reduce,MotionPlayer player)
        {
            style=selected;focus=index;reduced=reduce;
            for(int i=0;i<clips.Length;i++)
            {
                string semantic=StageStyle.Semantics[i];
                var id=style.Find(semantic)?.id;
                clips[i]=!string.IsNullOrEmpty(id)&&catalog.TryGetValue(id,out var clip)?clip:catalog[semantic];
                start[i]=float.PositiveInfinity;
            }
            if(Directing)
            {
                direction=(StageCue)(focus-clips.Length);
                director=new StageDirector(player);
                Duration=StageDirector.Duration(direction)+.24f;
                return;
            }
            if(focus>=0)
            {
                start[focus]=0;
                float span=focus==Critical?SecondHit+Max(Length(Critical),Max(style.trailSeconds,.29f)):Length(focus);
                Duration=Max(span+.26f,focus==Board?2.3f:.72f);
                return;
            }
            start[Board]=start[Opening]=0;
            start[Critical]=Max(Length(Board),Length(Opening))+.38f;
            start[Parry]=start[Critical]+SecondHit+Max(.48f,Max(Length(Critical),style.trailSeconds));
            start[Point]=start[Parry]+Max(.35f,Length(Parry));
            start[Result]=start[Point]+Length(Point)+.45f;
            Duration=start[Result]+Length(Result)+.52f;
        }

        static Color Alpha(Color c,float a){c.a=Clamp01(a);return c;}
        static void Box(Vector2 center,float width,float height,Color c)
        {
            if(width<=0||height<=0||c.a<=0)return;
            EditorGUI.DrawRect(new Rect(center.x-width/2,center.y-height/2,width,height),c);
        }
        static void Bar(Vector2 a,Vector2 b,float width,Color c)
        {
            var mid=(a+b)*.5f;
            var matrix=GUI.matrix;
            GUIUtility.RotateAroundPivot(Atan2(b.y-a.y,b.x-a.x)*Rad2Deg,mid);
            Box(mid,Vector2.Distance(a,b),width,c);
            GUI.matrix=matrix;
        }
        static void Gem(Vector2 at,float size,Color c)
        {
            var matrix=GUI.matrix;
            GUIUtility.RotateAroundPivot(45,at);
            Box(at,size,size,c);
            GUI.matrix=matrix;
        }
        static void Title(string text,Vector2 at,float scale,float alpha)
        {
            Box(at,622,49*scale,Alpha(Ink,.92f*alpha));
            Box(at+new Vector2(-124,0),95,2,Alpha(Blue,alpha));
            Box(at+new Vector2(124,0),95,2,Alpha(Red,alpha));
            var label=new GUIStyle(EditorStyles.boldLabel){alignment=TextAnchor.MiddleCenter,fontSize=RoundToInt(20*scale)};
            label.normal.textColor=Alpha(Snow,alpha);
            GUI.Label(new Rect(at.x-142,at.y-30,284,60),text,label);
        }
        Vector2 Unit(int side,float shift)
        {
            bool right=side==1;
            Vector2 p=new(right?441:119,147-shift);
            Color c=right?style.enemyColor:style.heroColor;
            float k=style.actorScale;
            Box(p+new Vector2(0,10),42*k,5,Ink);
            if(right)
            {
                Gem(p+new Vector2(0,-13*k),32*k,Ink);
                Gem(p+new Vector2(0,-13*k),23*k,Color.Lerp(Deck,Snow,.22f));
                Gem(p+new Vector2(-4*k,-14*k),16*k,Ink);
                Gem(p+new Vector2(-6*k,-14*k),8*k,c);
                Bar(p+new Vector2(4,-20)*k,p+new Vector2(28,-30)*k,4*k,Snow);
            }
            else
            {
                Bar(p,p+new Vector2(6,-30)*k,13*k,Snow);
                Bar(p,p+new Vector2(-10,8)*k,5*k,Blue);
                Bar(p,p+new Vector2(10,8)*k,5*k,Blue);
                Gem(p+new Vector2(5,-31)*k,17*k,Snow);
                Box(p+new Vector2(11,-31)*k,11*k,4*k,Ink);
                Bar(p+new Vector2(4,-21)*k,p+new Vector2(-28,-29)*k,5*k,c);
                Bar(p+new Vector2(3,-10)*k,p+new Vector2(34,-22)*k,3*k,Snow);
            }
            return p+new Vector2(0,-14*k);
        }
        void Burst(Vector2 center,float age,Color color,int count)
        {
            if(age<0||age>=1||reduced)return;
            for(int i=0;i<style.Fragments(count,false);i++)
            {
                var dir=new Vector2(Cos(i*2.4f),Sin(i*2.4f));
                var tip=center+dir*((19+12*(i%4))*(1-Pow(1-age,3)));
                Bar(tip,tip-dir*(style.fragmentLength*10*(1-age)),2.3f,Alpha(i%3==0?Snow:color,1-age));
            }
        }
        void Slash(Vector2 a,Vector2 b,float elapsed,float direction)
        {
            if(elapsed<0)return;
            Burst(b,elapsed/.29f,Red,9);
            float k=1-elapsed/style.trailSeconds;
            if(k<=0)return;
            var last=a;
            for(int i=1;i<=20;i++)
            {
                float f=i/20f,bow=Sin(f*PI);
                var next=Vector2.Lerp(a,b+new Vector2(54,0),f)+new Vector2(0,14*bow*k*direction);
                Bar(last,next,(reduced?1.5f:1+5*k*bow)*style.arcWidth,Alpha(Red,k));
                last=next;
            }
        }
        void SceneCards(int action)
        {
            int n=action==Deal?3:1;
            for(int i=0;i<n;i++)
            {
                var f=Sample(action,i);
                var center=new Vector2(280+(i-(n-1)*.5f)*88*(reduced?1:f.Progress),153);
                if(action==Confirm&&!reduced)center+=new Vector2(156,70)*f.Progress;
                center+=new Vector2(f.X,f.Y)*.55f;
                float k=Clamp(f.Scale,.01f,2);
                Box(center,72*k,98*k,Alpha(Snow,f.Alpha));
                Box(center,68*k,94*k,Alpha(Deck,f.Alpha));
                Gem(center-Vector2.up*10*k,26*k,Alpha(i%2==0?Red:Blue,f.Alpha));
                Box(center+Vector2.up*25*k,41*k,3,Alpha(Snow,f.Alpha));
            }
        }
        public void Paint(Rect rect,float seconds)
        {
            if(Event.current.type!=EventType.Repaint||rect.width<=1||rect.height<=1)return;
            time=seconds;
            GUI.BeginGroup(rect);
            var matrix=GUI.matrix;
            try
            {
                EditorGUI.DrawRect(new Rect(0,0,rect.width,rect.height),Ink);
                float size=Min(rect.width/560,rect.height/306);
                var center=new Vector2(280,153);
                float age=time-start[Critical];
                bool second=age>=SecondHit&&style.impactGap<=SecondHit;
                var camera=Sample(Critical,0,second?SecondHit:0);
                bool shaking=age>=0&&age<=Length(Critical)+(second?SecondHit:0);
                var shake=shaking?Vector2.ClampMagnitude(new Vector2(Sin(170*time),Cos(137*time)*.55f)*camera.Shake,style.shakeLimit):Vector2.zero;
                StagePose directed=default;
                if(Directing&&!reduced)
                {
                    director.Reset(true);
                    director.Play(style,direction,Cell,Right);
                    directed=director.Tick(time);
                }
                float zoom=shaking?Clamp(camera.Zoom,.94f,1.042f):1+directed.ZoomDelta;
                var offset=rect.size*.5f-center*(size*zoom)+(shake*.65f+directed.Pan*.5f)*size;
                GUI.matrix=matrix*Matrix4x4.TRS(offset,Quaternion.identity,new Vector3(size*zoom,size*zoom,1));
                Box(center,560,306,Ink);
                Vector2 hero=default,enemy=default;
                for(int s=0;s<2;s++)
                {
                    Color c=s==0?style.heroColor:style.enemyColor;
                    float lift=0;
                    for(int row=0;row<4;row++)
                    {
                        var board=focus<0||focus==Board?Sample(Board,row):MotionFrame.Rest;
                        float y=(style.Lift(time,row,s,board,reduced)+directed.Lift(row,s==1))*.53f;
                        if(row==1)lift=y;
                        for(int col=0;col<4;col++)
                        {
                            var at=new Vector2(57+s*260+col*62,105+row*39-y);
                            Box(at,60,37,Alpha(Color.Lerp(Deck,c,.12f+.12f*board.Glow),board.Alpha));
                            if(Directing && direction!=StageCue.Push && Right==(s==1) &&
                                row==(Cell>>2) && col==(Right?3-(Cell&3):Cell&3))Gem(at,9,Snow);
                            Box(at+Vector2.up*17,60,2,Alpha(c,(row==3?1:.3f)*board.Alpha));
                        }
                    }
                    if(s==0)hero=Unit(s,lift);else enemy=Unit(s,lift);
                }
                Slash(hero,enemy,age,1);Slash(hero,enemy,age-SecondHit,-1);
                if(Active(Parry))
                {
                    var f=Sample(Parry);
                    for(int i=0;i<24;i++)
                    {
                        float a=i*PI/12;
                        var pos=hero+new Vector2(Cos(a),Sin(a))*Min(92,33*f.Scale);
                        Gem(pos,4,Alpha(Blue,f.Alpha));
                    }
                    Burst(hero,(time-start[Parry])/Length(Parry),Blue,15);
                }
                for(int i=0;i<5;i++)Box(new Vector2(51+i*30,271),27,11,i==0||i==1&&time>=start[Point]+Length(Point)?Blue:Deck);
                if(Active(Point))
                {
                    var f=Sample(Point);
                    var pos=style.PointPath(hero*2,new Vector2(162,542),f,reduced)*.5f;
                    Gem(pos,14*f.Scale,Blue);Gem(pos,6*f.Scale,Snow);
                }
                if(Active(Opening))
                {
                    var f=Sample(Opening);
                    Title(StageStyle.SceneName(style.scene),center+new Vector2(0,f.Y*.53f),Clamp(f.Scale,.25f,2),f.Alpha);
                }
                if(time>=start[Result])
                {
                    var f=Sample(Result);
                    Title("区域肃清",center,Clamp(f.Scale,.25f,2),f.Alpha);
                }
                if(focus==Scene)
                {
                    var f=Sample(Scene);
                    Box(new Vector2(0,153),560*f.Alpha,320,Deck);
                    Box(new Vector2(560,153),560*f.Alpha,320,Deck);
                }
                if(focus>=Deal&&!Directing)SceneCards(focus);
            }
            finally {GUI.matrix=matrix;GUI.EndGroup();}
        }
    }
}
