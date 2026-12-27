using System;
using UnityEngine;

namespace Neon.Pulse
{
    // Runtime storage is separate from run validation. Injection keeps editor
    // tests, automated player routes and custom hosts off a user's local slot.
    public interface IRunSlot
    {
        string Read();
        void Write(string value);
    }

    public sealed class MemoryRunSlot : IRunSlot
    {
        public string Data;
        public string Read()=>Data;
        public void Write(string value)=>Data=value;
    }

    sealed class LocalRunSlot : IRunSlot
    {
        const string Key="relay.journey.v1";
        public string Read()=>PlayerPrefs.GetString(Key,"");
        public void Write(string value)
        {
            if(string.IsNullOrEmpty(value))PlayerPrefs.DeleteKey(Key);
            else PlayerPrefs.SetString(Key,value);
            PlayerPrefs.Save();
        }
    }

    public sealed partial class PulseGame
    {
        [Serializable] sealed class Record
        {
            public int format,version;
            public JourneySave data;
        }
        IRunSlot storage;
        int awaitingPreset=-1;
        bool automated;

        public bool Automated
        {
            get=>automated;
            set
            {
                if(automated==value)return;
                automated=value;
                if(value)SetBindings(null);
                else LoadBindings();
                SetRunSlot(value||Application.isBatchMode?new MemoryRunSlot():new LocalRunSlot());
            }
        }
        public void SetRunSlot(IRunSlot slot)
        {
            storage=slot??throw new ArgumentNullException(nameof(slot));
            ReadSlot();
        }
        void ReadSlot()
        {
            d.Saved=null;d.SlotIssue="";
            try
            {
                string json=storage.Read();
                if(string.IsNullOrWhiteSpace(json))return;
                if(json.Length<131072)
                {
                    var record=JsonUtility.FromJson<Record>(json);
                    if(record!=null&&record.format==1&&record.version==d.Book.version&&
                       Journey.TryRestore(d.Book,record.data,out _))
                    {
                        d.Saved=record.data;return;
                    }
                }
                d.SlotIssue="进度与当前版本或牌库不符";
            }
            catch(Exception)
            {
                d.SlotIssue="无法读取保存的进度";
            }
        }
        void SaveNode()
        {
            if(d.Trip==null||d.Mode!=Mode.Journey||d.Reviewing)return;
            try
            {
                var trip=d.Trip;
                if(trip.Node is Node.Lost or Node.Complete)
                {
                    storage.Write("");d.Saved=null;d.SlotIssue="";return;
                }
                var data=trip.ExportSave();
                if(data==null)
                {
                    d.SlotIssue="本次进度未通过校验，保留上次存档";return;
                }
                string json=JsonUtility.ToJson(new Record {format=1,version=d.Book.version,data=data});
                storage.Write(json);
                d.Saved=data;d.SlotIssue="";
            }
            catch(Exception)
            {
                d.SlotIssue="保存失败，请检查本机存储空间";
            }
        }
        static Panel SavedPage(Node node)=>node switch
        {
            Node.Spoils=>Panel.Loot,Node.Shop=>Panel.Workshop,Node.Route=>Panel.Route,_=>Panel.Briefing
        };
        void LoadRun()
        {
            if(!Journey.TryRestore(d.Book,d.Saved,out var trip,out var reason))
            {
                Message(reason,2);return;
            }
            d.Trip=trip;d.Fight=null;d.Side=0;d.Mode=Mode.Journey;
            d.SeedInput=trip.Seed.ToString();
            d.Slow=false;d.InputDelay=1;autoReplay=false;
            Go(SavedPage(trip.Node));
        }
        void StartPreset(int index)
        {
            if(string.IsNullOrEmpty(d.SeedInput))modeSeed=Environment.TickCount&int.MaxValue;
            else if(!int.TryParse(d.SeedInput,out modeSeed)||modeSeed<0)
            {
                Message("种子范围为 0 到 2147483647");
                d.Edit=0;return;
            }
            if(d.HasSlot){awaitingPreset=index;Switch(Panel.ReplaceRun);return;}
            NewTrip(index);
        }
    }
}
