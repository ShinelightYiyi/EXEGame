using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static string JobName(JourneyContract target)=>target==JourneyContract.Parry?"双重格挡":"蓄势待发";
        static string JobGoal(JourneyContract target)=>target==JourneyContract.Parry?
            "本场少 1 起手点，完美格挡两次并获胜。":"本场不用终式，满槽获胜。仍可释放终式保命。";

        void RouteOptions(Journey j)
        {
            int heal=Max(0,Min(j.Max-j.Life,j.Settings.normalHeal));
            bool parry=j.OfferedContract==JourneyContract.Parry;
            string rival=d.Book.enemies[j.Sector+1].title;
            for(int i=0;i<3;i++)
            {
                // Keep normal/danger action IDs 0/1 for saved input scripts.
                float x=91+i*482;
                bool contract=i==2,danger=i==1;
                Color tone=contract?Ice:danger?Crimson:Snow;
                Trio(i,x,212,451,512,out bool active);
                string label=contract?"自选委托":danger?"危险线":"常规线";
                Label(label,x+415,247,18,tone,R,true);
                Vector2 center=new(x+225,330);
                p.Ring(center,57,2,Alpha(tone,.3f));
                p.Disc(center,51,Alpha(tone,.08f));
                if(contract)
                {
                    if(parry)
                    {
                        p.Ring(center+Vector2.left*15,21,4,tone);
                        p.Ring(center+Vector2.right*15,21,4,tone);
                    }
                    else Mark(center,29,tone);
                }
                else if(danger)
                {
                    for(int jx=-1;jx<=1;jx+=2)
                    {
                        p.Line(center+new Vector2(-21*jx,-22),center+new Vector2(21*jx,22),6,tone);
                        p.Diamond(center+new Vector2(21*jx,-22),7,tone);
                    }
                }
                else Playfield.Stamp(p,center,AttackKind.Blue,28,Ice);
                Label(contract?JobName(j.OfferedContract):danger?"先行装配":"整备补给",x+35,431,31,Snow,L,true);
                Label(danger?"立即获得 "+Journey.Label(j.Prize):
                    heal>0?"出发前恢复 "+heal+" 生命":"生命已满",x+35,484,20,tone,L,true);
                string goal=contract?JobGoal(j.OfferedContract):danger?j.Sector==0?
                    rival+"由"+d.Book.enemies[0].title+"支援，留意两条预警。":rival+"强化，生命 +"+j.Settings.eliteHealth+(d.Book.enemies[2].ultEvery>0?"，注意终式。":"。"):
                    "迎战"+rival+"。不附加战术条件，战后照常领牌。";
                Copy(goal,x+35,531,19,18);
                RuleLine(x+35,602,382);
                Label(contract?"完成后获得 "+Journey.Label(j.Prize):danger?"敌方强化":"常规敌阵",x+35,637,19,tone,L,true);
                int revenue=danger?j.Settings.dangerRevenue:j.Settings.normalRevenue;
                Label("战后信用点  +"+revenue,x+35,689,17,Fog);
                if(active)Label("前往   →",x+380,689,17,Ice,R,true);
                p.EndGroup();
            }
            Label(Journey.Label(j.Prize)+"     /     "+Journey.Detail(j.Prize),92,774,19,Ice,L,true);
            Label("委托未达成只失去该模块，保留其他战后奖励。",1508,774,17,Fog,R);
            Footer("方向键选择路线     ENTER 前往     ESC 返回");
        }

        void ContractLine(Journey j)
        {
            bool failed=j.ContractFailed;
            bool ready=j.ContractProgress>=j.ContractGoal&&!failed;
            bool parry=j.Contract==JourneyContract.Parry;
            string line=failed?"委托已放弃":(parry?"完美格挡    ":"蓄势    ")+j.ContractProgress+" / "+j.ContractGoal;
            if(ready)line+=parry?"    等待胜利":"    保留至胜利";
            else if(!failed&&!parry)line+="    勿放终式";
            Label(line,70,127,17,failed?Fog:Ice,L,true);
            if(!failed)Gauge(70,147,268,3,j.ContractProgress/(float)Max(1,j.ContractGoal),Ice);
        }
    }
}
