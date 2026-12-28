using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using Neon.MotionLab;

namespace Neon.Pulse
{
    // View-only hit regions are enumerated in draw order. Keyboard focus uses
    // the same order. Activation always goes back through the controller.
    public sealed partial class PulseUI
    {
        readonly Ink p;
        readonly MotionPlayer motion;
        readonly Night night;
        readonly Characters portrait;
        readonly Playfield field;
        readonly Fight poster;
        readonly int[] draws=new int[2],hover=new int[48];
        readonly float[] heat=new float[48];
        readonly ScreenData d;
        public readonly MenuFocus Navigation=new();
        int deal, confirm, chosen=-1, last=-1;
        float dt;
        const TextAnchor C=TextAnchor.MiddleCenter,L=TextAnchor.MiddleLeft,R=TextAnchor.MiddleRight;
        public int Count {get;private set;}
        public int Over {get;private set;}=-1;
        public int Selected=>d.Mouse?Over:d.Cursor;
        public int ConfirmHandle=>confirm;
        public bool Reduced=>motion.ReducedMotion;
        float Time=>Reduced?0:d.Clock;
        public PulseUI(Ink ink,MotionPlayer player,Playfield stage,ScreenData data)
        {
            p=ink;motion=player;d=data;field=stage;
            field.Screen=d;
            night=new Night(ink);portrait=new Characters(ink);
            poster=new Fight(d.Book,47,true);
            poster.AddHero(0,6);poster.AddEnemy(3,6);
        }
        public void Enter()
        {
            StartMenu();last=-1; chosen=-1;confirm=0;
            System.Array.Clear(heat,0,heat.Length); System.Array.Clear(hover,0,hover.Length);
            if(d.Page is Panel.Loot or Panel.Presets or Panel.Route or Panel.Versus or Panel.Result or Panel.Recap)
                deal=field.PlayCue(MotionIds.Deal);
        }
        public void Confirm(int slot){chosen=slot;confirm=field.PlayCue(MotionIds.Confirm);}
        public void DrawCard(int slot){draws[slot]=field.PlayCue(MotionIds.Draw);}
        void Label(string s,float x,float y,int size,Color c,TextAnchor anchor=L,bool bold=false)
            =>p.Text(s,x,y,size,c,anchor,bold);
        void RuleLine(float x,float y,float w)=>p.Rect(x,y,w,1,Alpha(Dust,.34f));
        void PanelCut(float x,float y,float w,float h,Color fill,float k=12)
        {
            p.Quad(new(x,y),new(x+w-k,y),new(x+w-k,y+h),new(x,y+h),fill);
            p.Quad(new(x+w-k,y),new(x+w,y+k),new(x+w,y+h),new(x+w-k,y+h),fill);
        }
        bool Hit(float x,float y,float w,float h,out float f)
        {
            int id=Count++;
            var bounds=new Rect(x,y,w,h);
            Navigation.Add(bounds);
            if(d.Mouse&&bounds.Contains(p.LayerPointer))Over=id;
            // Combat hotkeys dispatch directly. A menu cursor left at zero
            // does not mean that the first hand slot is under the pointer.
            bool active=Selected==id&&(d.Page!=Panel.Field||d.Mouse);
            if(active)GuideFocus(bounds);
            int index=id%heat.Length;
            heat[index]=MoveTowards(heat[index],active?1:0,Reduced?1:dt*11);
            f=heat[index];
            return active;
        }
        void Button(string label,float x,float y,float w,float h=55,string tail="",bool primary=false,bool dim=false)
        {
            bool active=Hit(x,y,w,h,out float f);
            Color fill=Color.Lerp(primary?Blue:Deck,active?Snow:Rule,f);
            if(active && f<.6f)fill=Snow;
            Color text=active?Void:dim?Dust:Snow;
            PanelCut(x,y,w,h,fill);
            p.Rect(x,y,4,h,active?Blue:primary?Ice:Rule);
            Label(label,x+23+f*4,y+h*.5f,21,text,L,true);
            if(tail!="")Label(tail,x+w-24,y+h*.5f,16,active?Deep:primary?Snow:Dust,R,true);
        }
        void Mark(Vector2 c,float r,Color a)
        {
            p.Diamond(c,r,a);p.Diamond(c,r*.71f,Void);
            p.Diamond(c,r*.42f,Ice);
            p.Line(c+new Vector2(-1.31f,.66f)*r,c+new Vector2(1.31f,-.66f)*r,2.8f,Blue);
        }
        void Header(string title,string eyebrow,string note="")
        {
            Mark(new Vector2(101,89),27,Snow);
            Label(title,155,88,40,Snow,L,true);
            Label(eyebrow,1530,75,18,Ice,R,true);
            Label(note,1530,109,18,Fog,R);
            float edge=70+1460*(Reduced?1:entry.Progress);
            RuleLine(70,148,edge-70);
            if(entry.Glow>0)p.Diamond(new(edge,148),4,Alpha(Ice,Clamp01(entry.Glow)));
        }
        void Footer(string note="方向键选择     ENTER 确认     ESC 返回")
        {
            RuleLine(70,823,1460);
            Label("NEON  /  RELAY",70,855,15,Dust,L,true);
            Label(note,1530,855,17,Fog,R);
        }
        void Emblem(Skill card,float x,float y,float size)
        {
            if(card==null)return;
            if(card.icon)p.Sprite(card.icon,new(x,y),size,Snow);
            else Sigils.Draw(p,card,new(x,y),size,Time,Reduced);
        }
        public void Draw(float delta)
        {
            dt=delta;Over=-1;Count=0;sawFocus=false;Navigation.Clear();
            if(d.Page==Panel.Field)BattleHud();
            else if(d.Page==Panel.Response)ResponseMenu();
            else if(d.Page==Panel.Home){Title();FocusArt();}
            else
            {
                night.Draw(Time,d.Sector,Vector2.zero,true);
                p.Rect(-500,-500,2600,1900,Alpha(Void,.76f));
                OpenMenuLayer();
                switch(d.Page)
                {
                    case Panel.Resume:case Panel.ReplaceRun:ContinueRun();break;
                    case Panel.Presets:Presets();break;
                    case Panel.Briefing:Brief();break;
                    case Panel.Route:Routes();break;
                    case Panel.Loot:Rewards();break;
                    case Panel.Library:
                        if(d.Mode==Mode.Journey&&d.Shelf==Shelf.Replace)CompareDraft();
                        else Library();
                        break;
                    case Panel.DeckShelf:SavedDecks();break;
                    case Panel.Workshop:Shop();break;
                    case Panel.Recap:case Panel.Result:Summary();break;
                    case Panel.Versus:Versus();break;
                    case Panel.Connect:case Panel.Room:Room();break;
                    case Panel.Pairing:case Panel.Interval:case Panel.Loadout:Loadout();break;
                    case Panel.Practice:Practice();break;
                    case Panel.ReadingResult:ReadingResult();break;
                    case Panel.Guide:Guide();break;
                    case Panel.Bindings:Bindings();break;
                    case Panel.Mixer:Mixer();break;
                    default:Options();break;
                }
                FocusArt();p.EndLayer();
            }
            if(d.NoticeTime>0)
            {
                float w=Max(280,d.Notice.Length*20+72);
                float y=d.Page is Panel.Field or Panel.Response?657:787;
                float alpha=Clamp01(d.NoticeTime*6);
                p.Rect(800-w*.5f,y-22,w,44,Alpha(Void,alpha));p.Rect(800-w*.5f,y-22,4,44,Alpha(Crimson,alpha));
                Label(d.Notice,800,y,18,Alpha(Snow,alpha),C,true);
            }
            last=Selected;
        }

        public void Wipe(int handle)
        {
            if(!motion.IsPlaying(handle))return;
            var v=motion.Sample(handle);
            p.FadeLabels(1-Clamp01(v.Alpha*1.6f));
            if(Reduced){p.Rect(-500,-500,2600,1900,Alpha(Void,v.Alpha));return;}
            float edge=-300+1240*v.Alpha;
            for(int dir=-1;dir<=1;dir+=2)
            {
                float x=dir<0?edge:1600-edge;
                var a=new Vector2(x-90,-240);var b=new Vector2(x+90,1140);
                p.Quad(a,b,b+Vector2.right*dir*2000,a+Vector2.right*dir*2000,Void);
                p.Line(a,b,6,Alpha(dir<0?Blue:Crimson,v.Trail));
                p.Line(a+Vector2.right*dir*14,b+Vector2.right*dir*14,1.5f,Alpha(Fog,v.Trail));
            }
            Mark(new Vector2(800,450),27*Clamp01((v.Alpha-.84f)*6),Snow);
        }

        void Title()
        {
            night.Draw(Time,0,Vector2.zero,true);
            var c=new Vector2(1100,415+Sin(Time*1.15f)*9);
            for(int i=0;i<6;i++)p.Disc(c,225+25*i,Alpha(Ice,.022f));
            p.Ring(c,312,1,Alpha(Fog,.4f));
            p.Ring(c,276,1.3f,Alpha(Ice,.3f));
            p.Disc(c,239,Rgb(0xcfddec));
            p.Disc(c+new Vector2(-22,7),234,Rgb(0x24354e));
            for(int i=0;i<100;i++)
            {
                float a=i*PI*.02f+Time*.035f;
                p.Line(c+Polar(a,310),c+Polar(a,i%5==0?294:305),i%5==0?2:1,Alpha(Snow,.56f));
                if(i%20==0)p.Diamond(c+Polar(a,312),4,Ice);
            }
            for(int i=0;i<3;i++)
            {
                float a=Time*.16f+i*PI*.667f;
                p.Arc(c,285,5,a,a+.77f,i==1?Crimson:Ice);
            }
            for(int i=0;i<42;i++)
            {
                float r=195+Hash(111+i)*206;
                Vector2 at=c+Polar(i*2.41f+.048f*Time,r);
                var dir=Polar(-.51f,9+Hash(i)*55);
                p.Tri(at+dir,at-dir,at+Vector2.up*(2+5*Hash(i)),Alpha(i%6==0?Crimson:Ice,.54f));
            }
            p.Line(new(665,642),new(1555,161),1,Alpha(Snow,.6f));
            portrait.Draw(poster,poster.A,c+new Vector2(-24,196),false,Time,5.35f,Reduced);
            p.HorizontalFade(-900,-600,1390,2200,Alpha(Void,.72f),Alpha(Void,.52f));
            p.HorizontalFade(490,-600,480,2200,Alpha(Void,.52f),Alpha(Void,0));
            Mark(new(108,84),28,Snow);Label("N E O N     R E L A Y",158,84,20,Snow,L,true);
            float entrance=Reduced?1:1-Pow(1-Clamp01(d.Age/.46f),3);
            p.Group(new(92,276),new(-24*(1-entrance),0),1,entrance);
            Label("霓虹断层",91,237,104,Snow,L,true);
            p.Rect(98,315,53,6,Blue);p.Rect(156,315,11,6,Crimson);
            Label("读懂出手，打出反击。",185,318,24,Fog,L,true);
            p.EndGroup();
            string[] entries={"断层远征","双人对战","训练场","操作指南"};
            string[] hint={d.Saved!=null?"可继续   0"+(d.Saved.sector+1)+" / 04":d.HasSlot?"查看存档":"四战构筑","人机  /  同机  /  联机","格挡  /  试牌","战斗规则"};
            for(int i=0;i<4;i++)
            {
                float y=402+i*76;
                bool hot=Hit(96,y,490,66,out float f);
                float dx=Reduced?0:f*8;
                PanelCut(96+dx,y,490,66,hot?Snow:Alpha(Deep,.92f));
                p.Rect(96+dx,y,5,66,hot?Blue:Rule);
                Label("0"+(i+1),120+dx,y+33,17,hot?Blue:Dust,L,true);
                Label(entries[i],176+dx,y+32,26,hot?Void:Snow,L,true);
                Label(hint[i],557+dx,y+33,17,hot?Deep:Dust,R);
            }
            Button("设置",96,733,160,54);
            Button("退出",268,733,160,54);
            Label("V  2.0    /    SIGNAL",1512,73,16,Ice,R,true);
            Footer("方向键选择     ENTER 确认     M 静音");
        }
    }
}
