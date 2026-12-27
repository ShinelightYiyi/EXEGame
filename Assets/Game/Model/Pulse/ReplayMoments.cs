using System;

namespace Neon.Pulse
{
    // Reasons describe the simulation, never an inferred keypress or player intent.
    public enum ReplayGuard
    {
        None, Perfect, Reduced, White, Unblockable, Expired, Moving, Stunned, Recovering, Unprotected
    }

    public readonly struct ReplayMoment
    {
        public readonly int Tick, Side, UnitId, Value;
        public readonly bool IsLocal;
        public readonly PulseEvent Kind;
        public readonly AttackKind Attack;
        public readonly ReplayGuard Guard;
        public readonly string Label, Hint;

        internal ReplayMoment(int tick, Unit actor, int side, PulseEvent kind, int value,
            AttackKind attack, ReplayGuard guard, string label, string hint)
        {
            Tick = tick; Side = actor.Side; UnitId = actor.Id; IsLocal = Side == side;
            Kind = kind; Value = value; Attack = attack; Guard = guard;
            Label = (IsLocal ? "我方" : actor.Enemy != null ? "敌方" : "对方") + label;
            Hint = hint;
        }
    }

    // Record after a live Step, query without seeking or retaining the mutable Fight.
    // Original owner IDs are preserved, including multiple enemies on the same team.
    public sealed class ReplayMoments
    {
        public const int MaxCapacity = 2048;
        readonly ReplayMoment[] entries;
        readonly Evidence[] evidence = new Evidence[2];
        int first, localSide;

        public int Count { get; private set; }
        public bool Truncated { get; private set; }
        public int LastRecordedTick { get; private set; }

        public ReplayMoments(int side = 0, int capacity = 256)
        {
            if (capacity < 1 || capacity > MaxCapacity) throw new ArgumentOutOfRangeException(nameof(capacity));
            entries = new ReplayMoment[capacity];
            Reset(side);
        }

        public void Reset(int side = 0)
        {
            if (side != 0 && side != 1) throw new ArgumentOutOfRangeException(nameof(side));
            localSide = side;
            first = Count = 0;
            LastRecordedTick = -1;
            Truncated = false;
            Array.Clear(entries, 0, entries.Length);
            Array.Clear(evidence, 0, evidence.Length);
        }

        public ReplayMoment this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                return entries[(first + index) % entries.Length];
            }
        }

        void Add(ReplayMoment moment)
        {
            if (Count == entries.Length)
            {
                first = (first + 1) % entries.Length;
                Count--;
                Truncated = true;
            }
            entries[(first + Count++) % entries.Length] = moment;
        }

        // The lower bound excludes the requested tick when stepping backwards.
        // The upper bound skips every simultaneous event when stepping forwards.
        int Bound(int tick, bool upper)
        {
            int lo = 0, hi = Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1, t = this[mid].Tick;
                if (t < tick || (upper && t == tick)) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        public int PreviousTick(int tick)
        {
            int i = Bound(tick, false) - 1;
            return i < 0 ? -1 : this[i].Tick;
        }

        public int NextTick(int tick)
        {
            int i = Bound(tick, true);
            return i == Count ? -1 : this[i].Tick;
        }

        static int Priority(ReplayMoment m) => (m.IsLocal ? 4 : 0) +
            (m.Kind == PulseEvent.Drop ? 3 : m.Kind == PulseEvent.Perfect ? 2 : m.Kind == PulseEvent.Cast ? 1 : 0);

        public bool TryAtOrBefore(int tick, out ReplayMoment moment)
        {
            int i = Bound(tick, true) - 1;
            if (i < 0) { moment = default; return false; }
            moment = this[i];
            while (--i >= 0 && this[i].Tick == moment.Tick)
                if (Priority(this[i]) > Priority(moment)) moment = this[i];
            return true;
        }

        public bool TryAt(int tick, out ReplayMoment moment)
        {
            if (TryAtOrBefore(tick, out moment) && moment.Tick == tick) return true;
            moment = default;
            return false;
        }

        // Pass only orders actually supplied to Step. With events alone, no refused
        // input is inferred. Repeated/reviewed timeline prefixes do not edit the index.
        public void Record(Fight f, Order a = default, Order b = default)
        {
            if (f == null || f.Tick <= LastRecordedTick) return;
            if (f.Tick != LastRecordedTick + 1) Array.Clear(evidence, 0, evidence.Length);
            LastRecordedTick = f.Tick;
            foreach (var u in f.Units)
            {
                if (u.Enemy != null || (uint)u.Side > 1) continue;
                evidence[u.Side].Observe(f, u, (u.Side == 0 ? a : b).Key == Act.Guard);
            }
            foreach (var e in f.Events)
            {
                if (e.Tick != f.Tick || (uint)e.Source >= (uint)f.Units.Count) continue;
                var u = f.Units[e.Source];
                var attack = e.Hit?.Kind ?? AttackKind.None;
                switch (e.Kind)
                {
                    case PulseEvent.Damage when e.Value > 0:
                        // Damage.Source is the recipient. Negative values mean full shield absorption.
                        var guard = Reason(f, u, e.Hit, out string hint);
                        Add(new ReplayMoment(f.Tick, u, localSide, e.Kind, e.Value, attack, guard,
                            (f.Training ? "模拟受伤 " : "受伤 ") + e.Value, hint));
                        break;
                    case PulseEvent.Perfect:
                        Add(new ReplayMoment(f.Tick, u, localSide, e.Kind, e.Value, attack, ReplayGuard.Perfect,
                            "完美格挡", GuardTiming(e.Value)));
                        break;
                    case PulseEvent.Cast when e.Hit?.Cast?.Action == Act.Finish:
                        Add(new ReplayMoment(f.Tick, u, localSide, e.Kind, 0, AttackKind.None, ReplayGuard.None,
                            "施放终式", FirstBeat(f, e.Hit.Cast, u.Side == localSide)));
                        break;
                    case PulseEvent.Drop:
                        AddDrop(f.Tick, u);
                        break;
                }
            }
        }

        void AddDrop(int tick, Unit u)
        {
            // Drop has no Strike. Only attach facts from this unit's final positive
            // damage event at the same tick, never another actor or an earlier hit.
            for (int i = Count - 1; i >= 0 && this[i].Tick == tick; i--)
            {
                var m = this[i];
                if (m.UnitId != u.Id || m.Kind != PulseEvent.Damage) continue;
                Add(new ReplayMoment(tick, u, localSide, PulseEvent.Drop, 0, m.Attack, m.Guard,
                    "被击败", m.Hint.Length == 0 ? "" : "最后一击 · " + m.Hint));
                return;
            }
            Add(new ReplayMoment(tick, u, localSide, PulseEvent.Drop, 0, AttackKind.None,
                ReplayGuard.None, "被击败", ""));
        }

        static string FirstBeat(Fight f, Cast cast, bool local)
        {
            Strike first = null;
            foreach (var hit in f.Pending)
                if (hit.Cast == cast && hit.Attack && (first == null || hit.At < first.At ||
                    (hit.At == first.At && !hit.Blockable))) first = hit;
            if (first == null) return "";
            if (first.Kind == AttackKind.White) return local ? "首段白刃，不可格挡" : "首段白刃，需移位";
            return first.Blockable ? "首段可格挡" : "首段不可格挡";
        }

        static string GuardTiming(int ticks) => ticks == 0 ? "命中当刻格挡" : "提前 " + ticks + " 刻格挡";

        struct Evidence
        {
            public int UnitId, MissedAt, MissUntil, RefusedAt, PriorStun;
            public ReplayGuard Refusal;
            public bool ActionLocked;
            int stunUntil;

            public void Observe(Fight f, Unit u, bool requested)
            {
                if (u.Id != UnitId || u.LastGuard == f.Tick) this = default;
                UnitId = u.Id;
                PriorStun = stunUntil;
                stunUntil = u.StunUntil;
                foreach (var e in f.Events)
                {
                    if (e.Source != u.Id) continue;
                    if (e.Kind == PulseEvent.Perfect || e.Kind == PulseEvent.Block) return;
                    if (e.Kind != PulseEvent.Miss) continue;
                    MissedAt = f.Tick;
                    MissUntil = f.Tick + f.Rules.missRecovery;
                }
                if (!requested || u.Guarding || u.LastGuard == f.Tick || !u.Alive && u.HitAt != f.Tick) return;
                // Stun acquired in this tick's impact did not block this tick's input.
                Refusal = u.Arrival > f.Tick ? ReplayGuard.Moving :
                    PriorStun > f.Tick ? ReplayGuard.Stunned :
                    u.GuardReady > f.Tick ? ReplayGuard.Recovering : ReplayGuard.None;
                RefusedAt = f.Tick;
                ActionLocked = u.Action != Act.Idle && u.ActionEnd > f.Tick;
            }
        }

        ReplayGuard Reason(Fight f, Unit u, Strike hit, out string hint)
        {
            hint = "";
            if (hit == null) return ReplayGuard.None;
            if (hit.Kind == AttackKind.White) { hint = u.Side == localSide ? "白刃不可格挡，需移位" : "白刃不可格挡"; return ReplayGuard.White; }
            if (!hit.Blockable) { hint = "此招不可格挡"; return ReplayGuard.Unblockable; }
            if (u.Enemy != null || (uint)u.Side > 1) return ReplayGuard.None;
            // One ordinary guard reduces all blockable hits on that exact tick.
            foreach (var e in f.Events)
                if (e.Kind == PulseEvent.Block && e.Source == u.Id)
                {
                    hint = "普通格挡减伤，" + GuardTiming(e.Value);
                    return ReplayGuard.Reduced;
                }
            var ev = evidence[u.Side];
            if (ev.UnitId == u.Id)
            {
                if (ev.MissedAt >= hit.Warn && ev.MissUntil > f.Tick)
                {
                    hint = ev.MissedAt == f.Tick ? "命中当刻格挡已到期" :
                        "格挡早于命中 " + (f.Tick - ev.MissedAt) + " 刻结束";
                    return ReplayGuard.Expired;
                }
                if (ev.Refusal != ReplayGuard.None && ev.RefusedAt >= hit.Warn &&
                    f.Tick - ev.RefusedAt < f.Rules.guardTicks)
                {
                    string when = ev.RefusedAt == f.Tick ? "当刻" : (f.Tick - ev.RefusedAt) + " 刻前";
                    hint = when + (ev.Refusal == ReplayGuard.Moving ? "移动中，格挡未生效" :
                        ev.Refusal == ReplayGuard.Stunned ? "硬直中，格挡未生效" :
                        ev.ActionLocked ? "动作未结束，格挡未生效" : "格挡未就绪");
                    return ev.Refusal;
                }
                if (ev.PriorStun > f.Tick) { hint = "命中时处于硬直"; return ReplayGuard.Stunned; }
            }
            if (u.Arrival > f.Tick) { hint = "命中时仍在移动"; return ReplayGuard.Moving; }
            if (u.GuardReady > f.Tick) { hint = "命中时格挡未就绪"; return ReplayGuard.Recovering; }
            hint = "命中时没有有效格挡";
            return ReplayGuard.Unprotected;
        }
    }
}
