using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    // Cells are local to each team. X=3 is always the front edge.
    // Only PulseView and player input know which side of the monitor is local.
    public enum Act : byte { Idle, Step, Dash, Blade, Shot, Guard, Left, Right, SwapLeft, SwapRight, Finish }
    public enum Charm { Echo = 1, Adapter = 2, Skyway = 4 }
    public readonly struct Order
    {
        public readonly Act Key;
        public readonly int X, Y;
        public Order(Act key, int x=0, int y=0)
        {
            Key=key;
            X=Math.Sign(x);
            Y=X==0?Math.Sign(y):0;
        }
        public byte Code => (byte)((int)Key | (X+1)<<4 | (Y+1)<<6);
        public static bool Decode(byte code, out Order order)
        {
            order=new Order((Act)(code&15), ((code>>4)&3)-1,(code>>6)-1);
            return (int)order.Key<=(int)Act.Finish && order.Code==code;
        }
    }

    public enum PulseEvent
    {
        Step, Dash, Swing, Draw, Cast, Shield, Guard, Miss, Block, Perfect, Warn,
        Strike, Damage, Dodge, Point, Link, Charge, Break, Drop, Shuffle, Invalid, Claim, Heal
    }
    public readonly struct Notice
    {
        public readonly PulseEvent Kind;
        public readonly int Tick, Source, Target, Cell, Value, Mask;
        public readonly Strike Hit;
        public Notice(PulseEvent kind,int tick,Unit source,int value,Unit target,Strike hit,int mask)
        {
            Kind=kind; Tick=tick; Source=source.Id; Value=value; Cell=source.Cell;
            Target=target?.Id??source.Id; Hit=hit; Mask=mask;
        }
    }
    public sealed class Cast
    {
        public int Id, Paid, Origin, Start, Slot=-1;
        public Act Action;
        public Skill Skill;
        public bool Charged, Upgraded, Refunded, Echo, Success, GuardPaid;
        public bool Normal=>Action==Act.Blade || Action==Act.Shot;
    }
    public sealed class Strike
    {
        public Cast Cast;
        public Unit Owner;
        public Beat Beat;
        public int Mask, Locked, Warn, At, Nullified, AimedAt, Landed;
        public AttackKind Kind=>Beat.kind;
        public bool Attack=>Beat.effect==Effect.Damage;
        public bool Blockable=>Kind==AttackKind.Red || Kind==AttackKind.Basic;
        public bool Hits(Unit u)=>u.Side!=Owner.Side && Board.Has(Mask,u.Cell) && (Nullified&(1<<u.Id))==0;
    }
    public sealed class Barrier
    {
        public Cast From;
        public int Value, Until;
    }
    public sealed class Obstacle
    {
        public Cast From;
        public Unit Owner;
        public int Side, Cell, Until;
    }
    public sealed class Stats
    {
        public int Perfect, Blocks, Hits, Evades, Damage, Paid, Links, Earned, Skills, Finishes, Lost;
        public readonly Dictionary<string,int> Played=new(), Connected=new(), Held=new();
        public static void Count(Dictionary<string,int> counts,string id,int value=1)
        {
            counts.TryGetValue(id,out var old);
            counts[id]=old+value;
        }
    }
    public sealed class Unit
    {
        public int Side, Id, Cell, From, Destination, MovedAt=-1000, Depart, Arrival;
        public int Hp, Max, Sp, Meter, Fuel, Lock, GuardReady, CastReady, DashReady, SwapReady;
        public int GuardAt=-1000, LastGuard=-1000, LastHit=-1000, LastDodge=-1000, GuardReward, BonusUntil;
        public int Combo, ComboUntil, LastNormal=-1000, LastTargets, LinkReady, RefillEnd, ShuffleEnd;
        public int Mark, MarkUntil, ShotBonus, BoostUntil, HitAt=-1000, StunUntil, DelayUntil;
        public int AiAt, Specials, Stacks, Stage, Charms, EchoUntil, EchoReady, SkyReady, SkyBonus, GroundTicks;
        internal int UnsafeRetries;
        public int BufferedUntil, ActionStart, ActionEnd, Variant;
        public bool Claimed, QuickSwap, Dashing, Elite;
        public Act PreviousNormal, Action;
        public Cast Boost;
        public Order Buffer;
        public EnemySpec Enemy;
        public readonly Stats Stats=new();
        public readonly List<Skill> Stack=new(), Bin=new();
        public readonly Skill[] Hand=new Skill[2];
        public readonly int[] Refill=new int[2], Drawn=new int[2];
        public readonly List<Barrier> Shields=new();
        public readonly HashSet<string> Upgrades=new();
        public bool Alive=>Hp>0;
        public bool Moving=>Arrival!=0;
        public bool Guarding=>GuardAt>=0;
        public int Shield
        {
            get { int n=0; foreach(var b in Shields)n+=b.Value; return n; }
        }
        public bool Has(Charm charm)=>(Charms&(int)charm)!=0;
        public Unit(int side,int cell,int hp)
        {
            Side=side; Cell=Destination=From=cell; Max=Hp=hp;
        }
    }
}
