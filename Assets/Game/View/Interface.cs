using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.TextAnchor;
using static Neon.Ink;

namespace Neon
{
    public enum Page { Title, Field, Pause, Manual, Deck, Tune, Trim }
    public enum Hotspot { None, Pause, Deck, First, Second, Shuffle, Warning, Reset }
    // Buttons publish an index. Only the controller is allowed to execute it.
    public sealed partial class Interface
    {
        readonly Ink p;
        readonly Arena arena;
        public int Hover {get; private set;}
        public int Cursor;
        float t;
        public static readonly string[] RelicNames={"储电环","增幅刃","纳米芯","校准镜"};
        public static readonly string[] RelicHints={"能量回复速度提高 40%","刀击伤害提高 40%","每次击杀回复 10 点生命","每发子弹伤害提高 4"};
        public Interface(Ink ink,Arena arena){p=ink;this.arena=arena;}
        void Caption(string s,float x,float y,int size=18,Color? c=null,TextAnchor anchor=MiddleLeft,bool bold=false)
            =>p.Text(s,x,y,size,c??Navy,anchor,bold);
        void Key(string label,float x,float y,float w=38)
        {
            p.Box(x,y-15,w,30,1.7f,Navy);Caption(label,x+w/2,y,16,Navy,MiddleCenter,true);
        }
        public void Begin(float time,int cursor){t=time;Hover=-1;Cursor=cursor;}
        bool Hot(int index,float x,float y,float w,float h)
        {
            if(new Rect(x,y,w,h).Contains(p.Pointer))Hover=index;
            return Hover==index||Cursor==index;
        }
        void Button(int i,string name,float x,float y,float w=340,float h=64)
        {
            var on=Hot(i,x,y,w,h);
            p.Rect(x,y,w,h,on?Navy:Paper);p.Box(x,y,w,h,2,Navy);
            p.Rect(x+8,y+8,5,h-16,on?Mint:Alpha(Navy,.12f));
            Caption(name,x+30,y+h/2,22,on?Paper:Navy,MiddleLeft,true);
            var v=new Vector2(x+w-36,y+h*.5f);var c=on?Mint:Navy;
            p.Line(v-Vector2.right*12,v+Vector2.right*10,2.5f,c);
            p.Line(v+new Vector2(3,-7),v+Vector2.right*10,2.5f,c);
            p.Line(v+new Vector2(3,7),v+Vector2.right*10,2.5f,c);
        }
        void Emblem(float x,float y,float s)
        {
            p.Diamond(new Vector2(x,y),s,Navy);p.Diamond(new Vector2(x,y),s*.68f,Paper);
            p.Diamond(new Vector2(x,y),s*.38f,Teal);
            p.Line(new Vector2(x-1.3f*s,y+.5f*s),new Vector2(x+1.3f*s,y-.5f*s),s*.12f,Teal);
        }
        void Frame(string title,string hint)
        {
            Emblem(103,103,29);Caption("NEON   /   RELAY",151,103,20,Navy,MiddleLeft,true);
            Caption("N R    +    0 4",1500,103,16,Soft,MiddleRight,true);
            p.Rect(87,150,1426,2,Navy);
            Caption(title,132,237,54,Navy,MiddleLeft,true);
            Caption(hint,1464,239,23,Soft,MiddleRight);
            Caption("方向键选择     /     Enter 确认     /     鼠标点选",96,811,18,Soft);
        }
        public void Title(bool muted)
        {
            var center=new Vector2(1110,433);
            p.Disc(center,312,Alpha(Paper,.94f));
            p.Ring(center,334,1.4f,Alpha(Teal,.55f));p.Ring(center,301,1.7f,Navy);
            p.Arc(center,314,6,t*.25f,t*.25f+1.18f,Red);
            for(int i=0;i<96;i++)
            {
                float a=i*PI/48;
                p.Line(center+Polar(a,302),center+Polar(a,i%8==0?322:309),i%8==0?2.7f:1.1f,Navy);
            }
            p.Disc(center+Polar(t*.25f+1.18f,314),8,Red);
            p.Disc(center+new Vector2(100,-110),112,Rgb(0xff5b41));
            for(int j=0;j<7;j++)p.Rect(center.x-56,center.y-60+j*13,288,1+j*.9f,Paper);
            for(int i=0;i<3;i++)
            {
                float a=2.0944f*i-t*.22f;var v=center+Polar(a,260);
                p.Diamond(v,15,Navy);p.Diamond(v,8,Paper);
                p.Line(center+Polar(a,232),center+Polar(a,242),2,Navy);
            }
            arena.Avatar(center+new Vector2(-5,Sin(t*2)*10),4.7f,t*.6f,Navy,false,Sin(t*2)*.13f,0);
            Caption("04     /     PHASE  SHIFT",center.x,center.y+185,16,Teal,MiddleCenter,true);
            Emblem(155,124,28);Caption("N E O N   /   R E L A Y",201,124,21,Navy,MiddleLeft,true);
            p.Rect(128,197,105,8,Teal);p.Rect(243,197,22,8,Red);
            Caption("霓虹断层",119,300,116,Navy,MiddleLeft,true);
            Caption("N E O N    R E L A Y",130,403,38,Teal,MiddleLeft,true);
            Button(0,"开始突围",130,504,430,72);
            Button(1,"训练场",130,590,430,64);
            Button(2,"操作手册",130,668,430,64);
            Caption("↑ ↓   选择      ENTER   确认      ESC   退出",130,814,17,Soft,MiddleLeft,true);
            Caption(muted?"M   音效已关":"M   音效已开",1480,814,17,Soft,MiddleRight,true);
        }
        public void Manual()
        {
            Frame("操作手册","向右突破四处节点，击破天枢核心");
            string[] commands={"WASD","空格","J","K","U / I","R","Tab","Esc"};
            string[] titles={"逐格移动","冲刺","近战连斩","远程连射","双槽技能","提前洗牌","查看牌组","暂停"};
            string[] notes={"方向键也可移动。蓝绿短线标注前两列，深灰叉号为损坏地块。",
                "方向 + 空格冲刺。预警末段出现菱形时起步，完美闪避返还能量和冷却。",
                "连续轻按三次。站在前两列可贯穿整行，第三刀扫到相邻行。命中时回能。",
                "按住持续射击，仅命中同行首个敌人。移动后仍可开火。",
                "出牌后从队列补位。完美闪避两次后，下一张牌免费且效果增强。",
                "出牌后可重洗全部卡牌。洗牌期间仍可走位、挥刀和射击。",
                "暂停战斗并查看牌组和已装配模块。再按一次返回。",
                "可选择练习速度。训练场中按 T 可重置假人，按 M 切换音效。"};
            for(int i=0;i<8;i++)
            {
                float y=335+i*54;
                Key(commands[i],148,y,106);Caption(titles[i],290,y,21,Teal,MiddleLeft,true);
                Caption(notes[i],480,y,20);p.Rect(145,y+26,1308,1,Rgb(0xc2cdca));
            }
            Button(0,"返回",1196,778,255,62);
        }
        public void Pause(Run run,bool slow)
        {
            Frame("暂停",run.Zone);
            Button(0,run.Stage==Stage.Battle?"继续战斗":"继续",138,335,402);Button(1,"操作手册",138,412,402);
            Button(2,slow?"切换到标准速度":"切换到练习速度  × 0.75",138,489,402);
            Button(3,"返回标题",138,566,402);
            Caption("本次突围",806,365,28,Navy,MiddleLeft,true);
            Caption("累计伤害     "+run.TotalDamage,806,440,25);
            Caption("完美闪避     "+run.Perfects,806,498,25);
            Caption("战斗时长     "+run.Elapsed.ToString("0.0")+" s",806,556,25);
            Caption("返回标题将结束本局。",140,699,18,Soft);
        }
        public void End(Run run)
        {
            bool won=run.Stage==Stage.Victory;
            Frame(won?"突围成功":"信号中断",run.Zone+"    /    "+(run.Index+1).ToString("00"));
            string[] labels={"总伤害","击破","完美闪避","战斗时间","刀击","出牌"};
            int[] scores={run.TotalDamage,run.Kills,run.Perfects,RoundToInt(run.Elapsed),run.Slashes,run.Casts};
            for(int i=0;i<6;i++)
            {
                float x=148+(i%3)*459,y=337+i/3*142;
                Caption(labels[i],x,y,21,Soft);Caption(scores[i]+(i==3?" s":""),x,y+63,52,i==2?Teal:Navy,MiddleLeft,true);
            }
            Button(0,"重新突围",148,667,370);Button(1,"返回标题",548,667,370);
            if(!won)Caption("前压连斩能回能，完美闪避能重置冲刺。",955,700,20,Soft);
        }
        void Icon(Skill s,Vector2 v,float r,Color c)
        {
            if(s.icon){p.Sprite(s.icon,v,r*2,Color.white);return;}
            if(s.beats.Count==0||s.beats[0]==null)return;
            var beat=s.beats[0];
            Vector2 u=Vector2.up*r,w=Vector2.right*r;
            switch(beat.cue)
            {
                case Cue.Slash:
                    p.Tri(v-w*.78f+u*.9f,v+w-u*.84f,v+w*.18f,c);
                    p.Tri(v-w,v+w*.48f-u,v-w*.42f,c);break;
                case Cue.Ward:
                    p.Quad(v-w*.82f-u*.65f,v-u,v+w*.82f-u*.65f,v+u,c);
                    p.Diamond(v-u*.24f,r*.28f,Navy);break;
                case Cue.Thunder:
                    p.Tri(v-w*.75f,v+w*.65f-u,v+w*.2f+u*.2f,c);
                    p.Tri(v+w*.75f,v-w*.58f+u,v-w*.2f-u*.24f,c);break;
                case Cue.Dash:case Cue.Laser:
                    for(int j=-1;j<=1;j++)p.Line(v-w*.87f+u*j*.4f,v+w*(1-Abs(j)*.4f)+u*j*.4f,3,c);
                    break;
                case Cue.Drone:p.Ring(v,r*.76f,3,c);p.Diamond(v,r*.45f,c);break;
                case Cue.Ember:p.Tri(v-u,v+w*.87f+u*.74f,v-w*.87f+u*.74f,c);p.Disc(v+u*.3f,r*.26f,Navy);break;
                default:p.Diamond(v,r,c);p.Disc(v,r*.44f,Navy);break;
            }
        }
        static readonly Rect[] controls={
            default,new(1415,61,116,54),new(1297,61,116,54),
            new(509,706,293,100),new(818,706,293,100),new(1356,754,140,52),
            new(1161,836,181,49),new(1355,836,123,49)
        };
        public static Hotspot Control(Vector2 pt,bool training)
        {
            for(int i=1;i<(training?controls.Length:6);i++)
                if(controls[i].Contains(pt))return (Hotspot)i;
            return Hotspot.None;
        }
        public void Hud(Run run,bool slow,bool muted,bool overBoard,bool enemy)
        {
            var b=run.Battle;
            Emblem(102,84,25);Caption("霓虹断层",145,80,30,Navy,MiddleLeft,true);
            Caption("N E O N    R E L A Y",147,116,13,Soft,MiddleLeft,true);
            Caption(run.Zone,800,76,28,Navy,MiddleCenter,true);
            for(int i=0;i<4;i++)
            {
                if(i>0)p.Rect(702+i*39,118,35,2,Soft);
                p.Diamond(new Vector2(741+i*39,119),i==run.Index?9:5,i<=run.Index?Teal:Soft);
            }
            Caption((slow?"×0.75   ":"")+(muted?"M 静音":""),1272,87,18,Soft,MiddleRight,true);
            Caption("TAB 牌组",1355,87,18,Soft,MiddleCenter,true);
            Caption("ESC 暂停",1473,87,18,Soft,MiddleCenter,true);
            p.Rect(86,151,1428,1.5f,Navy);
            Caption("01    /    你的区域",119,172,18,Teal,MiddleLeft,true);
            Caption(b.Front?"前排   ·   贯穿":"后排   ·   短斩",750,172,18,Teal,MiddleRight,true);
            string enemyName="";int count=0;
            foreach(var e in b.Foes)if(e.Alive){count++;enemyName=run.Book.enemies[e.Kind].title+(e.Enraged?"   /   狂暴":"");}
            Caption("02    /    "+(count==1?enemyName:"敌方区域"),850,172,18,Red,MiddleLeft,true);
            if(run.Index==3)
            {
                var boss=b.Foes[0];p.Rect(1115,168,230,8,Rgb(0xe8d4cd));p.Rect(1115,168,230f*boss.Hp/boss.MaxHp,8,Red);
                Caption(boss.Hp.ToString(),1481,172,18,Navy,MiddleRight,true);
            }
            else Caption(run.Training?"伤害  "+run.TotalDamage+"     完美闪避  "+run.Perfects:"目标    ×  "+count,1481,172,17,Soft,MiddleRight,true);
            p.Rect(85,690,1430,133,Navy);
            Caption("生命",116,724,17,Paper,MiddleLeft,true);Caption(run.Hp+" / "+run.MaxHp,186,722,22,Paper,MiddleLeft,true);
            Caption("护盾 "+b.Shield,480,723,16,Mint,MiddleRight,true);
            p.Rect(117,747,362,8,Rgb(0x3b4857));p.Rect(117,747,362f*Clamp01((float)run.Hp/run.MaxHp),8,b.PlayerFlash>0?Red:Paper);
            Caption("能量",116,788,17,Paper,MiddleLeft,true);Caption(FloorToInt(b.Energy).ToString(),186,787,23,Mint,MiddleLeft,true);
            int limit=b.EnergyLimit;
            for(int j=0;j<Min(limit,24);j++)
            {
                float w=255f/Min(limit,24);
                p.Rect(224+j*w,781,w-3,13,Rgb(0x394a58));
                p.Rect(224+j*w,781,(w-3)*Clamp01(b.Energy*Min(limit,24)/limit-j),13,Mint);
            }
            for(int i=0;i<2;i++)
            {
                float x=509+i*309;
                var card=b.Hand[i];var s=card?.Data;
                var c=s==null?Soft:b.Ready?Amber:s.tint;
                if(card!=null&&b.Energy<b.Cost(card))c=Color.Lerp(c,Soft,.68f);
                p.Rect(x,706,293,100,Rgb(0x1c2c40));p.Rect(x,706,293,3,c);
                Caption(i==0?"U":"I",x+18,733,18,Paper,MiddleLeft,true);
                if(card==null)
                {
                    Caption(b.ShuffleLeft>0?"洗牌中":"空槽",x+148,749,21,Paper,MiddleCenter,true);
                    if(b.ShuffleLeft>0)p.Rect(x+34,778,225*(1-b.ShuffleLeft/Max(.01f,b.Tuning.shuffle)),4,Mint);
                    continue;
                }
                Icon(s,new Vector2(x+58,760),22,c);
                Caption(Short(s.title,7)+(card.Upgraded?"+":""),x+94,741,22,Paper,MiddleLeft,true);
                Caption(b.Cost(card).ToString(),x+272,740,22,c,MiddleRight,true);
                Caption(Summary(card),x+94,778,16,c,MiddleLeft,true);
            }
            Caption("冲刺",1150,731,18,Paper,MiddleLeft,true);
            p.Rect(1213,726,120,8,Soft);p.Rect(1213,726,120*(1-b.DashLeft/Max(.05f,b.Tuning.dashCooldown)),8,Mint);
            for(int i=0;i<2;i++)p.Diamond(new Vector2(1412+i*33,731),10,i<b.Flow?Amber:Soft);
            Caption(b.Ready?"增幅就绪":("待抽 "+b.Queue.Count+"    /    已用 "+b.Spent),1150,780,18,b.Ready?Amber:Paper);
            Caption("R 洗牌",1468,781,17,Paper,MiddleRight,true);
            string help=overBoard?(enemy?"敌方区域     左键   挥刀        按住右键   连射        瞄准方向取决于自身所在行":
                "己方区域     左键   朝此处移一格        右键   向此处冲刺        点按手牌可出牌"):
                "WASD   移动       SPACE   冲刺       J   三段斩       K   连射       U / I   出牌       R   洗牌";
            Caption(help,run.Training?628:800,861,18,Soft,MiddleCenter,true);
            if(run.Training)
            {
                Caption("G   预警练习",1251,861,18,Teal,MiddleCenter,true);
                Caption("T   重置",1416,861,18,Teal,MiddleCenter,true);
            }
            var hover=Control(p.Pointer,run.Training);
            if(hover!=Hotspot.None)
            {
                Rect h=controls[(int)hover];
                p.Rect(h.x+12,h.yMax-5,h.width-24,3,h.y>700&&h.y<820?Mint:Teal);
            }
            if(b.Cleared)Caption("区 域 已 清 除",800,420,36,Navy,MiddleCenter,true);
        }
        static string Short(string s,int limit)=>s==null?"":s.Length<=limit?s:s.Substring(0,limit-1)+"…";
        static string Summary(Card card)
        {
            if(card.Data.beats.Count==0||card.Data.beats[0]==null)return "";
            var beat=card.Data.beats[0];
            string area=beat.aim switch {Aim.Row=>"同行贯穿",Aim.Cross=>"对应十字",Aim.First=>"同行首个",
                Aim.All=>"全体",Aim.Nearest=>"自动追击",Aim.Mask=>"指定区域",Aim.AdjacentRows=>"上下邻排",_=>"自身"};
            string action=beat.effect switch {Effect.Shield=>"盾",Effect.Heal=>"回复",Effect.Burn=>"点燃",Effect.Summon=>"召唤",Effect.Move=>"位移",_=>""};
            return area+"  "+action+card.Scale(beat.power)+(card.Data.beats.Count>1?"  +":"");
        }
    }
}
