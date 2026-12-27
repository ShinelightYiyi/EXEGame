using System.Collections;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class DeckShelfSceneTests
    {
        static IEnumerator Wait(PulseGame game,Panel page)
        {
            float stop=Time.realtimeSinceStartup+5;
            while((game.Busy||game.Data.Page!=page)&&Time.realtimeSinceStartup<stop)yield return null;
            Assert.AreEqual(page,game.Data.Page);
            Assert.False(game.Busy);
        }

        [UnityTest] public IEnumerator ManualSaveEquipAndOverwriteLeaveSystemAndJourneyAlone()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var journey=new MemoryRunSlot{Data="{}"};
            g.SetRunSlot(journey);
            var d=g.Data;
            g.Activate(1);yield return Wait(g,Panel.Versus);
            g.Activate(0);yield return Wait(g,Panel.Pairing);
            g.Activate(0);g.Activate(1);
            Assert.AreEqual("guard",d.Main[0]);
            g.Activate(12);yield return Wait(g,Panel.DeckShelf);
            yield return null;
            var shelf=d.DeckShelf;
            Assert.IsNull(shelf.Entries[0]);
            g.Activate(1);g.Activate(3);g.Activate(5);
            yield return null;
            foreach(var entry in shelf.Entries)Assert.AreEqual("guard",entry.main[0]);
            g.Activate(6);g.Activate(9);
            Assert.AreEqual("volta",d.Main[0]);
            g.Activate(12);g.Activate(1);
            Assert.AreEqual(0,shelf.Confirm);
            yield return null;
            g.Back();
            Assert.AreEqual(-1,shelf.Confirm);
            Assert.AreEqual("guard",shelf.Entries[0].main[0]);
            g.Activate(0);
            Assert.AreEqual(Panel.Pairing,d.Page);
            Assert.AreEqual("guard",d.Main[0]);Assert.False(d.Ready);
            g.Activate(0);g.Activate(2);g.Activate(1);g.Activate(5);
            Assert.IsNotEmpty(d.Detail);
            g.Activate(12);g.Activate(1);
            Assert.AreEqual(-1,shelf.Confirm);
            Assert.IsNotEmpty(shelf.DraftIssue);
            Assert.AreEqual("guard",shelf.Entries[0].main[0]);
            g.Activate(2);
            Assert.IsEmpty(d.Detail);
            g.Activate(9);g.Activate(12);g.Activate(1);g.Activate(1);
            Assert.AreEqual("volta",shelf.Entries[0].main[0]);
            Assert.AreEqual("guard",shelf.Entries[1].main[0]);
            Assert.AreEqual("volta",d.Book.deck[0]);
            Assert.AreEqual("{}",journey.Data);
            g.Home();
        }

        [UnityTest] public IEnumerator LocalSeatsHaveIndependentCollectionsAndDrafts()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            g.SetRunSlot(new MemoryRunSlot());
            var d=g.Data;
            g.Activate(1);yield return Wait(g,Panel.Versus);
            g.Activate(0);yield return Wait(g,Panel.Pairing);
            g.Activate(0);g.Activate(1);g.Activate(12);g.Activate(1);g.Back();
            g.Back();yield return Wait(g,Panel.Versus);
            g.Activate(1);yield return Wait(g,Panel.Pairing);
            Assert.AreEqual("volta",d.Main[0]);
            g.Activate(12);
            Assert.AreEqual(0,d.DeckShelf.Profile);
            g.Activate(0);
            Assert.AreEqual("guard",d.Main[0]);
            g.Activate(8);
            Assert.AreEqual(1,d.Side);
            g.Activate(12);
            Assert.AreEqual(1,d.DeckShelf.Profile);
            Assert.IsNull(d.DeckShelf.Entries[0]);
            g.Activate(1);
            Assert.AreEqual("volta",d.DeckShelf.Entries[0].main[0]);
            g.Back();
            Assert.AreEqual("guard",d.Rival[0]);
            g.Activate(8);yield return Wait(g,Panel.Field);
            Assert.AreEqual("guard",d.Fight.A.Hand[0].id);
            Assert.AreEqual("volta",d.Fight.B.Hand[0].id);
            g.Home();
        }
    }
}
