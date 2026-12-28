using System.Collections.Generic;

namespace Neon.Pulse
{
    // Non-blocking advice for the three stationary offence exercises.
    // Keep Data independent of the fight assembly. All values are logical ticks.
    public static class TrainingChecks
    {
        public static List<string> TrainingWarnings(CombatBook book)
        {
            var notices=new List<string>();
            var r=book?.rules;
            if(r==null || r.bladeTicks?.Length!=3 || r.bladeTicks[0]<1 || r.bladeTicks[1]<1 ||
                r.bladeTicks[2]<1 || r.guardCancel<0 || r.shotInterval<1 || r.shotTicks<1)
            {
                notices.Add("进攻训练 · 请先补齐三段刀击、射击和收招时间，再检查接招时机。");
                return notices;
            }

            // The gun starts at zero. It locks the next blade start, but Link
            // compares the two impact ticks. Waiting is legal if the blade would
            // otherwise hit first. Buffering cannot make the next start earlier.
            long firstBlade=(long)r.shotInterval+r.bladeTicks[0];
            long gap=firstBlade-r.shotTicks;
            if(gap>r.switchWindow)
                notices.Add($"枪刀变招 · 枪在第 {r.shotTicks} 刻命中，接刀最早第 {firstBlade} 刻命中。" +
                    $"相差 {gap} 刻，超过变招窗口 {r.switchWindow} 刻。请把窗口调到至少 {gap} 刻或缩短射击间隔。");
            else if(gap<0)
                notices.Add($"枪刀变招 · 最快接刀会比枪早命中 {-gap} 刻。请在射击后至少等 {(long)r.shotTicks-r.bladeTicks[0]} 刻再出刀。");

            // The combo timer, in contrast, compares consecutive start times.
            // Recovery on the third blade cannot invalidate its own start.
            for(int i=0;i<2;i++)
            {
                long ready=(long)r.bladeTicks[i]+r.guardCancel;
                if(ready>r.comboWindow)
                    notices.Add($"三连斩 · 第 {i+1} 刀起手后至少 {ready} 刻才能接第 {i+2} 刀，" +
                        $"连段窗口只有 {r.comboWindow} 刻。请把窗口调到至少 {ready} 刻，提前缓存无法缩短收招。");
            }

            // Lesson 3 has no deadline and always offers a one-point attack.
            // A longer build-up or a missed early cast can still be retried.
            if(r.maxPoints<1)
                notices.Add($"攒点出牌 · 左槽需要 1 点，点数上限为 {r.maxPoints}，无法支付。请把上限调到至少 1 点。");
            else
            {
                int meter=gap>r.switchWindow?2:3;
                if(r.hitsPerPoint>meter)
                    notices.Add($"攒点出牌 · 一枪一刀最多累计 {meter} 段，当前每 {r.hitsPerPoint} 段得 1 点。请继续普攻到点数亮起。");
                if(r.skillCancel==0 && r.hitsPerPoint>1)
                    notices.Add("攒点出牌 · 接牌间隔为 0 刻。若靠这刀攒到首点，同刻会先检查费用再结算命中，请等命中后 1 刻再出牌。");
            }
            return notices;
        }
    }
}
