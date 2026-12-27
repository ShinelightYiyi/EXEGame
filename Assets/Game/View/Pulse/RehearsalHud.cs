using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        void PracticeStrip()
        {
            var f=d.Fight;
            if(d.Countdown>0)Opening();
            if(d.NoticeTime<=0)
            {
                int left=d.PracticeTick-f.Tick;
                PanelCut(70,638,1460,40,Alpha(Void,.95f));
                p.Rect(70,638,5,40,Ice);
                Label("原录像    第 "+d.PracticeTick+" 刻    /    "+d.ReferenceHp+" 生命",92,658,17,Fog,L,true);
                if(d.PracticeHp<0)
                {
                    float ratio=1-left/(float)Mathf.Max(1,d.PracticeTick-d.PracticeStart);
                    Gauge(595,655,402,5,ratio,Ice);
                    Label("距对比时刻    "+(left/(float)Fight.Hz).ToString("0.00")+" 秒",1508,658,17,Ice,R,true);
                }
                else
                {
                    int diff=d.PracticeHp-d.ReferenceHp;
                    Label("本次    "+d.PracticeHp+" 生命",630,658,17,Snow,L,true);
                    Label(diff==0?"生命持平":diff>0?"保住 "+diff+" 生命":"少了 "+(-diff)+" 生命",1508,658,18,
                        diff<0?Rose:diff>0?Ice:Fog,R,true);
                }
            }
            if(f.Ended)
            {
                bool clear=f.Winner==0;
                Ribbon(1,Ice,clear?Ice:Crimson);
                Label(clear?"练习通过":"练习结束",800,385,36,clear?Ice:Snow,C,true);
                Label("原战绩、奖励和进度保持不变",800,431,17,Fog,C,true);
            }
            Label(f.Ended?"ENTER 返回原录像    /    可从同一处重新接手":"临时战斗    /    可继续打至战斗结束，返回时会停在原录像的对比时刻",70,869,17,Fog,L,true);
            LabButton(1050,222,d.Keys.Pad?"SELECT   重试":"T    原位重试");
            LabButton(1286,244,d.Keys.Pad?"START    返回回放":"ESC    返回回放",true);
        }
    }
}
