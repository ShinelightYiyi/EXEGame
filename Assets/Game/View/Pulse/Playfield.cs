using UnityEngine;
using Neon.MotionLab;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        readonly Ink p;
        readonly Characters actors;
        readonly BattleLens lens=new();
        readonly Night night;
        readonly MotionPlayer motion;
        readonly StageStyles styles;
        readonly StageDirector directions;
        public StageStyle Style {get; private set;}
        public void UseStage(StageScene scene)
        {
            if(Style!=null&&Style.scene!=scene)ClearSequence();
            Style=styles[scene];
        }
        /// <summary>Play an authored semantic or a custom clip and sample its handle in Animations.</summary>
        public int PlayCue(string semantic,float delay=0,float strength=1,float speed=1)
            =>motion.Play(Style.Id(semantic),delay,strength,speed);
        public float CueDuration(string semantic)=>motion.Duration(Style.Id(semantic));
        readonly MotionFrame[] rows=new MotionFrame[4];
        readonly float[] height=new float[8];
        readonly int[] attackHeat=new int[32];
        readonly Color[] heatColor=new Color[32];
        internal ScreenData Screen { private get; set; }
        Fight match;
        int side,board,opening,result,punch;
        float t;
        public int Ready=>opening;
        public int Result=>result;
        public ImpactMix Effects { get; set; }=new();
        public bool Reduced=>motion.ReducedMotion;
        public Playfield(Ink ink,MotionPlayer player)
        {
            p=ink; motion=player; actors=new Characters(p);night=new Night(p);
            directions=new StageDirector(player);
            styles=StageStyleLibrary.Load(player);
            UseStage(StageScene.Skyline);
        }
        public void Begin(Fight fight,int local,bool immediate=false)
        {
            ClearSequence();
            // Seeking while paused advances no motion clocks. Free only this
            // field's handles, leaving caller-owned cues and menus untouched.
            foreach(var item in particles)motion.Stop(item.Handle);
            foreach(var item in supportFx)motion.Stop(item.Handle);
            motion.Stop(punch);motion.Stop(result);motion.Stop(opening);motion.Stop(board);
            supportFx.Clear();watched=null;
            skipBattleTake=immediate;
            directions.Reset(true);
            match=fight;side=local;
            UseStage(fight.Duel?StageScene.Duel:fight.Training?StageScene.Practice:(StageScene)(Screen?.Sector??0));
            lens.ResetPose();t=0;result=punch=0;
            lastPunch=-1;contactStrength=0;
            particles.Clear();System.Array.Clear(attackHeat,0,attackHeat.Length);
            actors.Prime(fight);
            WatchSupport();
            RestoreSummons();
            board=PlayCue(MotionIds.Board);
            opening=PlayCue(MotionIds.Opening);
            if(immediate){motion.Skip(board);motion.Skip(opening);}
            else StartJourneySequence(false);
        }
        public Vector2 FinishPoint
        {
            get
            {
                foreach(var u in match.Units)
                    if(!u.Alive&&u.HitAt==match.Tick)return Floor(u.Cell,u.Side!=side,21);
                return new Vector2(800,400);
            }
        }
        public void Settle()
        {
            ClearSequence();
            directions.Reset();
            result=PlayCue(MotionIds.Result);
            StartJourneySequence(true);
        }

        /// <summary>Cell is local to a side (0..15). Right is the side drawn on the right.</summary>
        public int Direct(StageCue cue,int cell=0,bool right=false,float seconds=0,
            float strength=1,float delay=0,string motionId=null)=>
            match==null || result!=0 ? 0 : directions.Play(Style,cue,cell,right,seconds,strength,delay,motionId);
        public bool IsDirecting(int handle)=>directions.Active(handle);
        public bool CancelDirection(int handle,bool immediate=false)=>directions.Cancel(handle,immediate);
        public void ResetDirections(bool immediate=false)=>directions.Reset(immediate);

        void DirectFinisher(Notice e,bool right)
        {
            if(e.Hit?.Cast?.Action!=Act.Finish || Style.skipAutoDirection || Reduced || match.Duel)return;
            // Frame the caster only. No movement during the upcoming guard window,
            // even when an unrelated strike is already on its way.
            float seconds=.36f;
            foreach(var pending in match.Pending)
                if(pending.Attack)
                    seconds=Min(seconds,(pending.At-match.Tick-match.Rules.perfectTicks-4)/(float)Fight.Hz);
            if(seconds<.18f)return;
            Direct(StageCue.Focus,e.Cell,right,seconds,.68f);
            Direct(StageCue.Push,seconds:seconds,strength:.65f);
        }
        static int Mirror(int cell,bool right)=>right?cell^3:cell;
        static Vector2 Home(int cell,bool right)=>Pos(Mirror(cell,right),right);
        float Lift(int cell,bool right)=>height[(right?4:0)+Board.Y(cell)];
        Vector2 Floor(int cell,bool right,float extra=0)=>lens.Ground(Home(cell,right),Lift(cell,right)+extra);
        float Travel(Unit u)
        {
            if(!u.Moving||Reduced)return 0;
            float k=Clamp01((float)(match.Tick-u.Depart)/Max(1,u.Arrival-u.Depart));
            // Occupancy changes on arrival. A brief dash wind-up avoids appearing
            // to stand on the destination while still vulnerable at the start.
            return SmoothStep(0,1,u.Dashing?(k-.13f)/.87f:k);
        }
        Vector2 Anchor(Unit u)
        {
            bool right=u.Side!=side;
            Vector2 feet=Floor(u.Cell,right,-14);
            if(!u.Moving||Reduced)return feet;
            float k=Travel(u);
            return Vector2.Lerp(feet,Floor(u.Destination,right,-14),k)+Vector2.down*(Sin(k*PI)*(u.Dashing?8:4));
        }
        float Depth(Unit u)=>Lerp(Board.Y(u.Cell),Board.Y(u.Destination),Travel(u));
        float UnitScale(Unit u)=>lens.Scale(257+108*Depth(u))*Style.actorScale;
        public int Pick(Vector2 pixel,out bool right)
        {
            right=pixel.x>=lens.Ground(new Vector2(800,410)).x;
            for(int row=3;row>=0;row--)
            {
                float gap=Lift(4*row,right);
                // A height offset in projective space changes apparent scale.
                // Invert the same four corners used to draw each row.
                Vector2 tl=lens.Ground(new(right?830:170,203+108*row),gap);
                Vector2 bl=lens.Ground(new(right?830:170,311+108*row),gap);
                float k=(pixel.y-tl.y)/(bl.y-tl.y);
                if(k<0||k>=1)continue;
                float x=Lerp(tl.x,bl.x,k);
                float scale=Lerp(lens.Scale(203+108*row),lens.Scale(311+108*row),k);
                int col=FloorToInt((pixel.x-x)/(150*scale));
                if(col>=0&&col<4)return Mirror(4*row+col,right);
            }
            return -1;
        }

        public void Render(float dt,int sector,int hover=-1,bool other=false,int preview=0)
        {
            if(match==null)return;
            t+=dt;
            ApplyContact();
            var camera=motion.Sample(punch);
            var exit=motion.Sample(result);
            var f=match.Book.feel;
            Vector2 shake=new(Sin(170*t),Cos(137*t)*.55f);
            var me=match.Units[side];
            var at=Home(me.Cell,false);
            if(me.Moving)at=Vector2.Lerp(at,Home(me.Destination,false),Travel(me));
            AdvanceSequence(dt);
            var direction=directions.Tick(dt);
            lens.Pose(f,at,dt,Vector2.ClampMagnitude(shake*camera.Shake*(f.shake/3.5f)*Effects.Shake,Style.shakeLimit),
                camera.Zoom*exit.Zoom,Reduced,direction.Pan,direction.ZoomDelta,Effects.Zoom,Effects.Light);
            night.Draw(Reduced?0:t,sector,lens.Horizon);
            for(int y=0;y<4;y++)
            {
                var frame=rows[y]=motion.Sample(board,y);
                for(int s=0;s<2;s++)
                    height[y+s*4]=Style.Lift(t,y,s,frame,Reduced)+direction.Lift(y,s==1);
            }
            FloorPanels(hover,other,preview);
            DrawSequenceRails();
            DrawPhaseArt();
            EnemyPlans();
            Warnings();
            p.Plane(null);
            DrawPaths();
            for(int row=0;row<4;row++)
                foreach(var u in match.Units)
                {
                    if(!u.Alive||RoundToInt(Depth(u))!=row)continue;
                    actors.Draw(match,u,Anchor(u),u.Side!=side,t,UnitScale(u),Reduced,Effects);
                }
            DrawEffects(dt);
            // Health and timing cues must survive later actors, trails and flares.
            foreach(var u in match.Units)
                if(u.Alive)ActorReadout(u,Anchor(u),UnitScale(u));
            WarningStamps();
            p.Plane(lens);p.Composite();
        }
        void FloorPanels(int hover,bool other,int preview)
        {
            var dark=Rgb(0x0a111c);
            for(int s=0;s<2;s++)
            {
                bool right=s==1;
                float start=right?830:170;
                Color accent=right?Style.enemyColor:Style.heroColor;
                float bottom=Lift(12,right);
                Vector2 center=lens.Ground(new(start+300,635),bottom-48);
                p.Ellipse(center,350,31,Alpha(Void,.62f));
                p.Plane(lens,bottom-48);
                p.Rect(start+6,605,588,30,dark);
                for(int c=0;c<4;c++)
                {
                    float x=start+c*150;
                    p.Plane(null);
                    Vector2 l=lens.Ground(new(x+2,634),bottom),r=lens.Ground(new(x+148,634),bottom);
                    p.Quad(l,r,r+new Vector2(-8,44),l+new Vector2(8,44),Rgb(0x070e18));
                    p.Quad(l+new Vector2(4,3),r+new Vector2(-4,3),r+new Vector2(-10,32),l+new Vector2(10,32),Rgb(0x223044));
                    p.Rect(l.x+20,l.y+12,r.x-l.x-40,11,dark);
                    p.Rect(l.x+24,l.y+14,(r.x-l.x-48)*.62f,3,Alpha(accent,.72f));
                    for(int k=0;k<4;k++)p.Rect(r.x-28-k*6,l.y+14,3,6,Rule);
                    p.Rect(l.x+14,l.y+35,r.x-l.x-28,2,Alpha(accent,.52f));
                }
                for(int row=0;row<4;row++)
                {
                    var frame=rows[row]; float y=203+row*108, lift=height[s*4+row];
                    p.Plane(lens,lift-10);
                    p.Rect(start-3,y,606,109,dark);
                    p.Height(lift);
                    p.Rect(start-3,y,606,108,dark);
                    p.Rect(start-4,y,608,2,Alpha(accent,.6f));
                    p.Rect(start-3,y+2,606,106,Rgb(0x536078));
                    for(int col=0;col<4;col++)
                    {
                        float x=start+col*150;
                        int cell=Mirror(Board.At(col,row),right);
                        bool selected=cell==hover&&right==other;
                        bool range=right&&Board.Has(preview,cell);
                        int age=match.Tick-attackHeat[cell+16*s];
                        float pressure=attackHeat[cell+16*s]==0||Reduced?0:Clamp01(1-age/28f)*Effects.Light;
                        Color tint=Color.Lerp(Rgb(0x202c3e),accent,.042f+(col+row)%2*.015f);
                        Color c=Color.Lerp(dark,tint,frame.Alpha);
                        p.Rect(x,y,150,108,dark);
                        p.Rect(x+1,y+1,148,105,Alpha(Rule,.92f));
                        p.Gradient(x+2,y+2,146,102,c,Color.Lerp(c,Void,.26f));
                        p.Rect(x+2,y+2,146,1,Alpha(Fog,.24f));
                        p.Rect(x+4,y+5,142,96,Alpha(accent,.012f+frame.Glow*.23f));
                        if(pressure>0)p.Rect(x+4,y+5,142,96,Alpha(heatColor[cell+16*s],pressure*.19f));
                        if(selected||range)p.Box(x+5,y+5,140,96,2.5f,Alpha(selected?Snow:accent,.72f));
                        p.Rect(x+70,y+53,10,1,Alpha(Fog,.23f));p.Rect(x+74,y+49,1,10,Alpha(Fog,.23f));
                        p.Rect(x+9,y+9,9,1,Rule);p.Rect(x+9,y+9,1,9,Rule);
                        p.Rect(x+132,y+96,9,1,Rule);p.Rect(x+140,y+88,1,9,Rule);
                        p.Rect(x+13,y+95,13,2,Alpha(accent,.55f));
                        if((right?3-col:col)>=2)p.Rect(x+30,y+95,6,2,Alpha(accent,.55f));
                        if(row==3)p.Rect(x,y+105,149,3,accent);
                        if(row==0)p.Rect(x,y-1,149,3,accent);
                    }
                    p.Rect(start-4,y,3,107,Alpha(accent,.84f));p.Rect(start+601,y,3,107,Alpha(accent,.84f));
                    p.Plane(null);
                    var marker=lens.Ground(new(right?1452:148,y+54),lift);
                    p.Rect(marker.x-16,marker.y-12,32,24,Alpha(Void,.75f));
                    p.Text("0"+(row+1),marker.x,marker.y,14,Fog,TextAnchor.MiddleCenter,true);
                }
            }
            foreach(var obstacle in match.Walls)
            {
                bool right=obstacle.Side!=side;
                var center=Home(obstacle.Cell,right);
                p.Plane(lens,Lift(obstacle.Cell,right)+2);
                p.Rect(center.x-70,center.y-49,140,98,Alpha(Dust,.32f));
                for(int i=-3;i<=3;i++)p.Line(center+new Vector2(i*14-20,38),center+new Vector2(i*14+20,-38),7,Dust);
            }
            p.Plane(null);
        }
    }
}
