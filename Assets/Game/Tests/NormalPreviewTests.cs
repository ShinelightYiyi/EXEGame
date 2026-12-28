using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class NormalPreviewTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Clean()=>Object.DestroyImmediate(book);

        [TestCase(0,30,40,36,40,40,34)]
        [TestCase(1,27,37,33,37,37,31)]
        [TestCase(2,39,61,57,61,61,55)]
        [TestCase(3,33,42,39,43,1,36)]
        public void ExposesSubmissionOffsetsRelativeToAttackStart(int index,int impact,int blade,int card,int guard,int move,int centre)
        {
            Assert.IsTrue(NormalPreview.TryCreate(book,index,out var q));
            Assert.AreEqual(impact,q.Impact);
            Assert.AreEqual(blade,q.Ready(Act.Blade));
            Assert.AreEqual(centre,q.Centre(Act.Blade));
            Assert.AreEqual(card,q.Ready(Act.Left));
            Assert.AreEqual(guard,q.First(Act.Guard));
            Assert.AreEqual(move,q.Ready(Act.Step));
            Assert.AreEqual(InputPhase.Ready,q.At(Act.Guard,guard).Phase);
            Assert.AreEqual(InputPhase.Locked,q.At(Act.Guard,guard-1).Phase);
            Assert.AreEqual(InputPhase.Window,q.At(Act.Blade,blade-12).Phase);
            Assert.AreEqual(InputPhase.Locked,q.At(Act.Blade,blade-13).Phase);
        }

        [Test] public void ObservesEditedValuesWithoutModifyingTheAsset()
        {
            book.rules.finisherExtra=29;
            book.rules.bufferTicks=0;
            var before=JsonUtility.ToJson(book);
            Assert.IsTrue(NormalPreview.TryCreate(book,2,out var q));
            Assert.AreEqual(78,q.First(Act.Blade));
            Assert.AreEqual(InputPhase.Locked,q.At(Act.Blade,77).Phase);
            Assert.AreEqual(before,JsonUtility.ToJson(book));
        }

        [Test] public void SkipsInvalidEditsUntilTheNextValidSample()
        {
            book.rules.bladeTicks[0]=0;
            Assert.IsFalse(NormalPreview.TryCreate(book,0,out _));
            book.rules.bladeTicks[0]=26;
            Assert.IsTrue(NormalPreview.TryCreate(book,0,out var q));
            Assert.AreEqual(26,q.Impact);
            Assert.IsFalse(NormalPreview.TryCreate(book,4,out _));
        }
    }
}
