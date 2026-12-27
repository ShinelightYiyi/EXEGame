using NUnit.Framework;
using Neon.Pulse;
namespace Neon.Tests
{
    public sealed class CatalogTests
    {
        [TestCase(0,0,0,1)]
        [TestCase(12,0,12,1)]
        [TestCase(13,9,1,2)]
        [TestCase(36,2,12,3)]
        public void EveryVisibleIndexMapsToExactlyOneSkill(int n,int page,int visible,int pages)
        {
            var p=new CatalogPage(n,page);
            Assert.AreEqual(visible,p.Visible);
            Assert.AreEqual(pages,p.Pages);
            Assert.AreEqual(-1,p.Slot(-1));
            Assert.AreEqual(-1,p.Slot(visible));
            for(int i=0;i<visible;i++)Assert.AreEqual(n-visible+i,p.Slot(i));
            Assert.AreEqual(0,p.Turn(visible));
            Assert.AreEqual(pages==1?0:1,p.Turn(visible+2));
            Assert.AreEqual(pages==1?0:-1,p.Turn(visible+1));
            Assert.AreEqual(0,p.Change(1));
            Assert.AreEqual(pages-1,new CatalogPage(n,0).Change(-1));
        }
        [TestCase("第一段文字放在这里，第二段短。",9)]
        [TestCase("造成 118 点伤害。换牌冷却增加 1 秒。",5)]
        [TestCase("甲乙丙丁。换行吧",4)]
        [TestCase("甲乙丙丁\r\n第一行。\n第二行。",5)]
        public void CopyKeepsNumbersAndChinesePunctuationIntact(string body,int count)
        {
            int start=0;
            string all="";
            while(start<body.Length)
            {
                int previous=start;
                string line=CardText.Line(body,ref start,count,false);
                Assert.Greater(start,previous);
                Assert.False(line.StartsWith("。")||line.StartsWith("，"),line);
                if(line.Contains("11"))StringAssert.Contains("118",line);
                all+=line;
            }
            string Clean(string input)=>input.Replace(" ","").Replace("\n","").Replace("\r","");
            Assert.AreEqual(Clean(body),Clean(all));
        }
    }
}
