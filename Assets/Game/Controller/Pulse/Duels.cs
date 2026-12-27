using System;
using System.Collections.Generic;
using UnityEngine;
using Neon.Net;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        readonly List<string> previousMain=new(),previousSpare=new();
        DuelPhase seen;
        readonly LinkHistory linkHistory=new();
        float swapClock;
        bool changed,keepPairing;
        public int Port=LanRoom.DefaultPort;
        public bool LoopbackOnly;
        void DuelClick(int i)
        {
            if(d.Page==Panel.Versus)
            {
                if(i>=0&&i<=2)
                {
                    var issues=SignalDeck.Check(d.Book,d.Book.openings?.standard,d.Book.reserve);
                    if(d.Book.reserve==null||issues.Count>0)
                    {
                        Message("请在战斗设计器检查标准赛预设    /    "+(issues.Count==0?"备牌缺失":issues[0]),3);
                        return;
                    }
                }
                switch(i)
                {
                    case 0:case 1:
                        d.Mode=i==0?Mode.Cpu:Mode.Local;
                        d.Side=0;d.Round=1;d.InputDelay=1;
                        d.Ready=false;d.PeerReady=i==0;d.ScoreA=d.ScoreB=d.ScoreDraws=0;d.Winner=-1;
                        d.ResetDeck();d.Rival.Clear();d.RivalSpare.Clear();
                        d.Rival.AddRange(d.Main);d.RivalSpare.AddRange(d.Spare);
                        d.Detail="";modeSeed=Environment.TickCount;
                        Go(Panel.Pairing);break;
                    case 2:BeginConnectionSetup();break;
                    case 3:d.Level=(d.Level+1)%3;PlayerPrefs.SetInt("relay.cpu",d.Level);break;
                    case 4:Transition(Home);break;
                }
                return;
            }
            if(d.Page==Panel.Connect)
            {
                if(i==0||i==1||i==5){d.Edit=i==5?2:i;return;}
                d.Edit=-1;
                if(i==4){Back();return;}
                if(i==6){d.RoomCode=NextRoomCode();return;}
                if(i==7){PasteInvitation();return;}
                if(i==8){d.LocalOnly=LoopbackOnly||!d.LocalOnly;return;}
                if(i!=2&&i!=3)return;
                if(!RoomInvite.ValidCode(d.RoomCode)){Message("请输入六位数字房间码");return;}
                if(!RoomInvite.ValidPort(d.PortText,out int port)){Message("TCP 端口可填 1024 至 65535");return;}
                d.Host=i==2;
                if(!d.Host&&(!RoomInvite.Local(d.Address)||LoopbackOnly&&!d.Address.StartsWith("127.",StringComparison.Ordinal)))
                {Message("请输入本机或局域网的 IPv4 地址");return;}
                Port=port;d.LocalOnly|=LoopbackOnly;
                bool ok=d.Host?net.Host(Port,d.RoomCode,!d.LocalOnly):net.Join(d.Address,Port,d.RoomCode);
                if(!ok){Message(net.LastError,3);return;}
                Application.runInBackground=true;
                linkHistory.Reset();d.LinkMatch=d.LinkRound=default;d.ShowLink=false;
                d.Side=net.LocalSide;d.Mode=Mode.Network;d.Trip=null;
                // The guest address field belongs to the user. Keep it intact when hosting.
                d.RoomAddress=d.Address;d.Peers="";
                if(d.Host)
                {
                    var local=net.Room.LocalAddresses;
                    d.RoomAddress=Array.Find(local,ip=>!ip.StartsWith("127.")&&!ip.StartsWith("169.254."))
                        ??Array.Find(local,ip=>!ip.StartsWith("127."))??"127.0.0.1";
                    d.Peers=string.Join("     ",Array.FindAll(local,ip=>ip!=d.RoomAddress&&!ip.StartsWith("127.")));
                }
                d.Status=d.Host&&d.LocalOnly?"仅接受本机连接。":"在同一局域网中使用相同房间码。";
                d.NetworkLabel=d.Host?"房间已创建":"正在连接";
                d.Countdown=0;settling=keepPairing=false;
                d.Rejoin=d.Paused=false;d.Rtt=-1;d.Winner=-1;d.Fight=null;
                seen=DuelPhase.Waiting;Switch(Panel.Room);
                return;
            }
            if(d.Page==Panel.Room){RoomAction(i);return;}
            if(d.Page==Panel.DeckShelf){ShelfClick(i);return;}
            if(d.Page==Panel.Loadout)
            {
                if(i<d.Book.skills.Count)
                {
                    if(d.Main.Count!=6||d.Spare.Count!=2||(uint)d.Replacing>=8)
                    {Switch(loadoutParent);Message("配牌已变化，请重新选择牌位");return;}
                    string id=d.Book.skills[i].id;
                    int old=d.Main.IndexOf(id);
                    if(old<0&&d.Spare.Contains(id))old=d.Spare.IndexOf(id)+6;
                    if(old>=0)SetSlot(old,GetSlot(d.Replacing));
                    SetSlot(d.Replacing,id);CheckDeck();
                }
                Switch(loadoutParent);return;
            }
            if(i==10){Back();return;}
            if(d.Ready)return;
            if(i==12){OpenDeckShelf();return;}
            bool between=d.Page==Panel.Interval;
            if(i>=0&&i<8)
            {
                if(d.Main.Count!=6||d.Spare.Count!=2||d.Selection>=8)
                {d.Selection=-1;Message("需要六张主牌和两张备牌，请重置牌组");return;}
                if(d.Selection==-1){d.Selection=i;return;}
                if(d.Selection==i){d.Selection=-1;return;}
                if(between&&((d.Selection<6)==(i<6)||changed))
                {
                    Message("局间只能交换一对主备牌，重置后可重新选");d.Selection=-1;return;
                }
                string card=GetSlot(i);
                SetSlot(i,GetSlot(d.Selection));SetSlot(d.Selection,card);
                ui.Exchange(d.Selection,i);
                changed=true;d.Selection=-1;CheckDeck();return;
            }
            if(i==11&&!between)
            {
                if(d.Selection<0){Message("请先选一个要替换的牌位");return;}
                d.Replacing=d.Selection;loadoutParent=d.Page;Switch(Panel.Loadout);return;
            }
            if(i==9)
            {
                if(between)RestoreDeck();else d.ResetDeck();
                d.Selection=-1;CheckDeck();return;
            }
            if(i==8)SubmitDeck(between);
        }

        string GetSlot(int i)=>i<6?d.Main[i]:d.Spare[i-6];
        void SetSlot(int i,string id)
        {
            if(i<6)d.Main[i]=id;else d.Spare[i-6]=id;
        }
        bool CheckDeck()
        {
            var list=SignalDeck.Check(d.Book,d.Main,d.Spare);
            d.Detail=list.Count>0?list[0]:"";
            return list.Count==0;
        }
        void SaveDeck()
        {
            previousMain.Clear();previousMain.AddRange(d.Main);
            previousSpare.Clear();previousSpare.AddRange(d.Spare);changed=false;
        }
        void RestoreDeck()
        {
            d.Main.Clear();d.Main.AddRange(previousMain);
            d.Spare.Clear();d.Spare.AddRange(previousSpare);changed=false;
            CheckDeck();
        }
        void SwapPlayers()
        {
            string[] first=d.Main.ToArray(),second=d.Spare.ToArray();
            d.Main.Clear();d.Main.AddRange(d.Rival);d.Spare.Clear();d.Spare.AddRange(d.RivalSpare);
            d.Rival.Clear();d.Rival.AddRange(first);d.RivalSpare.Clear();d.RivalSpare.AddRange(second);
            d.Side=1-d.Side;
            (d.ScoreA,d.ScoreB)=(d.ScoreB,d.ScoreA);
        }
        void SubmitDeck(bool between)
        {
            if(!CheckDeck()){Message(d.Detail);return;}
            if(d.Mode==Mode.Network)
            {
                if(net.Ready(d.Main,d.Spare)){d.Ready=true;d.Selection=-1;}
                else Message(net.LastError);
                return;
            }
            if(d.Mode==Mode.Local)
            {
                SwapPlayers();
                if(d.Side==1)
                {
                    SaveDeck();d.PeerReady=true;
                    if(between)swapClock=d.Seconds=15;
                    Switch(between?Panel.Interval:Panel.Pairing);
                    Message("请交给 P2 确认构筑");return;
                }
            }
            if(between)d.Round++;
            roundSeed=unchecked(modeSeed+d.Round*199);
            var f=new Fight(d.Book,roundSeed,true);
            int start=d.Round%2==1?5:9;
            f.AddHero(0,start,d.Main);f.AddHero(1,start,d.Rival);
            auto[1]=d.Mode==Mode.Cpu?new Pilot(roundSeed,d.Level):null;
            d.Detail="";d.Side=0;
            StartField(f);d.Countdown=Fight.Hz*3;
        }
        void Interval()
        {
            d.Ready=false;d.PeerReady=d.Mode==Mode.Cpu;d.Detail="";
            if(d.Mode==Mode.Network)NetworkDeck();
            SaveDeck();swapClock=d.Seconds=15;Switch(Panel.Interval);
        }
        void BreakClock(float dt)
        {
            swapClock-=dt;d.Seconds=Mathf.CeilToInt(Math.Max(0,swapClock));
            if(swapClock<=0)
            {
                RestoreDeck();SubmitDeck(true);
            }
        }
        void ScoreOffline()
        {
            int win=d.Fight.Winner;
            if(win==0)d.ScoreA++;
            if(win==1)d.ScoreB++;
            d.ScoreDraws=win==2?d.ScoreDraws+1:0;
            d.Winner=d.ScoreA>=2?0:d.ScoreB>=2?1:d.ScoreDraws>=2?2:-1;
        }
        void NetworkDeck()
        {
            d.Main.Clear();d.Main.AddRange(net.LocalDeck);
            d.Spare.Clear();d.Spare.AddRange(net.LocalReserve);
            d.Ready=net.LocalReady;d.PeerReady=net.RemoteReady;
        }
        void Pump(float dt)
        {
            if(Automated&&SimulatedA.Key!=Act.Idle)first=SimulatedA;
            net.Pump(dt,d.Page==Panel.Field&&!settling&&!d.Reviewing?first:default,Present);
            linkHistory.Observe(Time.realtimeSinceStartupAsDouble,net.MatchNumber,net.Round,
                net.Phase==DuelPhase.Fighting,net.Fight?.Tick??0,net.Room.RttMs,net.InputDelayMs,
                net.LocalMissedEdges,net.LateShotCount,net.DisconnectCount);
            if(net.Phase==DuelPhase.Finished)
            {
                d.LinkRound=linkHistory.Round;
                d.LinkMatch=linkHistory.Match;
            }
            first=SimulatedA=default;
            d.Rtt=net.Room.RttMs;d.InputDelay=net.InputDelayTicks;
            d.ScoreA=d.Side==0?net.WinsA:net.WinsB;d.ScoreB=d.Side==0?net.WinsB:net.WinsA;
            d.Round=net.Round;d.Winner=net.Winner;
            d.Ready=net.LocalReady;d.PeerReady=net.RemoteReady;
            d.MatchNo=net.MatchNumber;d.CanRematch=net.CanRematch;
            d.Voted=net.LocalRematch;d.PeerVoted=net.RemoteRematch;d.VoteLocked=net.RematchLocked;
            var phase=net.Phase;
            if(phase==DuelPhase.Finished)d.CanReplay=net.ReplayTicks>0;
            if(d.Reviewing&&phase!=DuelPhase.Finished)EndReplay();
            bool change=seen!=phase;seen=phase;
            if(phase==DuelPhase.Offline||phase==DuelPhase.Waiting&&
                (net.Room.State==RoomState.Failed||net.Room.State==RoomState.Disconnected))
            {
                string reason=net.LastError;net.Close();d.Mode=Mode.Cpu;d.Side=0;
                settling=false;d.Rejoin=d.Paused=false;d.Fight=null;
                d.Countdown=0;d.InputDelay=1;
                Application.runInBackground=background;
                Switch(Panel.Connect);
                d.Status=string.IsNullOrEmpty(reason)?"无法连接房间":reason;return;
            }
            if(phase==DuelPhase.Waiting)
            {
                d.NetworkLabel=d.Host?"房间已创建":"正在连接";
                if(!string.IsNullOrEmpty(net.LastError))d.Status=net.LastError;
                return;
            }
            if(phase==DuelPhase.Reconnecting)
            {
                if(change)
                {
                    keepPairing=d.Page is Panel.Pairing or Panel.Loadout or Panel.DeckShelf;
                    d.DeckShelf.Confirm=-1;
                }
                settling=false;d.Countdown=0;d.Rejoin=d.Paused=true;
                int seconds=net.ReconnectSecondsLeft;
                d.Status=seconds>0?"等待重连    "+seconds+" 秒":
                    d.Host?"等待原访客重连。如对方已退出，请重新开房。":"正在重新连接房主，可按 ESC 离开。";
                d.NetworkLabel="连接中断";
                if(d.Page!=Panel.Room)Switch(Panel.Room);
                return;
            }
            d.Rejoin=d.Paused=false;
            if(phase==DuelPhase.Preparing)
            {
                if(change)
                {
                    if(keepPairing&&!net.LocalReady)CheckDeck();
                    else {NetworkDeck();d.Detail="";}
                    keepPairing=false;d.Status="";d.Fight=null;d.CanReplay=d.ShowLink=false;
                    settling=false;d.ReplayEnd=0;
                    Switch(Panel.Pairing);
                }
                return;
            }
            if(phase==DuelPhase.Countdown||phase==DuelPhase.Fighting)
            {
                // Do not show another battle intro and outro for an already scored round.
                if(net.Resuming&&net.Fight.Ended)
                {
                    settling=false;d.Fight=net.Fight;d.Countdown=net.CountdownTicks;
                    d.NetworkLabel="连接已恢复";d.Status="局间倒计时已暂停。";
                    if(d.Page!=Panel.Room)Switch(Panel.Room);
                    return;
                }
                if(d.Fight!=net.Fight)StartField(net.Fight,net.Resuming);
                if(d.Page==Panel.Room)Switch(Panel.Field);
                d.Countdown=phase==DuelPhase.Countdown?Math.Max(1,net.CountdownTicks):0;
                d.Tip=net.NetworkWarning;
                return;
            }
            if(phase==DuelPhase.Finished||phase==DuelPhase.Intermission)
            {
                d.Countdown=0;
                if(change)
                {
                    if(net.ForfeitSide>=0)
                    {
                        settling=false;d.Fight=net.Fight;
                        d.Detail=(net.ForfeitSide==d.Side?"我方":"对方")+
                            (net.DisconnectCount>=2?"再次断线，本场判负":"重连超时，本场判负");
                        Switch(Panel.Result);return;
                    }
                    if(d.Page==Panel.Room)
                    {
                        settling=false;d.Fight=net.Fight;
                        if(phase==DuelPhase.Intermission)Interval();
                        else Switch(Panel.Result);
                    }
                    else
                    {
                        if(d.Fight!=net.Fight)StartField(net.Fight,true);
                        if(d.Page==Panel.Leave)Switch(Panel.Field);
                        EndField();
                    }
                }
                if(settling)SettleStep(dt);
                if(phase==DuelPhase.Intermission)d.Seconds=(net.CountdownTicks+119)/120;
                else if(d.Page==Panel.Result&&net.ForfeitSide<0)
                    d.Detail="往返  "+d.Rtt+" ms     /     输入缓冲  "+net.InputDelayMs+" ms     /     迟到操作  "+net.LocalMissedEdges+
                        "     /     迟到连射  "+net.LateShotCount;
            }
        }
    }
}
