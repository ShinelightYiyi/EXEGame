using System;

namespace Neon
{
    public enum ActionKey { None, Move, Dash, Blade, CastA, CastB, Shuffle, Fire }
    public enum Motion { Idle, Step, Dash, Fire, Slash1, Slash2, Slash3, Hurt }
    public enum Signal { Step, Dash, Shot, Blade, Impact, Destroy, Warning, Danger, Hurt, Parry, Skill, Cast, Shuffle, Ready, Invalid, Rage, Clear }
    public readonly struct Feedback
    {
        public readonly Signal Kind;
        public readonly int Cell, Value, Area;
        public readonly Beat Beat;
        public readonly Skill Skill;
        public Feedback(Signal kind,int cell,int value=0,int area=0,Beat beat=null,Skill skill=null)
        {Kind=kind;Cell=cell;Value=value;Area=area;Beat=beat;Skill=skill;}
    }
    public static class Board
    {
        public static int At(int x,int y)=>x+4*y;
        public static int X(int i)=>i&3;
        public static int Y(int i)=>i>>2;
        public static int Row(int i)=>15<<(i&12);
        public static int Col(int i)=>0x1111<<X(i);
        public static bool Has(int mask,int i)=>i>=0&&i<16&&(mask&(1<<i))!=0;
        public static int Dist(int a,int b)=>Math.Abs(X(a)-X(b))+Math.Abs(Y(a)-Y(b));
        public static int Step(int i,int dx,int dy)
        {
            int x=X(i)+dx,y=Y(i)+dy;
            return x<0||x>3||y<0||y>3?i:At(x,y);
        }
        public static int Cross(int i)
        {
            int m=0;
            for(int j=0;j<16;j++)if(Dist(i,j)<=1)m|=1<<j;
            return m;
        }
    }

    public sealed class Enemy
    {
        public int Cell,Previous,Kind,Hp,MaxHp,Mask,Pattern,MarkPercent,BurnDamage;
        public float Wait,Windup,Left,Stun,Mark,Burn,BurnInterval,Flash,Move,Fire;
        public bool Evaded,Enraged;
        public bool Alive=>Hp>0;
        public float Charge=>Mask==0?0:1-Left/Windup;
        public Enemy(int kind,int cell,int health,float delay)
        { Kind=kind;Previous=Cell=cell;Hp=MaxHp=Math.Max(1,health);Wait=delay; }
    }
}
