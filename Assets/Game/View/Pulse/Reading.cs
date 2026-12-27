using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static string Verdict(ReadingMark result)=>result switch
        {
            ReadingMark.Perfect=>"完美挡", ReadingMark.Block=>"格挡", ReadingMark.Moved=>"移位",
            ReadingMark.Late=>"过晚", ReadingMark.WrongGuard=>"误挡", ReadingMark.Early=>"过早",
            ReadingMark.Busy=>"动作中", ReadingMark.Stayed=>"未离格", ReadingMark.Avoided=>"避开",
            ReadingMark.Missed=>"漏招",_=>"准备"
        };
        static Color ReadingInk(ReadingAttempt a)=>a.Correct?Ice:a.Safe?Fog:Rose;
        static string ReadingTip(ReadingAttempt a)
        {
            string ms=Abs(RoundToInt(a.Offset*1000f/Fight.Hz))+" ms";
            return a.Mark switch
            {
                ReadingMark.Moved=>"已离开白刃落点",
                ReadingMark.Avoided=>"安全避开，本轮目标是格挡",
                ReadingMark.WrongGuard=>"实心白刃不可挡，离开落点",
                ReadingMark.Early=>"提前 "+ms+" 按下，等圈缩小再按",
                ReadingMark.Late=>"晚了 "+ms+"，再早一点",
                ReadingMark.Busy=>"上个动作尚未结束",
                ReadingMark.Stayed=>"移动未能离开预警格",
                ReadingMark.Missed=>a.Kind==AttackKind.White?"白刃要移位":"白圈和红弧要格挡",
                _=>a.Offset==0?"正中判定刻":"提前 "+ms+" 格挡"
            };
        }
        void ReadingHud()
        {
            var q=d.Reading;
            Label("读对",74,727,19,Fog,L,true);
            Label(q.Correct+" / "+q.Done,155,727,29,Ice,L,true);
            Label("目标   18 / 20",300,727,18,Dust);
            if(q.Done>0)
            {
                var prev=q.Attempts[q.Done-1];
                Label(Verdict(prev.Mark),598,727,24,ReadingInk(prev),L,true);
                Label(ReadingTip(prev),711,727,19,Snow);
            }
            else Label("看标记做选择，白圈和红弧要挡，实心白刃要移位",800,727,20,Snow,C,true);
            Label("完美格挡     "+q.Perfect,1524,727,20,Ice,R,true);
            for(int i=0;i<ReadingTrial.Count;i++)
            {
                float x=74+i*73;
                bool active=i==q.Done&&q.Active!=null, known=i<q.Done;
                var a=q.Attempts[i];
                p.Rect(x,765,65,48,known?Deep:active?Deck:Alpha(Deck,.55f));
                if(known)Playfield.Stamp(p,new(x+32,788),a.Kind,12,Of(a.Kind));
                else Label((i+1).ToString("00"),x+32,790,16,active?Snow:Dust,C,active);
                p.Rect(x,814,65,4,known?ReadingInk(a):active?Snow:Rule);
            }
            RuleLine(70,840,1460);
            Label(d.Keys.Guard+"  白圈 / 红弧格挡       "+d.Keys.Move+"  白刃移位       T  同组重练",74,870,17,Fog,L,true);
            Label(d.Slow?"慢速练习     /     ESC 暂停":"ESC 暂停",1526,870,17,Dust,R,true);
        }
        void ReadingResult()
        {
            var q=d.Reading;
            Header("判读报告","R E A D I N G     /     20", (q.Slowed?"含慢速练习     /     ":"")+"题组   "+q.Seed);
            bool pass=q.Correct>=ReadingTrial.Target;
            Label(q.Correct+" / 20",80,219,53,Snow,L,true);
            Label(pass?"达成目标":"目标 18 招",325,222,22,pass?Ice:Fog,L,true);
            Label("完美格挡     "+q.Perfect,737,222,21,Ice,L,true);
            Label("最高连对     "+q.BestChain,1010,222,21,Snow,L,true);
            Label("按晚     "+q.Total(ReadingMark.Late),1523,222,21,Fog,R,true);
            for(int i=0;i<ReadingTrial.Count;i++)
            {
                var a=q.Attempts[i];Color c=ReadingInk(a);
                float x=76+i%10*146;
                float rise=Reduced?0:14*Pow(1-Clamp01((d.Age-.011f*i)*5),3);
                float y=292+i/10*139+rise;
                PanelCut(x,y,132,124,Deck);
                Label((i+1).ToString("00"),x+12,y+20,15,Dust);
                Playfield.Stamp(p,new(x+66,y+35),a.Kind,17,Of(a.Kind));
                Label(Verdict(a.Mark),x+66,y+77,19,c,C,true);
                if(a.Offset!=0||a.Mark==ReadingMark.Perfect)
                    Label((a.Offset>0?"+":"")+RoundToInt(1000f*a.Offset/Fight.Hz)+" ms",x+66,y+103,15,Fog,C);
                p.Rect(x,y+121,132,3,c);
            }
            int missed=ReadingTrial.Count-q.Correct-q.Total(ReadingMark.Avoided);
            string advice=q.Total(ReadingMark.WrongGuard)>0?"实心白刃会穿过格挡。先离开预警格，再准备下一招。":
                q.Total(ReadingMark.Late)>0?"格挡可在命中同刻按下。移位需要时间，要在攻击落下前到达安全格。":
                q.Total(ReadingMark.Early)>0?"等圆环接近中心再挡。过早按下会让格挡提前结束。":
                q.Total(ReadingMark.Avoided)>0?"避开攻击也安全。这组练习要求白圈和红弧用格挡，才能练习赚取技能点。":
                missed>0?"白圈和红弧用格挡，白刃移位。可暂停切换慢速，熟悉标记再加速。":
                "所有招式都读对了。试试新的顺序，或去远征用完美格挡赚点反击。";
            Label(advice,80,604,22,Snow,L,true);
            Label("负值为提前，正值为过晚。格挡看按键时刻，移位看离开预警格的时刻。灰色表示避开但未按要求格挡。",80,651,18,Dust);
            Button("同组重练",78,725,466,67,"保持顺序",true);
            Button("随机新题",567,725,466,67);
            Button("返回训练场",1056,725,466,67,"ESC");
            Footer();
        }
    }
}
