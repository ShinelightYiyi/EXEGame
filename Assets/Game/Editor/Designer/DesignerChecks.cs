using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Neon.Editor
{
    public static partial class DesignerChecks
    {
        public static int Bit(int x, int y) => 1 << (y * 4 + x);
        public static Skill Copy(CombatBook book, Skill source)
        {
            Skill s = source != null ? JsonUtility.FromJson<Skill>(JsonUtility.ToJson(source)) :
                book.version==2 ? SignalDefaults.NewCard() : new Skill();
            string stem = source == null ? "skill" : source.id + "_copy";
            int i = 1;
            do s.id = stem + "_" + i++;
            while (book.Find(s.id) != null);
            s.title = source == null ? "新技能" : source.title + " · 副本";
            return s;
        }

        public static bool Rename(CombatBook book, Skill skill, string id)
        {
            id = id.Trim();
            if (id.Length == 0 || book.skills.Exists(s => s != null && s != skill && s.id == id)) return false;
            // A damaged database may already have duplicate IDs. Preserve the remaining owner's deck references.
            if (!book.skills.Exists(s => s != null && s != skill && s.id == skill.id))
            {
                for (int i = 0; i < book.deck.Count; i++)
                    if (book.deck[i] == skill.id) book.deck[i] = id;
                if (book.version==2)book.openings?.Rename(skill.id,id);
                if (book.version==2 && book.reserve!=null)
                    for (int i=0;i<book.reserve.Count;i++)
                        if (book.reserve[i]==skill.id) book.reserve[i]=id;
            }
            skill.id = id;
            return true;
        }

        public static List<string> Validate(CombatBook book)
        {
            var errors = new List<string>();
            if (!book) { errors.Add("主数据库不存在。请先生成 CombatBook。"); return errors; }
            var f = book.feel;
            if (f == null || book.deck == null || book.skills == null || book.enemies == null)
            { errors.Add("数据库字段缺失。请检查资源。"); return errors; }
            if (f.health <= 0 || f.maxEnergy < 1 || f.energyRegen < 0 || f.bullet < 0 || f.blade < 0)
                errors.Add("战斗参数 · 生命和能量上限须大于 0，回复与伤害不可为负。");
            if (f.shuffle <= 0 || f.move <= 0 || f.repeat <= 0 || f.buffer < 0 || f.pace <= 0)
                errors.Add("移动参数 · 洗牌、移动、连移间隔和战斗速度须大于 0，缓存不能为负。");
            if (f.dashDistance < 1 || f.dashDistance > 3 || f.dashDuration <= 0 || f.dashCooldown < 0 || f.invincible < 0 || f.perfect < 0)
                errors.Add("冲刺参数 · 距离应为 1–3 格，时长须大于 0，其他计时不可为负。");
            if (f.shotInterval <= 0 || f.recovery <= 0 || f.windup < 0 || f.windup > f.recovery ||
                f.cancel < 0 || f.cancel > f.recovery || f.comboWindow < 0)
                errors.Add("攻击参数 · 射击间隔、整招时长须大于 0，前摇与取消点须位于整招内。");
            if (f.hitStop < 0 || f.shake < 0 || f.flash < 0 || f.knockback < 0 || f.ease == null || f.ease.length < 2)
                errors.Add("反馈参数 · 数值不可为负，缓动曲线至少需要两个关键帧。");
            // The explicit positive tests reject NaN and infinities as well as ordinary out-of-range values.
            if (!(f.perspective >= 0 && f.perspective <= 1.25f))
                errors.Add("俯视镜头 · 透视强度应在 0–1.25。");
            if (!(f.cameraFollow >= 0 && f.cameraFollow <= 2))
                errors.Add("俯视镜头 · 移动跟随应在 0–2。");
            if (!(f.cameraPunch >= 0 && f.cameraPunch <= 2))
                errors.Add("俯视镜头 · 重击推近应在 0–2。");
            if (!(f.lensFx >= 0 && f.lensFx <= 2))
                errors.Add("俯视镜头 · 镜头后处理应在 0–2。");
            if (book.version == 2)
            {
                ValidateSignal(book,errors);
                ValidateOpenings(book,errors);
                return errors;
            }
            if (book.version > 2) errors.Add("不支持这个战斗库版本。");
            var ids = new HashSet<string>();
            if (book.skills.Count == 0) errors.Add("技能库为空。");
            for (int k = 0; k < book.skills.Count; k++)
            {
                var s = book.skills[k];
                if (s == null) { errors.Add($"技能 {k+1} 为空。"); continue; }
                string prefix = $"技能 {k+1}「{s.title}」";
                if (string.IsNullOrWhiteSpace(s.id) || !ids.Add(s.id)) errors.Add(prefix+"标识为空或重复。");
                if (string.IsNullOrWhiteSpace(s.title)) errors.Add(prefix+"请填写技能名称。");
                if (s.cost < 0 || s.cost > f.maxEnergy) errors.Add(prefix+"能量消耗不在上限内。");
                if (!(s.recovery > 0 && s.cancelAt >= 0 && s.cancelAt <= s.recovery))
                    errors.Add(prefix+"整招须大于 0，取消时刻须在整招内。");
                if (s.beats == null || s.beats.Count == 0) { errors.Add(prefix+"至少需要一个事件。"); continue; }
                for (int j = 0; j < s.beats.Count; j++)
                {
                    var b = s.beats[j];
                    string label = prefix+$"事件 {j+1} · ";
                    if (b == null) { errors.Add(label+"内容为空。"); continue; }
                    if ((uint)b.aim > (uint)Aim.Nearest || (uint)b.effect > (uint)Effect.Summon || (uint)b.cue > (uint)Cue.Drone)
                        errors.Add(label+"未知的效果、目标或视觉反馈枚举。");
                    if (!(b.time >= 0 && b.time <= s.recovery)) errors.Add(label+"触发时刻须在整招内。");
                    if (b.aim == Aim.Mask && (b.mask & 65535) == 0) errors.Add(label+"至少涂一个目标格。");
                    if (b.duration < 0 || (b.effect == Effect.Stun || b.effect == Effect.Burn || b.effect == Effect.Summon ||
                        b.effect == Effect.Fracture || b.effect == Effect.Mark) && b.duration <= 0)
                        errors.Add(label+"持续效果需要正时长。");
                }
            }
            if (book.deck.Count < 2) errors.Add("请为双槽配置至少两张起手牌。");
            for (int i = 0; i < book.deck.Count; i++)
                if (!ids.Contains(book.deck[i])) errors.Add($"牌组第 {i+1} 张找不到技能「{book.deck[i]}」。");
            if (book.enemies.Count != 4) errors.Add("敌方应配置 4 个固定类型。");
            for (int i = 0; i < book.enemies.Count; i++)
            {
                var e = book.enemies[i];
                if (e == null || string.IsNullOrWhiteSpace(e.title) || e.hp < 1 || e.damage < 0 || e.warning <= 0 ||
                    e.delay < 0 || e.cooldown <= 0) errors.Add($"敌人 {i+1} · 检查名称、生命值、伤害及出招时间。");
            }
            return errors;
        }

        [MenuItem("霓虹断层/检查战斗设计器", false, 20)]
        public static void Run()
        {
            void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
            var temp = ScriptableObject.CreateInstance<CombatBook>();
            try
            {
                var first = new Skill();
                temp.skills.Add(first);
                temp.deck.Add(first.id);
                temp.deck.Add(first.id);
                for (int i = 0; i < 4; i++) temp.enemies.Add(new EnemySpec());
                Check(Validate(temp).Count == 0, "默认测试数据校验失败");
                string original = JsonUtility.ToJson(temp.feel);
                var f = temp.feel;
                Check(f.perspective == 1 && f.cameraFollow == 1 && f.cameraPunch == 1 && f.lensFx == 1, "镜头默认值错误");
                f.perspective = 1.25f;
                f.cameraFollow = f.cameraPunch = f.lensFx = 2;
                Check(Validate(temp).Count == 0, "镜头上限应有效");
                f.perspective = 1.26f;
                f.cameraFollow = -.1f;
                f.cameraPunch = float.NaN;
                f.lensFx = float.PositiveInfinity;
                Check(Validate(temp).Count == 4, "未检出四项非法镜头参数");
                f.perspective = f.cameraFollow = f.cameraPunch = f.lensFx = 0;
                Check(Validate(temp).Count == 0, "镜头归零应有效");
                temp.feel.windup = 1;
                JsonUtility.FromJsonOverwrite(original, temp.feel);
                Check(Validate(temp).Count == 0 && Mathf.Approximately(temp.feel.windup, new Feel().windup), "手感快照未还原");
                Check(f.perspective == 1 && f.cameraFollow == 1 && f.cameraPunch == 1 && f.lensFx == 1, "镜头快照未还原");
                var clone = Copy(temp, first);
                temp.skills.Add(clone);
                clone.beats[0].power++;
                Check(first.beats[0].power != clone.beats[0].power && clone.id != first.id, "技能深拷贝失败");
                Check(!Rename(temp, first, clone.id), "接受了重复标识");
                Check(Rename(temp, first, "renamed") && temp.deck.TrueForAll(id => id == first.id), "重命名未同步牌组");
                Check(Bit(0,0) == 1 && Bit(3,3) == 32768 && Bit(1,2) == 512, "格子编号错误");
                clone.beats[0].aim = Aim.Mask;
                clone.beats[0].mask = 0;
                clone.cancelAt = clone.recovery + 1;
                temp.deck.Add("unknown");
                Check(Validate(temp).Count == 3, "未检出空掩码、非法取消点和失效引用");
            }
            finally { UnityEngine.Object.DestroyImmediate(temp); }
            var actual = Validate(AssetDatabase.LoadAssetAtPath<CombatBook>(CombatBook.Path));
            Check(actual.Count == 0, string.Join("\n", actual));
            Debug.Log("战斗设计器测试通过，主数据库校验正常。");
        }
    }
}
