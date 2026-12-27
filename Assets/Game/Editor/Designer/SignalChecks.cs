using System;
using System.Collections.Generic;
using System.Linq;
using Neon.Pulse;

namespace Neon.Editor
{
    public static partial class DesignerChecks
    {
        static void ValidateSignal(CombatBook book, List<string> errors)
        {
            var r = book.rules;
            if (r == null) { errors.Add("规则缺失，不能将旧资源当成第二版使用。"); return; }
            void Test(bool ok,string message) { if (!ok) errors.Add(message); }
            Test(book.journey!=null && book.journey.Valid,"远征 · 收入、花费、恢复与危险附加值不能为负，车间修复生命须为正数。");
            Test(r.maxPoints > 0 && r.startPoints >= 0 && r.startPoints <= r.maxPoints && r.hitsPerPoint > 0,
                "技能点 · 起手点数应在容量内，容量与命中段数为正。");
            Test(r.chargeCap >= 1 && r.chargeCap <= r.ultMax,"终结槽 · 单次蓄能上限应介于 1 与总容量之间。");
            Test(r.guardTicks > r.perfectTicks && r.perfectTicks > 0 && r.reduction >= 0 && r.reduction <= 100,
                "格挡 · 普通与完美窗口均需至少一刻，减伤应在 0–100%。");
            Test(r.missRecovery >= 0 && r.guardRecovery >= 0 && r.perfectRecovery >= 0 && r.pointCooldown >= 0,
                "格挡 · 恢复和回点冷却不能为负。");
            Test(r.switchWindow > 0 && r.switchCooldown >= 0 && r.dodgeWindow > 0 && r.dodgeBonus > 0,
                "获取技能点 · 变招、精准闪避窗口为正，冷却不可为负。");
            Test(r.moveTicks > 0 && r.repeatTicks > 0 && r.bufferTicks >= 0 && r.dashTicks > 0 &&
                r.dashDistance >= 1 && r.dashDistance <= 3 && r.dashCooldown >= 0,"行动 · 检查移格、冲刺时间和距离。");
            Test(r.bladeTicks?.Length == 3 && r.bladeDamage?.Length == 3 && r.bladeTicks.All(n=>n>0) &&
                r.bladeDamage.All(n=>n>0) && r.shotTicks>0 && r.shotInterval>0 && r.shotDamage>0,
                "普攻 · 需要三组刀击与一组射击数据，时间和伤害须为正。");
            if (r.perfectTicks>0 && r.bladeTicks?.Length==3)
                Test(r.shotTicks>=r.perfectTicks && r.bladeTicks.All(n=>n>=r.perfectTicks),
                    $"普攻 · 各段刀击和射击的白圈预告不能短于完美格挡窗口（{r.perfectTicks} 刻）。");
            Test(r.comboWindow>0 && r.skillCancel>=0 && r.guardCancel>=0 && r.finisherExtra>=0,
                "衔接 · 连段窗口为正，取消间隔不可为负。");
            Test(r.refillTicks>0 && r.shuffleTicks>0 && r.swapTicks>0 && r.swapCooldown>=r.swapTicks,
                "牌组 · 补牌、洗牌和换牌时间须为正，换牌冷却不得短于换牌时间。");
            Test(book.feel.health>0 && book.feel.pace>0 && !float.IsInfinity(book.feel.pace),"玩家 · 生命、速度须为正。");
            var ids = new HashSet<string>();
            foreach (var s in book.skills)
            {
                if (s == null) { errors.Add("技能库存在空牌。"); continue; }
                Test(!string.IsNullOrWhiteSpace(s.id) && ids.Add(s.id), "技能标识为空或重复「"+s.id+"」。");
                Test(s.cost >= 0 && s.cost <= r.maxPoints, s.title+" · 技能点消耗超出可支付范围。");
                ValidateAbility(book,s,s.title,true,errors);
            }
            Test(book.deck.Count>=5 && book.deck.Count<=9,"冒险起手牌组应为 5–9 张。");
            foreach (var id in book.deck) Test(ids.Contains(id),"起手牌引用失效「"+id+"」。");
            Test(book.reserve?.Count==2,"请配置两张备牌。");
            if (book.reserve!=null) foreach (var id in book.reserve) Test(ids.Contains(id),"备牌引用失效「"+id+"」。");
            void Ability(Skill s,string name,bool required)
            {
                if (!required && (s?.beats==null || s.beats.Count==0)) return;
                if (s==null) { errors.Add(name+"未配置。"); return; }
                Test(!string.IsNullOrWhiteSpace(s.id) && ids.Add(s.id),name+"的标识与其他招式冲突。");
                Test(s.charge == ChargeRule.None && s.cost==0,name+"不应扣玩家技能点或给终结槽充能。");
                ValidateAbility(book,s,name,false,errors);
            }
            Ability(book.ultimate,"玩家大招",true);
            Test(book.enemies.Count==4,"敌方槽位需包含浮游哨、炮台、刃螳和首领。");
            for(int i=0; i<book.enemies.Count; i++)
            {
                var e=book.enemies[i];
                if(e==null) { errors.Add($"敌人 {i+1} 为空。"); continue; }
                Test(!string.IsNullOrWhiteSpace(e.title) && e.hp>0 && e.cooldownTicks>0 && e.delayTicks>=0 &&
                    e.skillCost>0 && e.ultEvery>=0,$"敌人 {i+1} · 检查名称、生命、行动间隔、技能门槛与大招周期。");
                bool walking=e.footwork!=EnemyFootwork.Fixed && e.stepEvery>0;
                Test((uint)e.footwork<=(uint)EnemyFootwork.Flank && e.stepEvery>=0 &&
                    e.stepTell>=(walking?1:0) && e.stepRest>=(walking?1:0),
                    e.title+" · 走位间隔不能为负。开启走位后，预备与落地空隙至少一刻。");
                Test(e.phaseAt>=0 && e.phaseAt<100 && e.phaseCooldown>=(e.phaseAt>0?1:0),
                    e.title+" · 阶段生命线应在 0–99%，启用时二阶段间隔至少一刻。");
                Ability(e.normal,e.title+" · 普攻",true);
                Ability(e.special,e.title+" · 技能",true);
                Ability(e.alternate,e.title+" · 轮替技",false);
                Ability(e.ultimate,e.title+" · 大招",e.ultEvery>0);
                Test(e.normal?.beats!=null && e.normal.beats.All(b=>b?.kind==AttackKind.Basic),e.title+" · 普攻必须为白圈。");
            }
        }

        static void ValidateAbility(CombatBook book,Skill s,string name,bool card,List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(s.title)) errors.Add(name+" · 名称为空。");
            if (s.beats==null || s.beats.Count==0) { errors.Add(name+" · 至少需要一个事件。"); return; }
            if(s.upgradeHaste!=0&&(!card||UpgradeTempo.Apply(s)==s))
                errors.Add(name+" · 远征提速需为 1–40 的有效纯白刃强化。无变化或不支持时请设回 0。");
            if (s.commit<0 || s.after<0) errors.Add(name+" · 承诺与后摇不能为负。");
            if (s.beats.Any(b=>b==null)) { errors.Add(name+" · 存在空事件。"); return; }
            if (!s.ValidDeployment)
                errors.Add(name+" · 部署仅可作为首段蓝色自身事件。后续须为独立伤害，预警不能早于部署刻，白刃仍需提前 36 刻锁定。");
            else if (!s.ValidRelease)
                errors.Add(name+" · 独立收招刻应填 0 自动，或"+(s.CanReleaseEarly
                    ? $"填写 {s.MinimumReleaseTick}–{s.AutomaticEndTick}，不能早于承诺和部署、晚于自动收招。"
                    : "将招式改为纯灰色封格或先蓝色部署后自动射击。"));
            if (card)
            {
                bool Has(Effect effect)=>s.beats.Exists(b=>b.effect==effect);
                bool valid=s.charge switch
                {
                    ChargeRule.None=>true,
                    ChargeRule.Hit=>Has(Effect.Damage),
                    ChargeRule.Absorb=>Has(Effect.Shield),
                    ChargeRule.Boost=>Has(Effect.BoostShot),
                    ChargeRule.BlockMove=>Has(Effect.Fracture),
                    _=>false
                };
                if(!valid) errors.Add(name+" · 充能条件没有对应效果。");
            }
            int previous=-1;
            var groups=new Dictionary<int,AttackKind>();
            int minimumWarn=Math.Max(1,book.rules.perfectTicks);
            var white=new Dictionary<int,List<Beat>>();
            for(int i=0;i<s.beats.Count;i++)
            {
                var b=s.beats[i];
                string prefix=$"{name} · 事件 {i+1} · ";
                if ((uint)b.kind>(uint)AttackKind.Grey || b.kind==AttackKind.None ||
                    (uint)b.aim>(uint)Aim.EmptyPair || (uint)b.cue>(uint)Cue.Drone || (uint)b.effect>(uint)Effect.DelaySwap)
                    errors.Add(prefix+"必须显式设置已知攻击类型、目标、效果与表现。");
                if (b.warn<0 || b.lockAt<b.warn || b.tick<b.lockAt || b.tick<s.commit || b.tick<1)
                    errors.Add(prefix+"需满足 0 ≤ 预告 ≤ 锁定 ≤ 命中，承诺不能晚于命中。");
                if (previous>b.tick) errors.Add(prefix+"请按时间排序。");
                previous=b.tick;
                if(b.group<1 || (groups.TryGetValue(b.group,out var first) && first!=b.kind))
                    errors.Add(prefix+"攻击组必须为正，同组必须使用同类防御规则。");
                groups[b.group]=b.kind;
                if(b.aim==Aim.Mask && (b.mask<=0 || b.mask>65535)) errors.Add(prefix+"请在 4 × 4 内选择目标格。");
                bool hostile=b.kind==AttackKind.White || b.Blockable;
                if ((b.effect==Effect.Damage || b.effect==Effect.Mark || b.effect==Effect.DelaySwap) != hostile)
                    errors.Add(prefix+"伤害、标记与延迟换牌必须属于白圈、红弧或白刃。其余效果使用蓝色或灰色。");
                if (hostile && b.aim==Aim.Self) errors.Add(prefix+"攻击需要敌方目标。");
                if (!b.ValidSignalPower)
                    errors.Add(prefix+(b.effect==Effect.Move?"横移应为 −3 至 −1 或 1 至 3 格。":
                        b.effect==Effect.Fracture || b.effect==Effect.Summon?"部署和封格数值不可为负。":
                        "伤害、护盾、治疗、增幅及附带效果数值须为正。"));
                if (b.effect==Effect.Stun || b.effect==Effect.Burn || b.effect==Effect.Charge)
                    errors.Add(prefix+"旧版控制、灼烧和回能效果不能直接装配在新版。");
                if(b.effect==Effect.Mark || b.effect==Effect.DelaySwap)
                    if(!s.beats.Exists(b.MatchesDamage))
                        errors.Add(prefix+"附带效果需匹配同刻同组、同目标的伤害段。自绘掩码也须一致。");
                if(b.durationTicks<0 || (b.durationTicks==0 && (b.effect==Effect.Shield || b.effect==Effect.Mark ||
                    b.effect==Effect.BoostShot || b.effect==Effect.DelaySwap || b.effect==Effect.Fracture)))
                    errors.Add(prefix+"请填写有效的持续刻数。");
                // Only damage creates a warning. Mark and delay ride on the matching hit.
                if (b.Blockable && b.effect==Effect.Damage && (long)b.tick-b.warn<minimumWarn)
                    errors.Add(prefix+$"白圈与红弧的预告不能短于完美格挡窗口（{minimumWarn} 刻）。");
                if (b.kind==AttackKind.White)
                {
                    if(b.tick-b.lockAt<36) errors.Add(prefix+"白刃必须至少提前 36 刻锁定。");
                    if (b.effect==Effect.Damage)
                    {
                        if (!white.TryGetValue(b.tick,out var hits))white[b.tick]=hits=new List<Beat>();
                        hits.Add(b);
                    }
                }
                if (b.effect==Effect.Fracture && b.aim!=Aim.EmptyPair && b.aim!=Aim.Mask)
                    errors.Add(prefix+"封格应选相邻空格或绘制掩码。");
            }
            foreach(var pair in white)ValidateWhiteCoverage(book,name,pair.Key,pair.Value,errors);
        }

        // A stationary pair is a reproducible counterexample even when lock times differ.
        // Query the real duel geometry on an empty board. No simulation, deck draws or RNG.
        static void ValidateWhiteCoverage(CombatBook book,string name,int tick,List<Beat> hits,List<string> errors)
        {
            string prefix=$"{name} · 第 {tick} 刻 · 白刃不能同时覆盖整个场地。";
            int fixedMask=0;
            foreach(var hit in hits)
            {
                if(hit.aim==Aim.All)fixedMask=65535;
                if(hit.aim==Aim.Mask)fixedMask|=hit.mask&65535;
            }
            if(fixedMask==65535){errors.Add(prefix);return;}
            // No single dynamic shape covers all cells.
            if(hits.Count<2 || hits.TrueForAll(h=>h.aim==Aim.Mask))return;
            var fight=new Fight(book,duel:true);
            var owner=fight.AddHero(0,0,Array.Empty<string>());
            var target=fight.AddHero(1,0,Array.Empty<string>());
            for(int from=0;from<16;from++)
            for(int to=0;to<16;to++)
            {
                owner.Cell=from;
                target.Cell=to;
                int mask=0;
                foreach(var hit in hits)mask|=fight.PreviewArea(owner,hit);
                if(mask!=65535)continue;
                errors.Add(prefix+$"示例：出手者第 {Board.Y(from)+1} 行 {Board.X(from)+1} 列，"+
                    $"目标第 {Board.Y(to)+1} 行 {Board.X(to)+1} 列。请缩小范围或错开命中刻。");
                return;
            }
        }
    }
}
