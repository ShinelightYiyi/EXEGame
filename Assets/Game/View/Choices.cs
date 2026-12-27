using UnityEngine;
using static Neon.Ink;
using static UnityEngine.TextAnchor;

namespace Neon
{
    public sealed partial class Interface
    {
        public void Choice(Run run)
        {
            switch(run.Stage)
            {
                case Stage.Loot:Loot(run);break;
                case Stage.Fork:Fork(run);break;
                case Stage.Workshop:Shop(run);break;
                case Stage.Victory:case Stage.Defeat:End(run);break;
            }
        }
        void Loot(Run run)
        {
            Frame("选择技能",run.Elite?"获得模块    /    "+RelicNames[(int)run.Prize]:"生命    "+run.Hp+" / "+run.MaxHp);
            for(int i=0;i<run.Offers.Count;i++)
            {
                float x=138+i*450;
                var s=run.Offers[i];var on=Hot(i,x,321,416,316);
                p.Rect(x+6,328,416,316,Alpha(Navy,.18f));p.Rect(x,321,416,316,on?Navy:Paper);
                p.Box(x,321,416,316,2,Navy);p.Rect(x,321,416,6,s.tint);
                Color c=on?Paper:Navy;
                Caption("0"+(i+1),x+28,363,22,c,MiddleLeft,true);
                Caption(s.cost+" 能量",x+382,363,19,c,MiddleRight,true);
                p.Disc(new Vector2(x+208,408),47,Navy);
                Icon(s,new Vector2(x+208,408),30,s.tint);
                Caption(Short(s.title,12),x+208,501,29,c,MiddleCenter,true);
                Caption(Short(s.description,19),x+208,547,18,c,MiddleCenter);
                Caption(Summary(new Card(s)),x+208,598,19,on?s.tint:Teal,MiddleCenter,true);
            }
            Button(run.Offers.Count,"跳过并回复 16 生命",139,682,402);
            Caption("TAB   检查牌组     /     "+run.Deck.Count+" 张",1445,714,19,Soft,MiddleRight);
        }
        void Fork(Run run)
        {
            Frame("选择路线","生命   "+run.Hp+" / "+run.MaxHp+"       信用点   "+run.Credits);
            for(int i=0;i<2;i++)
            {
                float x=143+i*684;
                bool on=Hot(i,x,328,628,335);
                var c=on?Paper:Navy;var accent=i==0?on?Mint:Teal:on?Amber:Red;
                p.Rect(x,328,628,335,on?Navy:Paper);p.Box(x,328,628,335,2,Navy);
                Caption(i==0?"01    /    常规路线":"02    /    危险路线",x+42,377,21,accent,MiddleLeft,true);
                Caption(run.Index==1?(i==0?"环线月台":"红区暗巷"):(i==0?"数据高架":"断电中枢"),x+41,459,44,c,MiddleLeft,true);
                Caption(i==0?"立即回复 22 生命":"强化敌人   ·   击破获得 "+RelicNames[(int)run.Prize],x+42,550,24,c);
                Caption(i==0?"胜利获得 30 信用点":RelicHints[(int)run.Prize],x+42,600,20,accent,MiddleLeft,true);
            }
        }
        public static readonly string[] Services={"修复  ·  回复 55 生命","强化  ·  指定技能数值 +50%","精简  ·  移除一张卡","储电环  ·  回能速度 +40%","离开车间"};
        void Shop(Run run)
        {
            Frame("改装车间","信用点  /  "+run.Credits);
            for(int i=0;i<5;i++)
            {
                var service=(Service)i;
                Button(i,Services[i],146,321+i*79,586,64);
                if(i<4)Caption(Run.Price(service)+" CR",752,353+i*79,20,run.Credits>=Run.Price(service)?Teal:Red);
            }
            Caption("生命    "+run.Hp+" / "+run.MaxHp,980,375,27);
            Caption("牌组    "+run.Deck.Count+" 张",980,445,27);
            Caption("选择强化或精简后，可指定要修改的卡。",980,526,20,Soft);
            Caption("装配与强化只在本局生效。",980,575,20,Soft);
        }
        public void Manifest(Run run,Page page,int offset)
        {
            bool view=page==Page.Deck;
            Frame(view?"当前牌组":page==Page.Trim?"选择移除目标":"选择强化目标","共 "+run.Deck.Count+" 张    /    ESC 返回");
            for(int i=offset;i<run.Deck.Count&&i<offset+8;i++)
            {
                int k=i-offset;
                float x=135+k%2*677,y=297+k/2*99;
                var card=run.Deck[i];var s=card.Data;
                bool on=Hot(i,x,y,651,87);
                var c=on?Paper:Navy;
                p.Rect(x,y,651,87,on?Navy:Paper);p.Box(x,y,651,87,2,Navy);
                p.Rect(x+16,y+12,62,62,Navy);Icon(s,new Vector2(x+47,y+43),21,s.tint);
                Caption(Short(s.title,9)+(card.Upgraded?"+":""),x+100,y+26,22,c,MiddleLeft,true);
                Caption(Short(s.description,21),x+100,y+60,17,on?Paper:Soft);
                Caption(Summary(card),x+626,y+26,17,on?s.tint:Teal,MiddleRight,true);
                Caption(s.cost+" 能量",x+626,y+60,16,c,MiddleRight);
            }
            for(int i=0;i<run.Relics.Count;i++)
            {
                int r=(int)run.Relics[i];
                Caption(RelicNames[r]+"   "+RelicHints[r],137,720+i*26,17,Teal);
            }
            if(run.Deck.Count>8)Caption("↑ ↓   翻页     "+(offset/8+1)+" / "+((run.Deck.Count+7)/8),983,740,19,Soft);
            Button(run.Deck.Count,"返回",1211,714,220,59);
        }
    }
}
