using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace RollInput
{
    public sealed class Sequence
    {
        public const int None = 8;
        const string Directions = "UDLR";
        readonly string moves;
        public int Sent { get; private set; }
        public string Result { get; private set; }
        bool release;

        public Sequence(string moves)
        {
            this.moves = moves;
            if (moves.Length == 0 || moves.Length > 128) Result = "invalid";
            foreach (char move in moves)
                if (Directions.IndexOf(move) < 0) Result = "invalid";
        }

        // Called only when the game polls for a new direction.
        public int Poll(int manual, int failed)
        {
            if (Result != null) return manual;
            if (manual != None) Result = "manual";
            else if (release)
            {
                release = false;
                if (failed != None) Result = "blocked";
                else if (Sent == moves.Length) Result = "done";
            }
            else
            {
                release = true;
                return Directions.IndexOf(moves[Sent++]);
            }
            return manual;
        }

        public static string CheckStopReason(
            bool startOverworld,
            bool overworld,
            bool transitioning,
            bool exiting,
            bool won,
            bool lost,
            string lostReason,
            out string detail)
        {
            detail = "";
            if (overworld != startOverworld || transitioning || exiting) return "transition";
            if (won) return "won";
            if (lost) { detail = lostReason ?? ""; return "lost"; }
            return null;
        }

        public static string FormatReceipt(string reason, int sent, int undoDelta, string detail)
        {
            int u = undoDelta < 0 ? 0 : undoDelta;
            string line = reason + " " + sent + " undo " + u;
            if (!string.IsNullOrEmpty(detail))
                line += " (" + detail + ")";
            return line;
        }
    }

    public static class Bridge
    {
        static readonly string Root = Path.Combine(Application.dataPath, "RollInput");
        static readonly string Inbox = Path.Combine(Root, "move.txt");
        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        static Sequence active;
        static string receipt;
        static float nextCheck, nextObserveCheck, nextCmdCheck, nextShotCheck, lastPoll;
        static bool disabled;
        static DateTime started, sessionStarted;
        static object currentGame;
        static int startUndoCount, stepUndoCount;
        static bool startOverworld, expectingStepUndo;
        static readonly MapSession map = new MapSession();
        static int sampled;

        static void SampleCooking(int step)
        {
            if (startOverworld || step == sampled || currentGame == null) return;
            sampled = step;
            try
            {
                if (step == 0) map.BeginBatch(GameObserver.CookingSample(currentGame));
                else map.AfterStep(step, GameObserver.CookingSample(currentGame));
            }
            catch (Exception e)
            {
                map.Reset();
                Debug.LogWarning("RollInput cooking sample unavailable: " + e.Message);
            }
        }

        public static void Start()
        {
            if (disabled) return;
            try
            {
                Directory.CreateDirectory(Root);
                map.Reset();
                Application.runInBackground = true;
                started = DateTime.UtcNow;
                sessionStarted = started;
                Debug.Log("RollInput loaded");
            }
            catch (Exception e) { Disable(e); }
        }

        static void Disable(Exception e)
        {
            disabled = true;
            active = null;
            Debug.LogError("RollInput disabled: " + e.Message);
        }

        static int CurrentUndoDelta()
        {
            GameStatus st = GameObserver.ReadStatus(currentGame);
            if (!st.Valid) return 0;
            int d = st.UndoCount - startUndoCount;
            return d > 0 ? d : 0;
        }

        static void Finish(string reason) { Finish(reason, ""); }

        static void Finish(string reason, string detail)
        {
            if (active == null) return;
            int sent = active.Sent;
            if (reason == "transition") map.Reset();
            else if (sent > 0) SampleCooking(sent);
            int undoDelta = CurrentUndoDelta();
            active = null;
            expectingStepUndo = false;
            try
            {
                string line = Sequence.FormatReceipt(reason, sent, undoDelta, detail);
                File.WriteAllText(receipt + ".pending", line, Utf8NoBom);
                File.Move(receipt + ".pending", receipt);
            }
            catch (Exception e) { Disable(e); }
        }

        public static void Stop()
        {
            Finish("interrupted");
            currentGame = null;
        }

        public static void TickTitle()
        {
            if (disabled) return;
            currentGame = null;
            PollObserve(null, true);
            PollScreenshot();
        }

        static bool HasManualStopKey()
        {
            return Application.isFocused
                && (Input.GetKey(KeyCode.Escape) || Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.R));
        }

        static bool DirectionPressed()
        {
            // The game's direction poll is skipped throughout movement animations.
            return Application.isFocused && (Input.GetKeyDown(KeyCode.UpArrow)
                || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.LeftArrow)
                || Input.GetKeyDown(KeyCode.RightArrow));
        }

        public static void Tick(object game)
        {
            if (disabled) return;
            currentGame = game;
            GameStatus st = GameObserver.ReadStatus(game);

            if (HasManualStopKey() || (st.Valid && (st.Paused || st.EndingSequence)))
            {
                Finish("interrupted");
                started = DateTime.UtcNow;
            }
            else if (DirectionPressed())
            {
                Finish("manual");
                started = DateTime.UtcNow;
            }
            else if (active != null && st.Valid)
            {
                string detail;
                string stop = Sequence.CheckStopReason(startOverworld, st.Overworld, st.Transitioning, st.Exiting, st.Won, st.Lost, st.LostReason, out detail);
                if (stop == "transition")
                    Finish(stop, detail);
                else if (stop != null && !st.Moving)
                    Finish(stop, detail);
            }

            if (active != null && Time.realtimeSinceStartup - lastPoll > 3f)
                Finish("timeout");

            PollCommand(game, st);
            PollObserve(game, false);
            PollScreenshot();
        }

        static void PollCommand(object game, GameStatus st)
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextCmdCheck) return;
            nextCmdCheck = now + 0.05f;
            try
            {
                string[] reqs = Directory.GetFiles(Root, "*.cmd.req");
                if (reqs.Length == 0) return;
                for (int i = 0; i < reqs.Length; i++)
                {
                    string req = reqs[i];
                    string name = Path.GetFileName(req);
                    string id = name.Substring(0, name.Length - ".cmd.req".Length);
                    DateTime created = File.GetLastWriteTimeUtc(req);
                    string raw = File.ReadAllText(req).Trim();
                    File.Move(req, Path.Combine(Root, id + ".cmd.request"));

                    string reply;
                    if (created < started || (DateTime.UtcNow - created).TotalSeconds > 3)
                        reply = "expired";
                    else if (HasManualStopKey())
                        reply = "interrupted";
                    else if (active != null)
                        reply = "busy";
                    else
                    {
                        string[] parts = raw.Split(' ');
                        if (parts.Length == 2 && parts[0] == "undo")
                        {
                            int n;
                            if (int.TryParse(parts[1], out n))
                                reply = GameObserver.ExecuteUndo(game, n);
                            else
                                reply = "invalid";
                        }
                        else if (parts.Length == 1 && parts[0] == "restart")
                            reply = GameObserver.ExecuteRestart(game);
                        else
                            reply = "invalid";
                    }
                    if (reply == "restarted" || reply.EndsWith(" transition")) map.Reset();
                    string dst = Path.Combine(Root, id + ".cmd");
                    string tmp = dst + ".pending";
                    File.WriteAllText(tmp, reply, Utf8NoBom);
                    File.Move(tmp, dst);
                }
            }
            catch (Exception e) { Debug.LogError("RollInput command error: " + e.Message); }
        }

        static void PollObserve(object game, bool isTitle)
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextObserveCheck) return;
            nextObserveCheck = now + 0.05f;
            try
            {
                string[] reqs = Directory.GetFiles(Root, "*.obs.req");
                if (reqs.Length == 0) return;
                for (int i = 0; i < reqs.Length; i++)
                {
                    string req = reqs[i];
                    string name = Path.GetFileName(req);
                    string id = name.Substring(0, name.Length - ".obs.req".Length);
                    DateTime created = File.GetLastWriteTimeUtc(req);
                    string raw = File.ReadAllText(req);
                    File.Move(req, Path.Combine(Root, id + ".obs.request"));
                    if (created < sessionStarted || (DateTime.UtcNow - created).TotalSeconds > 10)
                        continue;
                    int radius = ObserveFormatter.ParseObserveRadius(raw, ObserveFormatter.DefaultOverworldRadius);
                    string output = GameObserver.Capture(game, isTitle, radius, map, raw);
                    string dst = Path.Combine(Root, id + ".obs");
                    string tmp = dst + ".pending";
                    File.WriteAllText(tmp, output, Utf8NoBom);
                    File.Move(tmp, dst);
                }
            }
            catch (Exception e) { Debug.LogError("RollInput observe error: " + e.Message); }
        }

        static void PollScreenshot()
        {
            if (ScreenshotRunner.IsBusy) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextShotCheck) return;
            nextShotCheck = now + 0.05f;
            try
            {
                string[] reqs = Directory.GetFiles(Root, "*.shot.req");
                if (reqs.Length == 0) return;
                string req = reqs[0];
                string name = Path.GetFileName(req);
                string id = name.Substring(0, name.Length - ".shot.req".Length);
                DateTime created = File.GetLastWriteTimeUtc(req);
                string raw = File.ReadAllText(req);
                File.Move(req, Path.Combine(Root, id + ".shot.request"));
                if (created < sessionStarted || (DateTime.UtcNow - created).TotalSeconds > 10)
                {
                    ScreenshotRunner.WriteStatus(Root, id, ScreenshotProtocol.FormatError("expired"));
                    return;
                }
                string format = ScreenshotProtocol.NormalizeFormat(raw);
                if (format == null)
                {
                    ScreenshotRunner.WriteStatus(Root, id, ScreenshotProtocol.FormatError("invalid format"));
                    return;
                }
                ScreenshotRunner.StartCapture(Root, id, format);
            }
            catch (Exception e) { Debug.LogError("RollInput screenshot error: " + e.Message); }
        }

        public static int Filter(int manual, int failed)
        {
            if (disabled) return manual;
            try
            {
                float now = Time.realtimeSinceStartup;
                GameStatus st = GameObserver.ReadStatus(currentGame);
                if (active == null)
                {
                    if (now < nextCheck || HasManualStopKey())
                        return manual;
                    nextCheck = now + 0.05f;
                    if (!File.Exists(Inbox)) return manual;
                    string[] parts = File.ReadAllText(Inbox).Split(' ');
                    string id = new Guid(parts[0]).ToString("N");
                    DateTime created = File.GetLastWriteTimeUtc(Inbox);
                    File.Move(Inbox, Path.Combine(Root, id + ".request"));
                    receipt = Path.Combine(Root, id + ".result");
                    startUndoCount = st.Valid ? st.UndoCount : 0;
                    stepUndoCount = startUndoCount;
                    expectingStepUndo = false;
                    startOverworld = st.Valid && st.Overworld;
                    sampled = -1;
                    active = new Sequence(parts.Length == 2 ? parts[1] : "");

                    string preDetail = "";
                    string preStop = st.Valid
                        ? Sequence.CheckStopReason(startOverworld, st.Overworld, st.Transitioning, st.Exiting, st.Won, st.Lost, st.LostReason, out preDetail)
                        : null;

                    if (created < started || (DateTime.UtcNow - created).TotalSeconds > 3)
                        Finish("expired");
                    else if (active.Result != null)
                        Finish(active.Result);
                    else if (preStop != null)
                        Finish(preStop, preDetail);
                    // Give the game one neutral poll to clear any held direction.
                    else if (manual != Sequence.None)
                        Finish("manual");
                    lastPoll = now;
                    return manual;
                }

                lastPoll = now;
                if (st.Valid)
                {
                    string detail;
                    string stop = Sequence.CheckStopReason(startOverworld, st.Overworld, st.Transitioning, st.Exiting, st.Won, st.Lost, st.LostReason, out detail);
                    if (stop != null)
                    {
                        Finish(stop, detail);
                        return manual;
                    }
                }

                int effectiveFailed = failed;
                if (effectiveFailed == Sequence.None && expectingStepUndo && st.Valid && st.UndoCount <= stepUndoCount)
                    effectiveFailed = 0; // Grill-ouch / silent rejection left undostates unchanged.

                int prevSent = active.Sent;
                SampleCooking(prevSent);
                int direction = active.Poll(manual, effectiveFailed);
                if (active.Sent > prevSent)
                {
                    stepUndoCount = st.Valid ? st.UndoCount : stepUndoCount;
                    expectingStepUndo = true;
                }
                else
                {
                    expectingStepUndo = false;
                }
                if (active.Result != null) Finish(active.Result);
                return direction;
            }
            catch (Exception e) { Disable(e); return manual; }
        }
    }
}
