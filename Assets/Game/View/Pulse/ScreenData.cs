using System.Collections.Generic;

namespace Neon.Pulse
{
    public enum Panel
    {
        Home, Presets, Briefing, Field, Loot, Route, Workshop, Library, Recap, Result,
        Versus, Connect, Room, Pairing, Loadout, Interval, Practice, Guide, Settings, Pause, Leave, Exit, Resume, ReplaceRun, DeckShelf, Bindings, Mixer, ReadingResult, Response
    }
    public enum Mode { Journey, Training, Drill, Cpu, Local, Network, Playback, Reading, Rehearsal, Offence }
    public enum Shelf { Browse, Upgrade, Remove, Replace }
    // Read model for the UI. The presenter never writes battle state or opens a socket.
    public sealed class ScreenData
    {
        public CombatBook Book;
        public readonly BindingView Buttons=new();
        public readonly ReplayMoments Moments=new();
        public ButtonHints Keys=>Buttons.One;
        public bool Swap2,FrameHold,StepKey,ClearKey;
        public Order LabPending;
        public readonly ImpactMix Effects=new(),DraftEffects=new();
        public bool ReferenceEffects;
        public string ResponseCaption="";
        public int ResponseTick,Cycles;
        public readonly float[] Mix={1,1,1,1};
        public readonly DeckShelfView DeckShelf=new();
        public Panel Page;
        public Mode Mode;
        public Shelf Shelf;
        public int CardPage;
        public bool CatalogOpen=>Page==Panel.Loadout||Page==Panel.Library&&Mode==Mode.Training;
        public CatalogPage Catalog=>new(Book.skills.Count,CardPage);
        public Journey Trip;
        public ReadingTrial Reading;
        public OffenceTrial Offence;
        public JourneySave Saved;
        public string SlotIssue="";
        public bool HasSlot=>Saved!=null||!string.IsNullOrEmpty(SlotIssue);
        public Fight Fight;
        public int Side, Cursor, Selection=-1, Replacing=-1, Row, ScoreA, ScoreB, Round=1, Seconds, Rtt=-1;
        public int Lesson, Level=1, Winner=-1, Edit=-1, ReplayEnd, BoardPreview, ScoreDraws;
        public bool Muted,Reduced,Slow,Swap,Mouse,Host,Ready,PeerReady,Rejoin,Paused,Shared,Win,Learning;
        public float Clock,Age,NoticeTime,Power=1;
        public string Notice="",Tip="",Address="127.0.0.1",RoomCode="",NetworkLabel="",Peers="",Status="",Detail="";
        public readonly List<string> Main=new(),Spare=new(),Rival=new(),RivalSpare=new();
        public readonly List<string> PublicCards=new();
        public bool Inspect,Reviewing,FreezeReplay,CanReplay,CanRematch,Voted,PeerVoted,VoteLocked;
        public int MatchNo=1;
        public float ReplayRate=1;
        public string RoomAddress="",SeedInput="",PortText="28625";
        public bool LocalOnly,PinLocal,ShowLink;
        public LinkSummary LinkRound,LinkMatch;
        public int LastTick, LastTiming=999, Countdown, HeldCard=-1;
        public int InputDelay=1;
        public int PracticeTick,PracticeStart,ReferenceHp,PracticeHp=-1;
        public bool Rehearsing=>Mode==Mode.Rehearsal;
        public bool CanPractise=>Reviewing&&Mode==Mode.Playback&&Trip!=null&&ReplayEnd>0;
        public bool PlayingDuel=>Mode==Mode.Cpu||Mode==Mode.Local||Mode==Mode.Network;
        public Unit Player=>Fight.Units[Side];
        public int Sector=>Trip!=null?Trip.Sector:PlayingDuel?2:0;
        public void ResetDeck()
        {
            Main.Clear();Main.AddRange(Book.openings?.standard??Book.deck);
            Spare.Clear();Spare.AddRange(Book.reserve);
        }
    }
}
