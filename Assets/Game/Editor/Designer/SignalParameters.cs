using System.Linq;
using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        [SerializeField] string rulesBackup = "",journeyBackup="";
        [SerializeField] int ruleTab;
        static readonly string[] RuleSections = { "点数与格挡", "移动与普攻", "补牌与换牌", "敌方行为", "画面反馈", "远征" };

        static readonly string[] StepNames = { "固定阵位", "巡线 · 边缘折返", "拉距 · 退后巡线", "追击 · 靠近目标行", "换侧 · 横纵切换" };

        void DrawEnemySteps(EnemySpec e)
        {
            Heading("远征走位","120 刻 = 1 秒");
            e.footwork=(EnemyFootwork)EditorGUI.Popup(ValueRow("走位方式","仅影响单人敌人。训练假人不会自行行动。"),
                (int)e.footwork,StepNames);
            e.stepEvery=Integer("走位间隔",e.stepEvery,"首招后预备一次，之后每 N 招一次。0 关闭走位");
            e.stepTell=Integer("走位预备刻",e.stepTell,"预告固定落点，出发前不会追踪改向。建议至少 24 刻");
            e.stepRest=Integer("落地空隙",e.stepRest,"落地后至少等待这些刻数才会起下一招");
            if(e.stepEvery>0 && e.footwork!=EnemyFootwork.Fixed)
                Hint($"普通移格从预备到落地至少 {e.stepTell+book.rules.moveTicks} 刻。目标被封时放弃本次走位。");
            Heading("转阶段","保留已启动招式与判定窗");
            e.phaseAt=Integer("阶段生命线 %",e.phaseAt,"剩余生命比例不高于此值时进入第二阶段。0 沿用原轮替逻辑");
            e.phaseCooldown=Integer("二阶段间隔",e.phaseCooldown,"第二阶段从收招到下一招的最短等待刻数");
            if(e.phaseAt>0)
                Hint($"血量不高于 {(long)e.hp*e.phaseAt/100} 时，技能门槛降至 {Mathf.Max(1,e.skillCost-1)}。先用轮替技，之后与主技能交替。启用走位时每招换位。");
        }

        void DrawReserve()
        {
            Heading("标准赛  ·  备牌与资格","备牌不进入冒险起手");
            var names=book.skills.Select(s=>s.title+" · "+s.id).ToArray();
            for (int i=0;i<book.reserve.Count;i++)
            {
                int original=book.skills.FindIndex(s=>s.id==book.reserve[i]);
                int index=EditorGUI.Popup(ValueRow("备牌 "+(i+1),"主牌和备牌必须互不重复"),original,names);
                if(index>=0 && index!=original) book.reserve[i]=book.skills[index].id;
            }
            if (book.reserve.Count!=2 && Button("调整为两张备牌","保留已有前两张，空位补入牌库中未使用的技能"))
                Apply("调整备牌",()=>{
                    book.reserve=book.reserve.Take(2).ToList();
                    foreach(var s in book.skills)
                        if(book.reserve.Count<2 && !book.openings.standard.Contains(s.id) && !book.reserve.Contains(s.id)) book.reserve.Add(s.id);
                },1);
            var report=SignalDeck.Check(book,book.openings.standard,book.reserve);
            int cost=book.openings.standard.Sum(id=>book.Find(id)?.cost ?? 0);
            Hint($"主牌总费 {cost} / 12   ·   "+(report.Count==0 ? "可用于标准赛" : "未通过标准赛检查。远征仍可运行，对战入口将停用。"),report.Count>0);
            foreach(var line in report) Hint("• "+line,true);
        }

        void DrawSignalParameters(float width)
        {
            var r=book.rules;
            var f=book.feel;
            Heading("第二版规则","120 刻 = 1 秒   /   12 刻 = 100 毫秒");
            GUILayout.BeginHorizontal();
            if (Button("暂存当前参数","记录玩家规则、远征、镜头和手感，保留当前敌人与牌库"))
            {
                baseline=JsonUtility.ToJson(f);
                rulesBackup=JsonUtility.ToJson(r);journeyBackup=JsonUtility.ToJson(book.journey);
                ShowNotification(new GUIContent("已暂存第二版参数"));
            }
            using(new EditorGUI.DisabledScope(string.IsNullOrEmpty(baseline)||string.IsNullOrEmpty(rulesBackup)))
                if (Button("与暂存互换","同时交换规则、远征参数与手感"))
                    Apply("交换第二版规则",()=>{
                        string current=JsonUtility.ToJson(f), currentRules=JsonUtility.ToJson(r);
                        JsonUtility.FromJsonOverwrite(baseline,f);
                        JsonUtility.FromJsonOverwrite(rulesBackup,r);
                        if(!string.IsNullOrEmpty(journeyBackup))
                        {
                            string now=JsonUtility.ToJson(book.journey);
                            JsonUtility.FromJsonOverwrite(journeyBackup,book.journey);
                            journeyBackup=now;
                        }
                        baseline=current; rulesBackup=currentRules;
                    },2);
            GUILayout.EndHorizontal();
            GUILayout.Space(7);
            GUILayout.BeginHorizontal();
            for(int i=0;i<RuleSections.Length;i++)
                if(Button(RuleSections[i],"切换正在调整的规则",i==ruleTab)){ruleTab=i;Navigate(2);}
            GUILayout.EndHorizontal();
            GUILayout.Space(5);
            switch(ruleTab)
            {
                case 0:
                    Heading("交锋资源","普攻进度不由卡牌或持续伤害触发");
                    f.health=Integer("玩家生命",f.health,"进入新对局时生效");
                    r.startPoints=Integer("开场技能点",r.startPoints,"开场可用技能点，无自然回复");
                    r.maxPoints=Integer("技能点容量",r.maxPoints,"技能费用必须在上限内");
                    r.hitsPerPoint=Integer("每点所需段数",r.hitsPerPoint,"有效普攻转化为技能点的门槛");
                    r.ultMax=Integer("终结槽容量",r.ultMax,"蓄满后才能释放大招");
                    r.chargeCap=Integer("每牌蓄能上限",r.chargeCap,"一次施放按实付费用充能一次，受此值限制");
                    Heading("合环格挡","按下沿触发   /   不走输入缓存");
                    r.guardTicks=Integer("有效窗口",r.guardTicks,"普通挡与完美挡的总刻数");
                    r.perfectTicks=Integer("完美窗口",r.perfectTicks,"含生效时刻本身，向前计算");
                    r.reduction=Integer("普通减伤 %",r.reduction,"0 至 100");
                    r.missRecovery=Integer("挡空恢复",r.missRecovery,"可挡窗口结束后额外恢复");
                    r.guardRecovery=Integer("普通挡恢复",r.guardRecovery,"从生效时刻计算");
                    r.perfectRecovery=Integer("完美挡恢复",r.perfectRecovery,"从生效时刻计算");
                    r.pointCooldown=Integer("回点间隔",r.pointCooldown,"不影响防御本身");
                    if (r.guardTicks>r.perfectTicks && r.perfectTicks>0)
                    {
                        Rect line=Row(28);
                        float split=line.width*(1f-r.perfectTicks/(float)r.guardTicks);
                        var a=new Rect(line.x,line.y,split,25);var b=new Rect(line.x+split,line.y,line.width-split,25);
                        Fill(a,Field);Fill(b,Teal);
                        Text(a,$"普通   S−{r.guardTicks-1} … S−{r.perfectTicks}",White,12,false,TextAnchor.MiddleCenter);
                        Text(b,$"完美   S−{r.perfectTicks-1} … S",InkColor,12,true,TextAnchor.MiddleCenter);
                    }
                    Hint("S 是伤害生效刻。白圈和红弧能挡，白刃必须移动。");
                    break;
                case 1:
                    Heading("移动与冲刺","移动到达后才改变占格");
                    r.moveTicks=Integer("移动时长",r.moveTicks,"一格");
                    r.repeatTicks=Integer("长按间隔",r.repeatTicks,"连续移格的间隔");
                    r.bufferTicks=Integer("预输入时长",r.bufferTicks,"仅用于允许缓存的动作");
                    r.dashTicks=Integer("冲刺时长",r.dashTicks,"无额外无敌时间");
                    r.dashDistance=Integer("冲刺距离",r.dashDistance,"1 到 3 格");
                    r.dashCooldown=Integer("冲刺冷却",r.dashCooldown,"再次冲刺最少等待刻数");
                    Heading("白圈普攻","前摇刻数与基础伤害");
                    for(int i=0;i<3;i++)
                    {
                        GUILayout.BeginHorizontal();
                        r.bladeTicks[i]=Integer($"刀 {i+1} · 前摇",r.bladeTicks[i],"从出手到命中");
                        r.bladeDamage[i]=Integer($"刀 {i+1} · 伤害",r.bladeDamage[i],"基础伤害");
                        GUILayout.EndHorizontal();
                    }
                    r.comboWindow=Integer("连段窗口",r.comboWindow,"衔接下一刀");
                    r.shotTicks=Integer("射击前摇",r.shotTicks,"第一发预告");
                    r.shotInterval=Integer("连射间隔",r.shotInterval,"连续两发之间");
                    r.shotDamage=Integer("射击伤害",r.shotDamage,"射击基础伤害");
                    r.skillCancel=Integer("接技能间隔",r.skillCancel,"命中后允许接技能的刻数");
                    r.guardCancel=Integer("接格挡间隔",r.guardCancel,"命中后允许格挡的刻数");
                    r.finisherExtra=Integer("第三刀加时",r.finisherExtra,"第三刀额外取消间隔");
                    DrawNormalTimeline();
                    break;
                case 2:
                    Heading("牌序与恢复");
                    r.refillTicks=Integer("出牌后补牌",r.refillTicks,"只补充已打出的槽位");
                    r.shuffleTicks=Integer("弃牌重洗",r.shuffleTicks,"保留手里未出的牌");
                    r.swapTicks=Integer("换牌时长",r.swapTicks,"手动弃牌后的补牌延迟");
                    r.swapCooldown=Integer("换牌冷却",r.swapCooldown,"两次手动换牌的最短间隔");
                    Heading("额外进度");
                    r.switchWindow=Integer("变招窗口",r.switchWindow,"刀枪切换命中同一目标");
                    r.switchCooldown=Integer("变招冷却",r.switchCooldown,"两次变招奖励最短间隔");
                    r.dodgeWindow=Integer("精准闪避窗口",r.dodgeWindow,"结算前多久离开危险格算精准闪避");
                    r.dodgeBonus=Integer("闪避奖励保留",r.dodgeBonus,"后续有效普攻获得额外进度的有效期");
                    break;
                case 3:
                    int chosen=EditorGUI.Popup(ValueRow("敌方单位","行为类型固定"),enemyIndex,EnemyTypes);
                    if(chosen!=enemyIndex){enemyIndex=chosen;Navigate(2);}
                    var e=book.enemies[enemyIndex];
                    e.title=Input("名称",e.title,"名称不改变敌方行为类型");
                    e.hp=Integer("生命",e.hp,"新战斗生效");
                    e.delayTicks=Integer("首次等待",e.delayTicks,"入场后多久启动第一次攻击");
                    e.cooldownTicks=Integer("行动间隔",e.cooldownTicks,"出招后等待刻数");
                    e.skillCost=Integer("行动点门槛",e.skillCost,"累计多少普攻后使用技能");
                    e.ultEvery=Integer("大招周期",e.ultEvery,"每几次技能后释放大招。0 表示禁用");
                    e.eliteOnly=Toggle("仅精英有大招",e.eliteOnly,"普通版不会释放大招");
                    DrawEnemySteps(e);
                    if(Button("前往单位招式","编辑该单位的普通攻击、技能、轮替技与大招"))
                    {sourceIndex=enemyIndex+2;abilityIndex=beatIndex=0;Navigate(0);}
                    break;
                case 5:
                    var j=book.journey;
                    Heading("危险路线","调整远征中的独立副本，不影响普通路线和对战");
                    j.eliteHealth=Integer("刃螳额外生命",j.eliteHealth,"基础生命加上此值");
                    j.elitePeriod=Integer("刃螳大招周期",j.elitePeriod,"每几次技能释放大招。填 0 沿用敌方行为，禁用时保持禁用");
                    j.bossHealth=Integer("首领额外生命",j.bossHealth,"基础生命加上此值");
                    j.bossSpecialRelief=Integer("首领技能减伤",j.bossSpecialRelief,"从首领主技能的每段伤害扣除，最低保留 1 点");
                    j.bossFinishRelief=Integer("首领大招减伤",j.bossFinishRelief,"从首领大招的每段伤害扣除，最低保留 1 点");
                    Heading("路线与选牌","生命恢复不会超过玩家生命上限");
                    j.normalHeal=Integer("常规线恢复",j.normalHeal,"选常规线后恢复的生命值");
                    j.draftHeal=Integer("前两战选牌恢复",j.draftHeal,"领取或替换时回复");
                    j.skipHeal=Integer("前两战跳过恢复",j.skipHeal,"跳过选牌时回复");
                    j.lastDraftHeal=Integer("第三战选牌恢复",j.lastDraftHeal,"进入首领前最后一次选牌");
                    j.lastSkipHeal=Integer("第三战跳过恢复",j.lastSkipHeal,"跳过最后一次选牌时回复");
                    Heading("信用点与车间","第二战后进入车间");
                    j.normalRevenue=Integer("常规收入",j.normalRevenue,"常规战胜利获得的信用点");
                    j.dangerRevenue=Integer("危险收入",j.dangerRevenue,"危险战胜利获得的信用点");
                    j.repairCost=Integer("修复费用",j.repairCost,"每次修复消耗的信用点");
                    j.repairHp=Integer("修复生命",j.repairHp,"每次修复的生命值");
                    j.upgradeCost=Integer("强化费用",j.upgradeCost,"强化一张技能");
                    j.removeCost=Integer("精简费用",j.removeCost,"移除一张技能");
                    break;
                case 4:
                    DrawLens(f,width);
                    Heading("战斗反馈","以下时间单位为秒");
                    f.pace=Number("战斗速度",f.pace,"1 为正常速度",.01f);
                    f.shake=Number("震动强度",f.shake,"0 关闭震动");
                    f.hitStop=Number("命中停顿",f.hitStop,"供离线战斗使用");
                    f.flash=Number("闪白时长",f.flash,"0 关闭闪光");
                    f.knockback=Number("受击偏移",f.knockback,"只调整表现层");
                    break;
            }
            if(ruleTab<=2)foreach(string warning in Pulse.TrainingChecks.TrainingWarnings(book))Hint(warning,true);
        }
    }
}
