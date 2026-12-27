using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class SceneTests
    {
        [UnityTest]
        public IEnumerator DesignerPreviewUsesSceneBookAndHandlesAnAuthoredSkill()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var controller=Object.FindFirstObjectByType<RelayController>();
            Assert.IsNotNull(controller);
            Assert.That(controller.ScreenPage,Is.EqualTo(Page.Title));
            var config=Resources.Load<CombatBook>("Neon/CombatBook");
            Assert.IsNotNull(LabBridge.Preview);
            LabBridge.Preview(null);
            Assert.That(controller.Current.Training,Is.True);
            Assert.AreSame(config,controller.Current.Book);
            Assert.IsNotNull(Camera.main);
            Assert.IsTrue(Camera.main.orthographic);
            Assert.That(controller.GetComponent<MeshFilter>().sharedMesh.vertexCount,Is.GreaterThan(0));
            // A transient two-beat example. Both the skill and the hand-authored mask
            // are removed when this test exits, even when an assertion fails.
            var trial=new Skill{id="play_test_temp",cost=0,cancelAt=.22f,recovery=.34f,
                beats=new List<Beat>{
                    new Beat{time=.04f,effect=Effect.Damage,aim=Aim.Mask,mask=0x1248,power=37},
                    new Beat{time=.09f,effect=Effect.Fracture,aim=Aim.Mask,mask=0x1248,duration=10}
                }};
            config.skills.Add(trial);
            try
            {
                LabBridge.Preview(trial.id);
                var battle=controller.Current.Battle;
                float until=Time.realtimeSinceStartup+5;
                while(battle.Broken[9]<=0&&Time.realtimeSinceStartup<until)yield return null;
                Assert.That(controller.Current.TotalDamage,Is.EqualTo(37));
                Assert.That(battle.Foes[1].Hp,Is.EqualTo(battle.Foes[1].MaxHp));
                for(int i=0;i<16;i++)Assert.AreEqual(Board.Has(0x1248,i),battle.Broken[i]>0);
                Assert.That(LabBridge.Status(),Does.Contain("37"));
                LabBridge.Preview(null);
                Assert.That(controller.Current.TotalDamage,Is.Zero);
                LabBridge.Exit();
                Assert.That(controller.ScreenPage,Is.EqualTo(Page.Title));
            }
            finally {config.skills.Remove(trial);}
        }
    }
}
