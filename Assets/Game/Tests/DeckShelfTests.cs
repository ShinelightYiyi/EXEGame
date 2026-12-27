using System.Collections.Generic;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class DeckShelfTests
    {
        CombatBook book;

        [SetUp] public void SetUp()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }

        [TearDown] public void TearDown()=>Object.DestroyImmediate(book);

        DuelDeckRecord Save()
        {
            Assert.True(DuelDeckRecord.TryCreate(book,book.deck,book.reserve,out var entry,out var issue),issue);
            return entry;
        }

        void Refuse(DuelDeckRecord entry)
        {
            var main=new List<string>{"unchanged"};
            var reserve=new List<string>{"kept"};
            Assert.False(entry.TryEquip(book,main,reserve,out var why));
            Assert.IsNotEmpty(why);
            CollectionAssert.AreEqual(new[]{"unchanged"},main);
            CollectionAssert.AreEqual(new[]{"kept"},reserve);
        }

        [Test] public void OrderedMainAndReserveRoundTripByIdWithoutAliasing()
        {
            var main=new List<string>(book.deck);
            var spare=new List<string>(book.reserve);
            (main[0],main[1])=(main[1],main[0]);
            (main[2],spare[0])=(spare[0],main[2]);
            Assert.True(DuelDeckRecord.TryCreate(book,main,spare,out var item,out var error),error);
            main.Clear();spare.Clear();
            book.skills.Reverse();
            var restored=JsonUtility.FromJson<DuelDeckRecord>(JsonUtility.ToJson(item));
            Assert.True(restored.TryEquip(book,main,spare,out var issue),issue);
            CollectionAssert.AreEqual(new[]{"guard","volta","twin","tag","wisp","lance"},main);
            CollectionAssert.AreEqual(new[]{"arc","jolt"},spare);
            main[0]="changed";spare[0]="changed";
            Assert.AreEqual("guard",restored.main[0]);
            Assert.AreEqual("arc",restored.reserve[0]);
            Assert.False(restored.TryEquip(book,book.deck,book.reserve,out _));
            Assert.AreEqual("volta",book.deck[0]);
            Assert.AreEqual("twin",book.reserve[0]);
        }

        [Test] public void MissingMalformedDuplicateAndUnknownVersionRecordsKeepCurrentDraft()
        {
            Refuse(JsonUtility.FromJson<DuelDeckRecord>("{}"));
            var entry=Save();entry.format++;Refuse(entry);
            entry=Save();entry.version++;Refuse(entry);
            entry=Save();entry.main=null;Refuse(entry);
            entry=Save();entry.reserve=new[]{"arc"};Refuse(entry);
            entry=Save();entry.reserve[1]=entry.main[0];Refuse(entry);
            entry=Save();entry.main[5]=entry.main[1];Refuse(entry);
            entry=Save();entry.main[1]=null;Refuse(entry);
            entry=Save();entry.reserve[0]="missing";Refuse(entry);
            entry=Save();entry.main[4]="";Refuse(entry);
        }

        [Test] public void ChangedCardRulesAreRevalidatedAtEquipTime()
        {
            var entry=Save();
            var skill=book.Find("volta");
            skill.cost=10;
            Refuse(entry);
            skill.cost=1;
            Assert.True(entry.Compatible(book,out _));
            book.skills.Add(skill);
            Refuse(entry);
            book.skills.RemoveAll(s=>s.id=="volta");
            Refuse(entry);
        }

        [Test] public void SaveRejectsUnusableOpenersAndMissingReserve()
        {
            var main=new List<string>(book.deck);
            (main[0],main[2])=(main[2],main[0]);
            (main[1],main[5])=(main[5],main[1]);
            Assert.False(DuelDeckRecord.TryCreate(book,main,book.reserve,out var entry,out var issue));
            Assert.Null(entry);
            Assert.IsNotEmpty(issue);
            Assert.False(DuelDeckRecord.TryCreate(book,book.deck,null,out _,out _));
            Assert.False(DuelDeckRecord.TryCreate(book,book.deck,new[]{book.deck[0],"jolt"},out _,out _));
            Assert.False(DuelDeckRecord.TryCreate(null,book.deck,book.reserve,out _,out _));
        }
    }
}
