using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Neon.Editor
{
    public static class SignalAssets
    {
        [MenuItem("霓虹断层/准备第二版战斗库", false, 12)]
        public static void Prepare()
        {
            var current = AssetDatabase.LoadAssetAtPath<CombatBook>(CombatBook.SignalPath);
            if (!current)
            {
                if (File.Exists(CombatBook.SignalPath) || AssetDatabase.LoadMainAssetAtPath(CombatBook.SignalPath))
                    throw new InvalidDataException("第二版资源路径已占用，未覆盖文件。请检查现有资源。");
                var fresh = ScriptableObject.CreateInstance<CombatBook>();
                try
                {
                    SignalDefaults.Populate(fresh);
                    AssertValid(fresh);
                    AssetDatabase.CreateAsset(fresh, CombatBook.SignalPath);
                    AssetDatabase.SaveAssetIfDirty(fresh);
                }
                finally
                {
                    if (!EditorUtility.IsPersistent(fresh)) UnityEngine.Object.DestroyImmediate(fresh);
                }
                current = AssetDatabase.LoadAssetAtPath<CombatBook>(CombatBook.SignalPath);
            }
            AssertValid(current);
            Debug.Log($"NEON_SIGNAL_OK {current.skills.Count} 张牌，{current.enemies.Count} 种敌人。{CombatBook.SignalPath}");
        }

        static void AssertValid(CombatBook book)
        {
            if (!book || book.version != 2) throw new InvalidDataException("无法加载第二版战斗库，原文件已保留。");
            var errors = DesignerChecks.Validate(book);
            if (errors.Count > 0) throw new InvalidDataException(string.Join("\n",errors));
        }

        [MenuItem("霓虹断层/检查第二版战斗库", false, 21)]
        public static void Check()
        {
            void Expect(bool value, string label) { if (!value) throw new InvalidOperationException(label); }
            var b = ScriptableObject.CreateInstance<CombatBook>();
            try
            {
                SignalDefaults.Populate(b);
                AssertValid(b);
                Expect(b.skills.Count == 12 && b.ultimate.EndTick == 126,"初始技能或终结时序错误。");
                Expect(b.Find("drone").EndTick == 36 && b.Find("drone").Category == AttackKind.Blue &&
                    b.Find("lance").Category == AttackKind.Red,"部署动作锁定或牌型错误。");
                var rift=b.Find("rift");
                Expect(rift.CanReleaseEarly && rift.releaseTick==36 && rift.EndTick==36 &&
                    rift.beats[0].tick==48 && rift.AutomaticEndTick==66,"裂界收招与落墙时刻错误。");
                rift.releaseTick=0;
                Expect(rift.EndTick==66,"旧资源的自动收招不兼容。");
                foreach(int invalid in new[]{-1,67})
                {
                    rift.releaseTick=invalid;
                    Expect(!rift.ValidRelease && rift.EndTick==66 && DesignerChecks.Validate(b).Count>0,"漏检收招刻越界。");
                }
                rift.releaseTick=36; rift.commit=37;
                Expect(DesignerChecks.Validate(b).Count>0,"漏检收招早于承诺。");
                rift.commit=0;
                var drone=b.Find("drone");
                drone.releaseTick=17;
                Expect(DesignerChecks.Validate(b).Count>0,"漏检部署前收招。");
                drone.releaseTick=18;
                AssertValid(b);
                drone.releaseTick=0;
                var active=b.Find("arc");
                active.releaseTick=1;
                Expect(!active.CanReleaseEarly && active.EndTick==73 && DesignerChecks.Validate(b).Count>0,
                    "主动攻击不应通过独立收招取消动作锁。");
                active.releaseTick=0;
                AssertValid(b);
                Expect(b.Find("arc").beats.TrueForAll(x => x.group == 1 && x.Blockable),"双段红斩分组错误。");
                Expect(!b.Find("volta").beats[0].Blockable,"白色技能不可挡。");
                Expect(SignalDeck.Check(b,b.deck,b.reserve).Count == 0,"预组未通过标准赛校验。");
                Expect(DesignerChecks.Rename(b,b.Find("jolt"),"swap_test") && b.reserve.Contains("swap_test"),"备牌没有同步重命名。");
                b.reserve[1] = b.deck[0];
                Expect(SignalDeck.Check(b,b.deck,b.reserve).Count > 0,"漏检备牌重复。");
                b.reserve[1] = "swap_test";
                var hit = b.Find("volta").beats[0];
                hit.lockAt = hit.tick-35;
                Expect(DesignerChecks.Validate(b).Count > 0,"漏检白刃预警过短。");
                hit.lockAt = 0; hit.aim = Aim.Mask; hit.mask = 65535;
                Expect(DesignerChecks.Validate(b).Count > 0,"漏检全屏白刃。");
                hit.aim = Aim.TargetCell;
                b.rules.perfectTicks = b.rules.guardTicks+1;
                Expect(DesignerChecks.Validate(b).Count > 0,"漏检格挡窗口错误。");
                b.rules.perfectTicks = 12;
                AssertValid(b);
            }
            finally { UnityEngine.Object.DestroyImmediate(b); }
            AssertValid(AssetDatabase.LoadAssetAtPath<CombatBook>(CombatBook.SignalPath));
            Debug.Log("NEON_SIGNAL_TESTS_OK");
        }
    }
}
