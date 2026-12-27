using System;
using static Neon.Board;

namespace Neon
{
    public sealed partial class Battle
    {
        public void PracticeDodge()
        {
            if(!Training||Run.Stage!=Stage.Battle||Cleared)return;
            var e=Foes[0];
            if(e.Mask!=0||!e.Alive)return;
            e.Mask=Row(Player);e.Evaded=false;
            e.Left=e.Windup=Math.Max(.12f,Run.Book.enemies[e.Kind].warning);
            Emit(Signal.Warning,e.Cell,e.Kind,e.Mask);
        }
        void UpdateEnemy(Enemy e,float dt)
        {
            e.Move=Dec(e.Move,dt);e.Flash=Dec(e.Flash,dt);e.Fire=Dec(e.Fire,dt);
            e.Mark=Dec(e.Mark,dt);
            if(e.Burn>0)
            {
                e.Burn=Dec(e.Burn,dt);e.BurnInterval-=dt;
                if(e.BurnInterval<=0){Damage(e,e.BurnDamage);e.BurnInterval+=1;}
                if(!e.Alive)return;
            }
            if(e.Stun>0){e.Stun=Dec(e.Stun,dt);return;}
            if(Training&&e.Mask==0)return;
            var spec=Run.Book.enemies[e.Kind];
            if(e.Kind==3&&!e.Enraged&&e.Hp*2<=e.MaxHp)
            {
                e.Enraged=true;Emit(Signal.Rage,e.Cell);
            }
            if(e.Mask==0)
            {
                e.Wait-=dt;
                if(e.Wait<=0)
                {
                    int p=Player;
                    e.Mask=e.Kind switch
                    {
                        0=>Row(p), 1=>Cross(p), 2=>e.Pattern%2==0?Col(p):Row(p),
                        _=>(e.Pattern%5) switch
                        {
                            0=>Row(p)|Row(p^8),1=>Col(p)|Row(p),
                            2=>Has(0xa5a5,p)?0xa5a5:0x5a5a,3=>Col(p)|Col(p^2),
                            _=>Cross(p)|Cross(p^15)
                        }
                    };
                    e.Evaded=false;
                    e.Left=e.Windup=Math.Max(.12f,spec.warning*(e.Enraged?.70f:1));
                    Emit(Signal.Warning,e.Cell,e.Kind,e.Mask);
                }
                return;
            }
            e.Left-=dt;
            if(e.Left>0)return;
            int danger=e.Mask;
            e.Fire=.22f;e.Mask=0;e.Pattern++;
            Emit(Signal.Danger,e.Cell,e.Kind,danger);
            if(e.Evaded&&(!Has(danger,Player)||Invincible>0))
            {
                Flow=Math.Min(2,Flow+1);Run.Perfects++;DashLeft=0;
                Energy=Math.Min(EnergyLimit,Energy+1);
                Emit(Signal.Parry,Player,Flow);
                Freeze=Math.Max(Freeze,.052f);
            }
            else if(Has(danger,Player)&&Invincible<=0)
            {
                int power=Training?0:(int)Math.Round(spec.damage*(Run.Elite?1.2:1)*(e.Enraged?1.22:1));
                int absorb=Math.Min(power,Shield);Shield-=absorb;
                int loss=power-absorb;
                Run.Hp=Math.Max(0,Run.Hp-loss);
                PlayerFlash=Math.Max(.03f,Tuning.flash);Invincible=.43f;
                Emit(Signal.Hurt,Player,loss);
                if(loss>0){Freeze=Math.Max(Freeze,Tuning.hitStop*1.6f);Combo=0;comboLeft=0;}
            }
            if(e.Kind==1||e.Kind==3&&e.Enraged)
            {
                // A single scorched panel briefly changes the next route. Never wall off the player.
                for(int i=0;i<16;i++)if(Has(danger,i)&&i!=Player&&Dist(Player,i)>1)
                {HostileFloor[i]=2.25f;break;}
            }
            e.Wait=Math.Max(.12f,spec.cooldown*(e.Enraged?.54f:1))+(float)Run.Random.NextDouble()*.17f;
            if(!Training&&(e.Kind!=1||e.Pattern%2==0))Reposition(e);
        }
        void Reposition(Enemy e)
        {
            int start=Run.Random.Next(4);
            for(int i=0;i<4;i++)
            {
                int dir=(start+i)%4;
                int cell=dir switch{0=>Step(e.Cell,0,-1),1=>Step(e.Cell,0,1),2=>Step(e.Cell,-1,0),_=>Step(e.Cell,1,0)};
                if(cell==e.Cell||Broken[cell]>0)continue;
                bool busy=false;
                foreach(var other in Foes)if(other.Alive&&other.Cell==cell){busy=true;break;}
                if(busy)continue;
                e.Previous=e.Cell;e.Cell=cell;e.Move=.145f;break;
            }
        }
    }
}
