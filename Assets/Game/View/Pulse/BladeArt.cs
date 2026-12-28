using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        // Use the impact pose, in the same local coordinates as Characters.Hero.
        // A lingering stroke stays at the place of release, including after a
        // shot is cancelled into movement or the fighter draws a new weapon.
        Vector2 NormalGrip(in Particle v,bool right)
        {
            int cell=v.Event.Cell;
            float scale=lens.Scale(Home(cell,right).y)*Style.actorScale;
            Vector2 grip=v.Event.Hit.Cast.Action==Act.Shot
                ? (Reduced?new Vector2(45,54):new Vector2(26,58))
                : v.Variant switch
                {
                    1=>Reduced?new Vector2(24,37):new Vector2(42,28),
                    2=>Reduced?new Vector2(29,43):new Vector2(52,37),
                    _=>Reduced?new Vector2(25,53):new Vector2(44,54)
                };
            return Floor(cell,right,-14)+new Vector2(right?-grip.x:grip.x,-grip.y)*scale;
        }

        // Sample after Characters.Pose has built the base stance. Keep soles,
        // guard, blade angles and the authored contact tick entirely unchanged.
        internal static void ShapeBladeMotion(Fight f,Unit u,bool reduced,
            ref float lean,ref float bend,ref float wind,ref float recoil)
        {
            bool shot=u.Action==Act.Shot;
            if(u.Enemy!=null||(!shot&&u.Action!=Act.Blade))return;
            int stage=shot?0:Clamp(u.Variant,0,2);
            int lead=shot?f.Rules.shotTicks:f.Rules.bladeTicks[stage];
            int strike=u.ActionStart+lead;
            int age=f.Tick-strike;
            int tail=u.ActionEnd-strike;
            if(age>=tail||f.Tick<u.ActionStart)return;

            // NormalIncome records a contact only if actual unblocked damage
            // landed. These stamps survive hit-stop and replay seeking.
            bool hit=age>=0&&u.LastNormal==strike&&u.PreviousNormal==u.Action;
            if(stage==2)
            {
                // Carry the loaded knee into the horizontal sweep. Contact
                // compresses the stance a second time before the hips unwind.
                float launch=SmoothStep(0,1,1+age/Clamp(lead*.57f,1,9));
                float hold=Min(4,tail*.24f);
                float ease=1-SmoothStep(0,1,(age-hold)/Clamp(tail-hold,1,15));
                float press=launch*ease;
                float load=hit?ease*SmoothStep(0,1,(age+1)/3f)*(1-SmoothStep(0,1,(age-3f)/9f)):0;
                bend+=(4.8f*press+1.6f*load)*(reduced?.42f:1);
                lean+=(3.7f*press+1.1f*load)*(reduced?.31f:1);
                if(!reduced)wind+=.26f*press+.19f*load;
            }

            // Switching inputs is insufficient. Only a successful switch
            // arms the cooldown at precisely this hit, even when SP is full.
            if(!hit||u.Stats.Links<=0||u.LinkReady!=strike+f.Rules.switchCooldown)return;
            float lockIn=Min(2,tail*.25f);
            float link=SmoothStep(0,1,(age+1)/2f)*(1-SmoothStep(0,1,(age-lockIn)/Clamp(tail-lockIn,1,7)));
            if(reduced)link*=.35f;
            if(shot)
            {
                lean-=2.8f*link;
                bend+=2.2f*link;
                recoil+=.34f*link;
            }
            else
            {
                lean+=3.8f*link;
                bend-=2.4f*link;
            }
            if(!reduced)wind+=.34f*link;
        }
    }
}
