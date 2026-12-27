using System;
using UnityEngine;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        const int DeckRecordLimit=16384;
        readonly IRunSlot[,] sessionDecks=new IRunSlot[2,DuelDeckRecord.Slots];
        readonly string[] shelfOriginal=new string[DuelDeckRecord.Slots];
        int selectedBeforeShelf;
        bool isolatedShelf;

        sealed class LocalDeckSlot : IRunSlot
        {
            readonly string key;
            public LocalDeckSlot(int profile,int index)=>key="relay.duel.v1.p"+(profile+1)+"."+index;
            public string Read()=>PlayerPrefs.GetString(key,"");
            public void Write(string value)
            {
                PlayerPrefs.SetString(key,value);
                PlayerPrefs.Save();
            }
        }

        // Lazy, per-game storage. Automated players may be attached after construction.
        // LAN uses the local profile even when this player occupies the guest seat.
        int DeckProfile=>d.Mode==Mode.Local&&d.Side==1?1:0;
        bool PrivateDecks=>Automated||Application.isBatchMode||!(storage is LocalRunSlot)||
            Array.Exists(Environment.GetCommandLineArgs(),arg=>
                arg.StartsWith("-signal",StringComparison.OrdinalIgnoreCase)||arg=="-runTests"||arg=="-relayVerify");

        IRunSlot DeckStorage(int profile,int index)
        {
            if(!isolatedShelf)return new LocalDeckSlot(profile,index);
            return sessionDecks[profile,index]??=new MemoryRunSlot();
        }

        bool CanEditShelf=>!d.Ready&&(d.Mode==Mode.Cpu||d.Mode==Mode.Local||
            d.Mode==Mode.Network&&net.Phase==DuelPhase.Preparing&&!net.LocalReady);

        void OpenDeckShelf()
        {
            if(d.Page!=Panel.Pairing||!CanEditShelf)return;
            selectedBeforeShelf=d.Selection;
            isolatedShelf=PrivateDecks;
            var view=d.DeckShelf;
            view.Profile=DeckProfile;view.Confirm=-1;
            DuelDeckRecord.Validate(d.Book,d.Main,d.Spare,out view.DraftIssue);
            for(int i=0;i<DuelDeckRecord.Slots;i++)ReadDeck(i);
            Switch(Panel.DeckShelf);
        }

        void ReadDeck(int index)
        {
            var view=d.DeckShelf;
            view.Entries[index]=null;view.Issues[index]="";
            shelfOriginal[index]=null;
            string raw;
            try { raw=DeckStorage(view.Profile,index).Read()??""; }
            catch(Exception)
            {
                view.Issues[index]="无法读取本机记录，请稍后重试";
                return;
            }
            shelfOriginal[index]=raw;
            if(raw.Length==0)return;
            DuelDeckRecord entry=null;
            if(raw.Length<=DeckRecordLimit)
            {
                try { entry=JsonUtility.FromJson<DuelDeckRecord>(raw); }
                catch(ArgumentException) { }
            }
            if(entry==null) {view.Issues[index]="记录损坏或过长";return;}
            if(entry.Compatible(d.Book,out view.Issues[index]))view.Entries[index]=entry;
        }

        void LeaveDeckShelf()
        {
            if(d.Page!=Panel.DeckShelf)return;
            var view=d.DeckShelf;
            if(view.Confirm>=0)
            {
                int slot=view.Confirm;
                view.Confirm=-1;
                Switch(Panel.DeckShelf);d.Cursor=slot*2+1;
                return;
            }
            Switch(Panel.Pairing);
            d.Selection=selectedBeforeShelf;
            d.Cursor=12;
        }

        void ShelfClick(int index)
        {
            var view=d.DeckShelf;
            if(!CanEditShelf||DeckProfile!=view.Profile||isolatedShelf!=PrivateDecks)
            {
                view.Confirm=-1;
                LeaveDeckShelf();
                return;
            }
            bool confirming=view.Confirm>=0;
            if(index<0||index>(confirming?1:6))return;
            if(confirming?index==0:index==6){LeaveDeckShelf();return;}
            int slot=confirming?view.Confirm:index/2;
            string original=shelfOriginal[slot];
            // Avoid replacing a record modified externally while this page was open.
            ReadDeck(slot);
            if(shelfOriginal[slot]==null||shelfOriginal[slot]!=original)
            {
                view.Confirm=-1;Switch(Panel.DeckShelf);
                Message(shelfOriginal[slot]==null?"读取失败，未修改记录":"本机记录已变化，请重新选择",2);
                return;
            }
            if(!confirming&&index%2==0)
            {
                var entry=view.Entries[slot];
                if(entry==null)
                {
                    Message(string.IsNullOrEmpty(view.Issues[slot])?"这个位置尚未保存牌组":view.Issues[slot]);
                    return;
                }
                if(!entry.TryEquip(d.Book,d.Main,d.Spare,out string why)){Message(why);return;}
                d.Detail="";changed=false;
                Switch(Panel.Pairing);d.Cursor=8;
                Message("已装配牌组 0"+(slot+1)+"，确认后再准备");
                return;
            }
            if(!DuelDeckRecord.TryCreate(d.Book,d.Main,d.Spare,out var next,out view.DraftIssue))
            {
                if(confirming)LeaveDeckShelf();
                Message(view.DraftIssue);return;
            }
            if(!confirming&&original.Length>0)
            {
                view.Confirm=slot;
                Switch(Panel.DeckShelf);
                return;
            }
            if(confirming)LeaveDeckShelf();
            try
            {
                string raw=JsonUtility.ToJson(next);
                if(raw.Length>DeckRecordLimit){Message("记录过长，未保存");return;}
                DeckStorage(view.Profile,slot).Write(raw);
                ReadDeck(slot);
                if(shelfOriginal[slot]!=raw||view.Entries[slot]==null)
                {
                    Message("无法确认写入，请重新打开检查",2);
                    return;
                }
                d.Cursor=slot*2;
                Message("已保存至牌组 0"+(slot+1));
            }
            catch(Exception) {Message("保存失败，请检查本机存储空间",2);}
        }
    }
}
