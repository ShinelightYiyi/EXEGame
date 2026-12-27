using System;
using UnityEngine;

namespace Neon.Pulse
{
    // Opt-in Windows player probe. Drives the same menus and order channel as normal play.
    // No asset, save, score, network configuration or battle-model writes.
    public sealed class LinkProbe : MonoBehaviour
    {
        PulseGame game;
        ScreenData d;
        DuelSession net=>game.Link;
        bool host, done, paired, cutting, restored, voted, rematched, leaving;
        int firstLink, secondLink, frozenAt = -1, rounds, matches, reviews;
        int replayStart, replayLast, replayMode, missedAt = -1;
        ReplayMoments expected;
        float started, changedAt;
        string role, stage, frozenState, reportState;
        Fight report;

        public void Bind(PulseGame app, string[] args)
        {
            game = app;
            d = app.Data;
            host = Array.IndexOf(args, "-signalProbeHost") >= 0;
            bool join = Array.IndexOf(args, "-signalProbeJoin") >= 0;
            role = host ? "Host" : "Join";
            started = changedAt = Time.realtimeSinceStartup;
            int port = 29653, arg = Array.IndexOf(args, "-signalProbePort");
            if (host == join || (arg >= 0 && (arg + 1 >= args.Length || !int.TryParse(args[arg + 1], out port))) ||
                port < 1024 || port > 65535 || port == 28625 || port == 29651)
            {
                Finish(false, "Invalid probe role or port");
                return;
            }
            Application.runInBackground = true;
            app.Automated = true;
            app.LoopbackOnly = true;
            app.Port = port;
            app.Driver = Drive;
            Debug.Log($"PULSE_PROBE_START {role} port={port}");
        }

        static string State(Fight f) =>
            $"tick={f.Tick} hp={f.A.Hp}/{f.B.Hp} damage={f.A.Stats.Damage}/{f.B.Stats.Damage} " +
            $"points={f.A.Sp}/{f.B.Sp} cells={f.A.Cell}/{f.B.Cell} pending={f.Pending.Count} winner={f.Winner}";

        static void Check(bool pass, string reason)
        {
            if (!pass) throw new InvalidOperationException(reason);
        }

        void Finish(bool ok, string why)
        {
            if (done) return;
            done = true;
            string detail = ok ? $"rounds={rounds} matches={matches} reviews={reviews}" :
                $"{why} elapsed={Time.realtimeSinceStartup - started:F1}s stage={stage} page={d.Page} " +
                $"mode={d.Mode} phase={net.Phase} transport={net.Room.State} link={net.Room.SessionId} " +
                $"game={net.MatchNumber} round={net.Round} tick={net.Fight?.Tick} clock={net.CountdownTicks} " +
                $"losses={net.DisconnectCount} resume={net.Resuming} bound={net.Room.PeerBound} " +
                $"ready={net.LocalReady}/{net.RemoteReady} vote={net.LocalRematch}/{net.RemoteRematch} " +
                $"locked={net.RematchLocked} replay={d.Reviewing} reviewTick={d.Fight?.Tick} " +
                $"rtt={net.Room.RttMs} drops={net.DroppedInputs} busy={game.Busy} " +
                $"error={net.LastError} status={d.Status} notice={d.Notice}";
            Debug.Log("PULSE_PROBE_" + (ok ? "OK " : "FAILED ") + role + " " + detail);
            Application.Quit(ok ? 0 : 25);
        }

        void Drive(PulseGame app)
        {
            if (done) return;
            try
            {
                float now = Time.realtimeSinceStartup;
                string next = $"{d.Page}/{net.Phase}/{net.MatchNumber}/{net.Round}/{replayMode}";
                if (next != stage)
                {
                    stage = next;
                    changedAt = now;
                    Debug.Log("PULSE_PROBE_STAGE " + role + " " + stage);
                }
                Check(now - started < 175 && now - changedAt < 45, "Probe timeout");
                Check(app.LoopbackOnly, "Non-loopback transport disabled for probe");
                if (leaving)
                {
                    if (!app.Busy && d.Page == Panel.Versus && net.Phase == DuelPhase.Offline)
                        Finish(true, "");
                    return;
                }
                Check(net.ForfeitSide < 0 && !net.HostUnavailable, "Unexpected loss of session");
                if (net.Resuming) ObserveRecovery();
                if (d.Reviewing) { Review(); return; }
                if (app.Busy || d.Age < .16f) return;
                switch (d.Page)
                {
                    case Panel.Home: app.Activate(1); break;
                    case Panel.Versus: app.Activate(2); break;
                    case Panel.Connect:
                        Check(!paired, "Returned to connection setup");
                        if (!host && now - started < 2) return;
                        // Synthetic fixture, independent of any user's saved lobby.
                        d.RoomCode = (100000 + app.Port * 37 % 900000).ToString("D6");
                        d.Address = "127.0.0.1";
                        app.Activate(host ? 2 : 3);
                        Check(d.Page == Panel.Room, "Could not open probe socket");
                        if (host)
                        {
                            var ips = net.Room.LocalAddresses;
                            Check(ips.Length == 1 && ips[0] == "127.0.0.1", "Expected a single loopback bind");
                            Debug.Log("PULSE_PROBE_LISTENING");
                        }
                        break;
                    case Panel.Room: break;
                    case Panel.Pairing: Prepare(); break;
                    case Panel.Field: Play(); break;
                    case Panel.Interval:
                        if (d.Ready) return;
                        Check(d.Round == 1 && net.Phase == DuelPhase.Intermission, "Unexpected interval");
                        ObserveRound();
                        app.Activate(8);
                        Check(net.LocalReady || net.Phase == DuelPhase.Countdown, "Interval confirmation refused");
                        break;
                    case Panel.Result: Result(); break;
                    default: throw new InvalidOperationException("Unexpected menu");
                }
            }
            catch (Exception e) { Finish(false, e.GetType().Name + " " + e.Message); }
        }

        void Prepare()
        {
            if (d.Ready) return;
            Check(d.Mode == Mode.Network && net.Room.PeerBound && d.Side == (host ? 0 : 1) &&
                net.Phase == DuelPhase.Preparing && d.MatchNo == net.MatchNumber, "Seat or phase mismatch");
            Check(net.Room.RemoteAddress == "127.0.0.1", "Unexpected remote address");
            if (!paired)
            {
                Check(d.MatchNo == 1, "Unexpected initial match");
                firstLink = net.Room.SessionId;
                paired = true;
            }
            else
            {
                Check(!rematched && voted && reviews == 2 && d.MatchNo == 2 && d.Round == 1 &&
                    net.Room.SessionId == secondLink && d.ScoreA == 0 && d.ScoreB == 0 &&
                    net.DisconnectCount == 0 && !d.Reviewing && net.ReplayTicks == 0 && net.Fight == null,
                    "Rematch retained prior state or reconnected");
                rematched = true;
                Debug.Log("PULSE_PROBE_REMATCH match=2");
            }
            game.Activate(8);
            Check(net.LocalReady || net.Phase == DuelPhase.Countdown, "Preparation refused");
        }

        void ObserveRecovery()
        {
            Check(paired && d.MatchNo == 1 && d.Round == 2 && net.DisconnectCount == 1 &&
                net.Room.PeerBound && net.Room.SessionId != firstLink && net.CountdownTicks > 0 &&
                net.CountdownTicks <= 2 * Fight.Hz && net.Phase == DuelPhase.Countdown, "Bad resume handshake");
            if (frozenAt < 0)
            {
                secondLink = net.Room.SessionId;
                frozenAt = net.Fight.Tick;
                frozenState = State(net.Fight);
                Check(host || missedAt > 0 && missedAt <= frozenAt, "Probe missed the recovery gap");
                Debug.Log("PULSE_PROBE_FROZEN " + frozenState);
            }
            Check(net.Room.SessionId == secondLink && State(net.Fight) == frozenState,
                "Battle advanced while recovering");
        }

        void Play()
        {
            if (d.Countdown > 0 || net.Phase != DuelPhase.Fighting || d.Fight.Ended) return;
            Check(d.Fight == net.Fight && d.PublicCards.Count == 6, "Live view or public deck mismatch");
            var f = net.Fight;
            // Only the last round is reviewable. In this opt-in, two-process
            // loopback fixture let the host resolve one impending hit while
            // the guest is stalled, then close before polling the queued steps.
            if (!host && !cutting && d.MatchNo == 1 && d.Round == 2 && f.Tick >= 136 && f.B.Hp < f.B.Max)
            {
                foreach (var hit in f.Pending)
                {
                    if (!hit.Attack || !hit.Hits(f.B) || hit.At - f.Tick > 15) continue;
                    cutting = true;
                    missedAt = hit.At;
                    Debug.Log($"PULSE_PROBE_CUT tick={f.Tick} hit={missedAt}");
                    System.Threading.Thread.Sleep(250);
                    net.Room.DisconnectPeer();
                    return;
                }
            }
            if (!restored && frozenAt >= 0)
            {
                Check((host || cutting) && f.Tick >= frozenAt && net.DisconnectCount == 1, "Bad resume tick");
                restored = true;
                Debug.Log("PULSE_PROBE_RESTORED from=" + frozenAt);
            }
            // Reverse the faster shooter on the second match. No combat values are patched.
            if (host == (d.MatchNo == 1) || f.Tick % 165 < 36) game.SimulatedA = new Order(Act.Shot);
        }

        void ObserveRound()
        {
            var f = net.Fight;
            int index = (d.MatchNo - 1) * 2 + d.Round;
            Check((index == 1 || restored) && rounds + 1 == index && f == d.Fight && f.Ended &&
                f.Winner == d.MatchNo - 1 && f.A.Stats.Damage > 0 && f.B.Stats.Damage > 0,
                "Unexpected round result");
            Check(net.DisconnectCount == (index == 2 ? 1 : 0), "Wrong disconnect count");
            rounds = index;
            Debug.Log($"PULSE_PROBE_ROUND match={d.MatchNo} round={d.Round} " + State(f));
        }

        // Compare a separately reconstructed event stream with both the
        // three-second and the full replay. Never use the UI to derive expectations.
        void VerifyMoments()
        {
            if (expected == null)
            {
                expected = new ReplayMoments(d.Side);
                var cursor = net.OpenReplay(0);
                Check(cursor != null && cursor.Fight != report, "Missing independent replay");
                while (cursor.Step()) expected.Record(cursor.Fight);
            }
            var actual = d.Moments;
            Check(actual.Count > 0 && actual.Count == expected.Count && actual.LastRecordedTick == report.Tick,
                "Incomplete recovered timeline");
            for (int i = 0; i < actual.Count; i++)
            {
                var a = actual[i]; var b = expected[i];
                Check(a.Tick == b.Tick && a.UnitId == b.UnitId && a.Side == b.Side &&
                    a.IsLocal == (b.Side == d.Side) && a.Kind == b.Kind && a.Value == b.Value &&
                    a.Attack == b.Attack && a.Guard == b.Guard && a.Label == b.Label && a.Hint == b.Hint,
                    "Event or perspective mismatch at " + b.Tick);
            }
            int target = host ? actual.NextTick(-1) : missedAt;
            Check(actual.TryAt(target, out var marker) && (host || marker.IsLocal &&
                marker.Kind == PulseEvent.Damage && marker.Value > 0), "Recovered injury not indexed");
            Check(game.FocusReplay(target) && d.FreezeReplay && d.Fight.Tick == target &&
                game.FocusReplay(replayStart) && d.Fight.Tick == replayStart &&
                net.Fight == report && State(report) == reportState && actual.Count == expected.Count,
                "Review seek changed the score or index");
            d.FreezeReplay = false;
            Debug.Log($"PULSE_PROBE_MOMENTS {role} count={actual.Count} target={target} mode={replayMode}");
        }

        void Result()
        {
            if (matches < d.MatchNo)
            {
                ObserveRound();
                Check(d.Round == 2 && net.Phase == DuelPhase.Finished && d.Winner == d.MatchNo - 1 &&
                    net.Winner == d.Winner && net.WinsA == (d.MatchNo == 1 ? 2 : 0) &&
                    net.WinsB == (d.MatchNo == 1 ? 0 : 2) && d.ScoreA == (d.Side == d.Winner ? 2 : 0) &&
                    d.ScoreB == (d.Side == d.Winner ? 0 : 2), "Match result mismatch");
                matches = d.MatchNo;
                var link = d.LinkMatch;
                Check(link.Disconnects == (matches==1 ? 1 : 0) && link.RttSamples>0 &&
                    d.LinkRound.RttSamples>0 && link.BufferMs>0, "Match observations did not follow recovery or rematch");
                Debug.Log($"PULSE_PROBE_LINK match={matches} samples={link.RttSamples} median={link.MedianMs} p95={link.P95Ms} stalls={link.Stalls} bursts={link.Bursts} disconnects={link.Disconnects}");
                report = net.Fight;
                reportState = State(report);
                Debug.Log($"PULSE_PROBE_RESULT match={matches} winner={d.Winner} score={net.WinsA}/{net.WinsB}");
            }
            Check(net.Fight == report && d.Fight == report && State(report) == reportState && replayMode == 0,
                "Review did not return the original score");
            if (matches == 2)
            {
                Check(rematched && rounds == 4 && reviews == 2, "Missing probe steps");
                if (d.Age < 1.2f) return;
                leaving = true;
                game.Activate(0);
                return;
            }
            if (reviews < 2)
            {
                Check(d.CanReplay && net.ReplayTicks == report.Tick && report.Tick > 3 * Fight.Hz,
                    "Final-round tape missing");
                replayMode = reviews + 1;
                replayStart = replayLast = replayMode == 1 ? report.Tick - 3 * Fight.Hz : 0;
                game.Activate(replayMode == 1 ? 2 : 3);
                Check(d.Reviewing && d.Fight != report && d.Fight.Tick == replayStart &&
                    d.ReplayEnd == report.Tick, "Review start position mismatch");
                VerifyMoments();
                return;
            }
            if (voted) return;
            Check(d.CanRematch, "Rematch unavailable");
            game.Activate(4);
            Check(net.LocalRematch, "Rematch vote not accepted");
            voted = true;
            Debug.Log("PULSE_PROBE_VOTE " + role);
        }

        void Review()
        {
            var f = d.Fight;
            Check(replayMode > 0 && f != report && net.Fight == report && State(report) == reportState &&
                net.Phase == DuelPhase.Finished && f.Tick >= replayLast && f.Tick <= report.Tick,
                "Review changed the result or moved backwards");
            replayLast = f.Tick;
            if (!f.Ended) return;
            Check(State(f) == reportState, "Review disagrees with the live result");
            Debug.Log($"PULSE_PROBE_REPLAY mode={replayMode} start={replayStart} " + State(f));
            reviews++;
            replayMode = 0;
            game.Back();
            Check(!d.Reviewing && d.Page == Panel.Result && d.Fight == report, "Review exit did not restore result");
        }
    }
}
