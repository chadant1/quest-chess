using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using QuestChess.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace QuestChess
{
    /// <summary>True when the game was started with "-qctest suite outputFolder". Only possible in the editor and development builds.</summary>
    public static class AutoTestHook
    {
        public static bool Requested { get { return Suite != null; } }
        public static string Suite { get; private set; }
        public static string Folder { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            string[] a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-qctest");
            if (i < 0 || i + 2 >= a.Length) return;
            Suite = a[i + 1]; Folder = a[i + 2];
            new GameObject("Auto test").AddComponent<AutoTest>();
        }
#endif
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>Plays the real game through simulated hands: pointing, clicking, grabbing, swinging and throwing.</summary>
    public sealed class AutoTest : MonoBehaviour
    {
        GameDirector d;
        readonly List<string> log = new List<string>();
        int failures, errors;

        Hand R { get { return d.Rig.RightHand; } }

        void Say(string s) { log.Add(s); File.WriteAllLines(Path.Combine(AutoTestHook.Folder, AutoTestHook.Suite + ".txt"), log.ToArray()); }
        void Check(string what, bool ok, string detail = "") { if (!ok) failures++; Say((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : "  [" + detail + "]")); }

        IEnumerator Start()
        {
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; Say("ERROR " + m + "\n" + s); if (t == LogType.Exception) { Say("RESULT FAIL"); Application.Quit(1); } } };
            PlayerPrefs.DeleteAll();
            UnityEngine.Random.InitState(5);
            while (!d) { d = FindFirstObjectByType<GameDirector>(); yield return null; }
            while (d.Game == null || d.Rig == null || d.Rig.Fading) yield return null;
            yield return Wait(0.3f);
            while (!d.Rig.Clear) yield return null; // clicks are ignored while the picture fades in
            string[] s = AutoTestHook.Suite.Split('-');
            switch (s[0])
            {
                case "world": yield return WorldTour(int.Parse(s[1])); break;
                case "hammer": yield return Capture(Weapon.Hammer, int.Parse(s[1])); break;
                case "cannon": yield return Capture(Weapon.Cannon, int.Parse(s[1])); break;
                case "bomb": yield return Capture(Weapon.Bomb, int.Parse(s[1])); break;
                case "throw": yield return Capture(Weapon.Throw, int.Parse(s[1])); break;
                case "special": yield return SpecialMoves(); break;
                case "net": yield return PlayFriend(s[1] == "host"); break;
                case "keys": yield return Keys(); break;
                case "walk": yield return Explore(int.Parse(s[1])); break;
                case "game": yield return LongGame(int.Parse(s[1])); break;
                default: Check("known suite", false); break;
            }
            Check("no errors in the log", errors == 0, errors + " errors");
            Say("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " after " + Time.realtimeSinceStartup.ToString("0") + "s");
            yield return null;
            Application.Quit(failures == 0 ? 0 : 1);
        }

        // ---------------------------------------------------------------- simulated hands
        static WaitForSecondsRealtime Wait(float s) { return new WaitForSecondsRealtime(s); }

        IEnumerator Until(string what, Func<bool> done, float limit)
        {
            float t = Time.realtimeSinceStartup;
            while (!done() && Time.realtimeSinceStartup - t < limit) yield return null;
            if (!done()) Check(what + " within " + limit + "s", false, "state " + d.State);
        }

        void Aim(Vector3 target)
        {
            Transform h = d.Rig.Head.transform;
            Vector3 o = h.position + h.right * 0.12f - h.up * 0.15f;
            R.Tracked = true;
            R.Aim.SetPositionAndRotation(o, Quaternion.LookRotation(target - o));
            R.Grip.SetPositionAndRotation(o, R.Aim.rotation);
        }

        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator Click(Vector3 target)
        {
            Aim(target); yield return Frames(3);
            R.rawTrigger = true; yield return Frames(3);
            R.rawTrigger = false; yield return Frames(3);
        }

        IEnumerator Press(string id)
        {
            UiButton b;
            if (!d.Buttons.TryGetValue(id, out b) || !b) { Check("button " + id + " exists", false); yield break; }
            yield return Click(b.transform.position);
        }

        Vector3 Square(int s) { return d.Board.transform.TransformPoint(BoardView.SquarePos(s)); }
        Vector3 Body(int s) { PieceView v = d.Board.At[s]; return d.Board.transform.TransformPoint(BoardView.SquarePos(s) + Vector3.up * (v ? v.Height * 0.8f : 0)); }

        /// <summary>Picks the piece up with the hand itself, carries it over and lets go.</summary>
        IEnumerator Drag(int from, int to)
        {
            Vector3 a = Square(from) + Vector3.up * 0.06f, b = Square(to) + Vector3.up * 0.07f;
            R.Tracked = true;
            R.Grip.SetPositionAndRotation(a, Quaternion.identity);
            R.Aim.SetPositionAndRotation(a + Vector3.up * 0.3f, Quaternion.LookRotation(Vector3.up));
            yield return Frames(3);
            R.rawGrip = true; yield return Frames(2);
            for (int i = 1; i <= 14; i++) { R.Grip.position = Vector3.Lerp(a, b, i / 14f) + Vector3.up * (0.12f * Mathf.Sin(Mathf.PI * i / 14)); yield return null; }
            yield return Frames(2);
            R.rawGrip = false; yield return Frames(3);
        }

        /// <summary>Plays a move by pointing. Taller pieces can hide a square, so it falls back to carrying by hand.</summary>
        IEnumerator PlayMove(Move m)
        {
            int before = d.Game.Moves.Count;
            yield return Drag(m.From, m.To);
            if (m.Promotion != 0)
            {
                yield return Until("promotion choice", () => d.State == GameDirector.Phase.Promotion, 2);
                yield return Wait(0.15f);
                yield return Press("promo" + m.Promotion);
            }
            yield return Until("move " + m.ToUci() + " registers", () => d.Game.Moves.Count > before, 3);
        }

        static Move Uci(ChessGame g, string u)
        {
            Move m;
            g.TryFind(Core.Board.ParseSquare(u.Substring(0, 2)), Core.Board.ParseSquare(u.Substring(2, 2)), u.Length > 4 ? " pnbrqk".IndexOf(u[4]) : 0, out m);
            return m;
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(AutoTestHook.Folder, AutoTestHook.Suite + "_" + name + ".png"));
            yield return Frames(2);
        }

        /// <summary>The whole panel is on screen from where the game itself points the view.</summary>
        void CheckInView(string panel)
        {
            GameObject p = GameObject.Find(panel);
            float worst = 1;
            if (p) foreach (Renderer r in p.GetComponentsInChildren<Renderer>())
                for (int i = 0; i < 8; i++)
                {
                    Bounds b = r.localBounds; Vector3 e = b.extents; // the world-space box of a tilted panel is far bigger than the panel
                    Vector3 v = d.Rig.Head.WorldToViewportPoint(r.transform.TransformPoint(b.center + new Vector3((i & 1) == 0 ? e.x : -e.x, (i & 2) == 0 ? e.y : -e.y, (i & 4) == 0 ? e.z : -e.z)));
                    worst = Mathf.Min(worst, v.z < 0 ? -1 : Mathf.Min(Mathf.Min(v.x, 1 - v.x), Mathf.Min(v.y, 1 - v.y)));
                }
            Check(panel + " panel is fully in view", p && worst >= 0, "margin " + worst.ToString("0.000"));
        }

        IEnumerator MyTurn(float limit = 12)
        {
            yield return Until("my turn", () => d.State == GameDirector.Phase.PlayerTurn || d.State == GameDirector.Phase.Over, limit);
            yield return Frames(3);
        }

        // ---------------------------------------------------------------- suites
        IEnumerator WorldTour(int w)
        {
            yield return Press("world" + w);
            yield return Until("world loads", () => d.Worlds.Index == w && d.Rig.Clear, 5);
            yield return Wait(2f);
            CheckInView("Menu");
            yield return Shot("menu");
            yield return Press("start");
            yield return MyTurn();
            Check("pieces match the rules at the start", d.Board.Matches(d.Game.Board));
            CheckInView("Game panel");
            yield return Click(Body(12));
            yield return Wait(0.4f);
            yield return Shot("table");
            d.Rig.SetPitch(-2);
            yield return Wait(0.2f);
            yield return Shot("view");
            float t0 = Time.realtimeSinceStartup; int f0 = Time.frameCount;
            yield return Wait(1.5f);
            Say("info  frames per second here: " + ((Time.frameCount - f0) / (Time.realtimeSinceStartup - t0)).ToString("0"));
        }

        IEnumerator Capture(Weapon weapon, int world)
        {
            yield return Press("world" + world);
            yield return Until("world loads", () => d.Worlds.Index == world && d.Rig.Clear, 5);
            // A knight can take each kind of piece, depending on the weapon under test.
            string prey = weapon == Weapon.Hammer ? "k6r/8/8/3q4/8/2N5/PP6/K6R w - - 0 1" : weapon == Weapon.Cannon ? "k6r/8/8/3r4/8/2N5/PP6/K6R w - - 0 1"
                : weapon == Weapon.Bomb ? "k6r/8/8/3b4/8/2N5/PP6/K6R w - - 0 1" : "k6r/8/8/3n4/8/2N5/PP6/K6R w - - 0 1";
            d.OpponentOverride = g => g.LegalMoves[0];
            d.StartGame(prey);
            yield return MyTurn();
            Check("pieces placed", d.Board.Matches(d.Game.Board));
            yield return PlayMove(Uci(d.Game, "c3d5"));
            yield return Until("battle begins", () => d.Battle.Choosing, 5);
            yield return Wait(0.5f);
            yield return Shot("choose");
            Breakable target = d.Battle.Target;
            Check("victim is whole", target && target.Left == target.Total && target.Total > 8, target ? target.Total + " chunks" : "none");
            Check("board is life-size", Mathf.Abs(d.Board.transform.localScale.x - 1) < 1e-4f);
            yield return Click(d.Battle.Rack[weapon].transform.position);
            yield return Until("weapon chosen", () => d.Battle.Chosen == weapon, 2);
            yield return Wait(1.0f);
            float began = Time.realtimeSinceStartup;
            int actions = 0;
            switch (weapon)
            {
                case Weapon.Hammer:
                    while (target && !target.Destroyed && actions < 12) { actions++; yield return Swing(target, actions); if (actions == 1) { Check("first blow breaks part of it", target.Left < target.Total, target.Left + " of " + target.Total + " left"); yield return Shot("hit"); } }
                    Check("hammer needs more than one blow", actions > 1, actions + " blows");
                    break;
                case Weapon.Cannon:
                    Aim(target.Centre); yield return Wait(0.3f); yield return Shot("aim");
                    while (target && !target.Destroyed && actions < 8)
                    {
                        actions++; Aim(target.transform.position + Vector3.up * target.Height * 0.6f);
                        yield return Frames(3); R.rawTrigger = true; yield return Frames(3); R.rawTrigger = false;
                        yield return Wait(0.12f); if (actions == 1) yield return Shot("fire");
                        yield return Wait(0.95f);
                    }
                    break;
                case Weapon.Bomb:
                    while (target && !target.Destroyed && actions < 4) { actions++; yield return Lob(target); }
                    break;
                case Weapon.Throw:
                    yield return Fling(target); actions = 1; break;
            }
            Check("player's own action destroyed it", target && target.Destroyed, actions + " actions in " + (Time.realtimeSinceStartup - began).ToString("0.0") + "s");
            yield return Wait(0.45f);
            yield return Shot("boom");
            if (target) Check("debris flies", target.DebrisSpread() > 0.4f, target.DebrisSpread().ToString("0.00") + " m on average");
            yield return Until("back at the table", () => !d.Battle.Running && d.State != GameDirector.Phase.Battle, 10);
            Check("time runs normally again", Mathf.Approximately(Time.timeScale, 1) && Mathf.Abs(Physics.gravity.y + 9.81f) < 0.01f);
            yield return MyTurn();
            Check("board is table-size", Mathf.Abs(d.Board.transform.localScale.x - BoardView.TableScale) < 1e-4f);
            Check("pieces match the rules afterwards", d.Board.Matches(d.Game.Board));
            yield return Wait(0.3f);
            yield return Shot("after");
        }

        IEnumerator Swing(Breakable t, int blow)
        {
            // A right-handed overhead swing: the grip leads and the head whips round on the end of the handle.
            Transform h = d.Rig.Head.transform;
            Vector3 fwd = t.transform.position - h.position; fwd.y = 0; fwd.Normalize();
            Quaternion face = Quaternion.LookRotation(fwd);
            const int n = 16;
            for (int i = 0; i <= n; i++)
            {
                float k = (float)i / n;
                Vector3 p = h.position + face * new Vector3(0.10f, Mathf.Lerp(0.05f, -0.42f, k) - 0.11f * Mathf.Min(blow - 1, 5), Mathf.Lerp(0.15f, 0.45f, k));
                R.Grip.SetPositionAndRotation(p, face * Quaternion.Euler(Mathf.Lerp(-115, 32, k * k * (3 - 2 * k)), 0, 0));
                yield return null;
            }
            yield return Wait(0.3f);
        }

        IEnumerator Lob(Breakable t)
        {
            Transform h = d.Rig.Head.transform;
            Vector3 a = h.position + h.right * 0.2f - h.up * 0.1f;
            Vector3 to = t.Centre - a; float dist = new Vector3(to.x, 0, to.z).magnitude;
            R.Grip.SetPositionAndRotation(a, Quaternion.LookRotation(to));
            yield return Wait(0.3f);
            R.rawGrip = true; yield return Wait(0.4f);
            yield return Shot("lit");
            // Release speed that lands on the target under this world's gravity, undoing the game's throw boost.
            float speed = 7, time = dist / speed, g = d.Worlds.Def.Gravity;
            Vector3 v = (new Vector3(to.x, 0, to.z) / time + Vector3.up * (to.y / time + 0.5f * g * time)) / 1.7f;
            for (float s = 0; s < 0.16f; s += Time.deltaTime) { R.Grip.position += v * Time.deltaTime; yield return null; }
            R.rawGrip = false;
            for (int i = 0; i < 3; i++) { yield return null; R.Grip.position += v * Time.deltaTime; }
            yield return Until("bomb goes off", () => !t || t.Destroyed, 5);
        }

        IEnumerator Fling(Breakable t)
        {
            Aim(t.Centre); yield return Frames(4);
            R.rawGrip = true;
            Transform h = d.Rig.Head.transform;
            Vector3 fwd = (t.transform.position - h.position); fwd.y = 0; fwd.Normalize();
            Vector3 o = R.Aim.position; Quaternion face = Quaternion.LookRotation(fwd);
            for (float s = 0; s < 0.9f; s += Time.deltaTime) { R.Aim.rotation = Quaternion.Slerp(R.Aim.rotation, face * Quaternion.Euler(-14, -28, 0), Time.deltaTime * 5); yield return null; }
            yield return Shot("held");
            for (float s = 0; s < 0.22f; s += Time.deltaTime) { R.Aim.rotation = Quaternion.RotateTowards(R.Aim.rotation, face * Quaternion.Euler(-22, 45, 0), Time.deltaTime * 330); R.Aim.position += face * new Vector3(1.2f, 0.4f, 1.6f) * Time.deltaTime; yield return null; }
            R.rawGrip = false;
            R.Aim.position = o;
            yield return Until("thrown piece breaks", () => !t || t.Destroyed, 8);
        }

        IEnumerator SkipBattle()
        {
            yield return Until("battle opens", () => d.Battle.Choosing, 6);
            R.rawCancel = true; yield return Frames(3); R.rawCancel = false;
            yield return Until("battle closes", () => !d.Battle.Running, 8);
        }

        IEnumerator Script(string name, string fen, string[] mine, string[] theirs)
        {
            int k = 0;
            d.OpponentOverride = g => k < theirs.Length ? Uci(g, theirs[k++]) : g.LegalMoves[0];
            d.StartGame(fen);
            foreach (string u in mine)
            {
                yield return MyTurn();
                Move m = Uci(d.Game, u);
                Check(name + " " + u + " is legal", !m.IsNull);
                if (m.IsNull) yield break;
                yield return PlayMove(m);
                if (m.IsCapture) yield return SkipBattle();
            }
            yield return MyTurn();
            Check(name + ": pieces match the rules", d.Board.Matches(d.Game.Board), d.Game.Board.ToFen());
        }

        /// <summary>How many of our own pieces are chosen when the player points at the top of each from here.</summary>
        int Pickable(out int total)
        {
            int ok = 0; total = 0; Vector3 p;
            foreach (PieceView v in d.Board.At)
            {
                if (!v || v.White != d.HumanWhite) continue;
                total++;
                Vector3 eye = d.Rig.Head.transform.position;
                if (d.Board.Pick(new Ray(eye, Body(v.Square) - eye), out p) == v.Square) ok++;
            }
            return ok;
        }

        float TableAngle() { Vector3 h = d.Rig.Head.transform.position; return Mathf.Atan2(-h.x, -h.z) * Mathf.Rad2Deg; }

        IEnumerator Explore(int w)
        {
            yield return Press("world" + w);
            yield return Until("world loads", () => d.Worlds.Index == w && d.Rig.Clear, 5);
            d.OpponentOverride = g => g.LegalMoves[0];
            yield return Press("start");
            yield return MyTurn();
            Transform head = d.Rig.Head.transform;
            int total, seen;

            // From the seat the back row stands in front of the pawns. Pointing low at each piece that can move must still find it.
            int plain = 0, helped = 0, movable = 0;
            Func<int, bool> useful = s => d.Game.LegalMovesFrom(s).Count > 0;
            foreach (PieceView v in d.Board.At)
            {
                if (!v || !useful(v.Square)) continue;
                movable++;
                Vector3 eye = head.position, p; var ray = new Ray(eye, d.Board.transform.TransformPoint(BoardView.SquarePos(v.Square) + Vector3.up * 0.2f) - eye);
                if (d.Board.Pick(ray, out p) == v.Square) plain++;
                if (d.Board.Pick(ray, out p, useful) == v.Square) helped++;
            }
            Check("hidden pieces that can move are found", helped == movable, helped + " of " + movable + ", and " + plain + " without help");

            // Round the table.
            yield return Press("left");
            yield return Until("glide ends", () => !d.Roam.Gliding, 2); yield return Frames(2);
            Check("left goes one place round", Mathf.Abs(Mathf.DeltaAngle(TableAngle(), 45)) < 1 && Vector3.Dot(head.forward, -head.position) > 0, TableAngle().ToString("0"));
            CheckInView("Game panel");
            Aim(Body(12)); yield return Frames(3);
            yield return Shot("side");
            yield return Click(Body(12)); yield return Click(Square(28));
            yield return Until("a move from the side of the table", () => d.Game.Moves.Count > 0, 3);
            yield return MyTurn();
            d.Rig.SideStep = -1; yield return Frames(2); d.Rig.SideStep = -1; yield return Frames(2);
            yield return Until("glide ends", () => !d.Roam.Gliding, 2); yield return Frames(2);
            Check("right goes the other way", Mathf.Abs(Mathf.DeltaAngle(TableAngle(), -45)) < 1, TableAngle().ToString("0"));

            // From above.
            yield return Press("recentre"); yield return Frames(2);
            yield return Press("above"); yield return Frames(3);
            CheckInView("Game panel");
            bool all = true;
            for (int s = 0; s < 64; s++) { Vector3 v = d.Rig.Head.WorldToViewportPoint(Square(s)); all &= v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1; }
            Check("the whole board is in view from above", all);
            seen = Pickable(out total);
            Check("every piece can be pointed at from above", seen == total, seen + " of " + total);
            yield return Shot("above");
            yield return Press("recentre"); yield return Frames(3);
            Check("back to the seat", !d.Roam.Above && Mathf.Abs(TableAngle()) < 1 && Mathf.Abs(new Vector2(head.position.x, head.position.z).magnitude - 0.66f) < 0.02f);

            // A walk in every direction. Never through anything solid, up a cliff or into thin air.
            float furthest = 0, low = 99, high = -99; int bad = 0, stuck = 0;
            d.Rig.Hurry = true;
            for (int leg = 0; leg < 8; leg++)
            {
                d.Rig.Turn(leg == 0 ? 0 : leg % 2 == 0 ? 130 : -40);
                Vector3 a = head.position;
                d.Rig.WalkInput = new Vector2(0, 1);
                for (float t = 0; t < 1.8f; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                    Vector3 p = head.position; float flat = new Vector2(p.x, p.z).magnitude, eye = p.y - d.Worlds.Walk.Height(p);
                    if (flat > 0.75f && !d.Worlds.Walk.Walkable(p)) bad++;
                    if (flat < 0.45f) bad++;
                    low = Mathf.Min(low, eye); high = Mathf.Max(high, eye); furthest = Mathf.Max(furthest, flat);
                }
                if ((head.position - a).magnitude < 0.05f) stuck++;
                if (leg == 1 || leg == 5) { d.Rig.WalkInput = Vector2.zero; d.Rig.SetPitch(4); yield return Frames(2); yield return Shot("walk" + leg); }
            }
            d.Rig.WalkInput = Vector2.zero; d.Rig.Hurry = false;
            Check("only walks on open ground", bad == 0, bad + " bad frames");
            Check("feet stay on the ground", low > 1.2f && high < 2.05f, "eyes " + low.ToString("0.00") + " to " + high.ToString("0.00") + " m up");
            Check("gets away from the table", furthest > 5, furthest.ToString("0.0") + " m");
            Check("rarely stuck", stuck <= 3, stuck + " of 8 legs");
            d.Rig.SeatDown = true; yield return Frames(3);
            Check("one press returns to the seat", new Vector2(head.position.x, head.position.z).magnitude < 0.7f && Mathf.Abs(head.position.y - 1.62f) < 0.02f);

            // Walking during a battle stays on the board and out of the victim.
            d.StartGame("k6r/8/8/3n4/8/2N5/PP6/K6R w - - 0 1");
            yield return MyTurn();
            yield return PlayMove(Uci(d.Game, "c3d5"));
            yield return Until("battle begins", () => d.Battle.Choosing, 5);
            Vector3 b0 = head.position; float near = 99; bool on = true;
            for (int leg = 0; leg < 3; leg++)
            {
                d.Rig.WalkInput = leg == 0 ? new Vector2(0, 1) : new Vector2(leg == 1 ? 1 : -1, 0.2f);
                for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                    Vector3 p = head.position, v = d.Battle.Target.transform.position; v.y = p.y;
                    near = Mathf.Min(near, (p - v).magnitude); on &= Mathf.Abs(p.x) < 5.2f && Mathf.Abs(p.z) < 5.2f;
                }
            }
            d.Rig.WalkInput = Vector2.zero;
            Check("can walk during a battle", (head.position - b0).magnitude > 0.5f && on && near > 0.65f, "nearest " + near.ToString("0.00") + " m");
            R.rawCancel = true; yield return Frames(3); R.rawCancel = false;
            yield return Until("battle closes", () => !d.Battle.Running, 8);
            yield return MyTurn();
            Check("pieces match the rules", d.Board.Matches(d.Game.Board));
        }

        /// <summary>Two copies of the game play each other. Run the suites net-host and net-join at the same time.</summary>
        IEnumerator PlayFriend(bool host)
        {
            FriendLink.Local = true;
            if (host) { yield return Press("world3"); yield return Until("world loads", () => d.Worlds.Index == 3 && d.Rig.Clear, 5); }
            yield return Press("friend"); yield return Frames(3);
            CheckInView("Menu");
            yield return Shot("friend");
            yield return Press(host ? "host" : "find"); yield return Frames(3);
            if (!host)
            {
                yield return Until("host is found", () => d.Buttons.ContainsKey("join0"), 60); yield return Wait(0.3f);
                yield return Shot("found");
                yield return Press("join0");
            }
            else yield return Shot("waiting");
            yield return Until("both are at the table", () => d.Link.Now == FriendLink.Stage.Playing && d.State != GameDirector.Phase.Menu && d.Rig.Clear, 60);
            Check("host's world is used", d.Worlds.Index == 3);
            Check("host has the ivory pieces", d.HumanWhite == host);
            // A gesture for the photograph.
            Hand l = d.Rig.LeftHand; l.Tracked = R.Tracked = true;
            Transform head = d.Rig.Head.transform;
            l.Grip.SetPositionAndRotation(head.position + head.right * -0.25f - Vector3.up * 0.45f + d.Rig.transform.forward * 0.3f, head.rotation);
            R.Grip.SetPositionAndRotation(head.position + head.right * 0.25f - Vector3.up * 0.40f + d.Rig.transform.forward * 0.35f, head.rotation);
            yield return Wait(1);
            Check("friend sits opposite", d.Friend.Head.gameObject.activeSelf && (d.Friend.Head.position - new Vector3(0, 1.62f, host ? 0.66f : -0.66f)).magnitude < 0.1f, d.Friend.Head.position.ToString());
            d.Rig.SetPitch(12); yield return Shot("opposite"); d.Rig.SetPitch(40);

            string[] line = { "e2e4", "d7d5", "e4d5", "d8d5", "b1c3", "d5e5", "f1e2", "g8f6", "g1f3", "e5a5" };
            var model = new ChessGame();
            for (int i = 0; i < line.Length; i++)
            {
                Move m = Uci(model, line[i]);
                if (i % 2 == (host ? 0 : 1))
                {
                    yield return MyTurn(40);
                    if (d.State != GameDirector.Phase.PlayerTurn) { Check("game goes on", false); yield break; }
                    yield return PlayMove(m);
                    if (m.IsCapture)
                    {
                        yield return Until("battle opens", () => d.Battle.Choosing, 6);
                        yield return Wait(1.5f); // the friend may answer before the battle is over
                        yield return SkipBattle();
                    }
                }
                else yield return Until("friend plays " + line[i], () => d.Game.Moves.Count > i, 40);
                model.Play(m);
                if (i == 5 && host) { d.Link.Drop(); Say("info  connection dropped on purpose"); }
            }
            yield return Until("everything settles", () => (d.State == GameDirector.Phase.PlayerTurn || d.State == GameDirector.Phase.Thinking) && d.Link.Linked, 20);
            yield return Wait(0.5f);
            Check("both boards agree after a dropped connection", d.Game.Board.ToFen() == model.Board.ToFen() && d.Board.Matches(d.Game.Board), d.Game.Board.ToFen());
            UiButton undo; Check("no undo against a friend", d.Buttons.TryGetValue("undo", out undo) && !undo.gameObject.activeSelf);

            // The host resigns, both want another game, and they change sides.
            if (host) { yield return MyTurn(); yield return Press("resign"); }
            yield return Until("game ends", () => d.State == GameDirector.Phase.Over, 20);
            Check("resigning is a win for the other", d.Game.Winner == -1);
            yield return Wait(0.5f); yield return Shot("over");
            yield return Press("again");
            yield return Until("another game starts", () => d.State == GameDirector.Phase.PlayerTurn || d.State == GameDirector.Phase.Thinking, 20);
            Check("sides are changed", d.HumanWhite != host && d.Game.Moves.Count == 0);

            // The friend walks out in the middle.
            if (!host) { yield return Until("host leaves", () => d.State == GameDirector.Phase.Over, 20); Check("the one who stays wins", (d.Game.Winner == 1) == d.HumanWhite); yield return Wait(0.3f); yield return Shot("left"); }
            else { yield return Wait(1); yield return Press("menu"); yield return Frames(5); Check("back at the menu", d.State == GameDirector.Phase.Menu && d.Link.Now == FriendLink.Stage.Off); }
        }

        static IEnumerator Hold(float seconds, params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
            yield return Wait(seconds);
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return Wait(0.1f);
        }

        /// <summary>The PC controls, through the real keyboard and mouse code.</summary>
        IEnumerator Keys()
        {
            yield return Press("start");
            yield return MyTurn();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            d.Rig.Scripted = false;
            Transform head = d.Rig.Head.transform;
            yield return Hold(0.4f, Key.Q); Check("Q goes left", Mathf.Abs(Mathf.DeltaAngle(TableAngle(), 45)) < 1, TableAngle().ToString("0"));
            yield return Hold(0.4f, Key.E); Check("E goes right", Mathf.Abs(TableAngle()) < 1, TableAngle().ToString("0"));
            yield return Hold(0.1f, Key.F); Check("F looks from above", d.Roam.Above && head.forward.y < -0.9f);
            yield return Hold(0.1f, Key.F); Check("F again sits down", !d.Roam.Above && head.forward.y > -0.75f);
            Vector3 a = head.position;
            yield return Hold(1, Key.S); float slow = (head.position - a).magnitude;
            Check("S walks backwards", slow > 1.5f && head.position.z < a.z, slow.ToString("0.0") + " m"); a = head.position;
            yield return Hold(1, Key.S, Key.LeftShift); Check("Shift runs", (head.position - a).magnitude > slow * 1.6f, (head.position - a).magnitude.ToString("0.0") + " m"); a = head.position;
            yield return Hold(0.5f, Key.D); Check("D walks right", head.position.x > a.x + 0.5f);
            yield return Hold(0.1f, Key.R); Check("R returns to the seat", Mathf.Abs(new Vector2(head.position.x, head.position.z).magnitude - 0.66f) < 0.02f);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { scroll = new Vector2(0, 1) }); yield return Wait(0.1f);
            Check("the wheel zooms in", d.Rig.Head.fieldOfView < 67, d.Rig.Head.fieldOfView.ToString("0"));
            float h = d.Board.TableHeight;
            yield return Hold(0.4f, Key.PageUp); Check("Page Up raises the board", d.Board.TableHeight > h + 0.05f);
            d.Rig.Scripted = true;
        }

        IEnumerator SpecialMoves()
        {
            yield return Script("castling", "r3k2r/p6p/8/8/8/8/P6P/R3K2R w KQkq - 0 1", new[] { "e1g1" }, new[] { "e8c8" });
            yield return Script("en passant", "4k3/3p4/8/4P3/8/8/8/4K3 b - - 0 1", new[] { "e5d6" }, new[] { "d7d5", "e8f7" });
            yield return Script("promotion", "7k/4P3/8/8/8/8/6p1/K7 w - - 0 1", new[] { "e7e8r" }, new[] { "h8g7" });
            yield return Script("capture and promote", "3r3k/4P3/8/8/8/8/8/K7 w - - 0 1", new[] { "e7d8n" }, new[] { "h8g7" });
            yield return Script("computer captures and promotes", "7k/8/8/8/8/8/P5p1/K6R w - - 0 1", new[] { "a2a3" }, new[] { "g2h1q" });
            yield return Shot("promoted");

            // An illegal drop must go straight back.
            d.OpponentOverride = null;
            d.StartGame();
            yield return MyTurn();
            yield return Drag(12, 36);
            Check("illegal move is refused", d.Game.Moves.Count == 0 && d.Board.Matches(d.Game.Board));

            // Pointing works as well as grabbing: select a pawn, then its destination.
            yield return Click(Body(8)); // the a-pawn, which no taller piece hides from this seat
            yield return Click(Square(24));
            yield return Until("point-and-click move", () => d.Game.Moves.Count > 0, 3);
            yield return MyTurn();
            int n = d.Game.Moves.Count;
            yield return Press("undo");
            yield return Wait(0.2f);
            Check("undo takes back both moves", d.Game.Moves.Count == n - 2 && d.Board.Matches(d.Game.Board));

            // Playing black turns the player round and lets the computer open.
            d.OpponentOverride = null;
            yield return Press("menu");
            yield return Press("side1");
            yield return Press("start");
            yield return MyTurn();
            Check("computer opens when I play black", d.Game.Moves.Count == 1 && !d.HumanWhite && d.Board.Matches(d.Game.Board));
            Check("I sit behind the black pieces", d.Rig.Head.transform.position.z > 0.4f && d.Rig.Head.transform.forward.z < 0);
            yield return Shot("black");

            // Checkmate ends the game and offers another.
            yield return Press("menu"); yield return Press("side0");
            d.StartGame("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1");
            yield return MyTurn();
            yield return PlayMove(Uci(d.Game, "a1a8"));
            yield return Until("checkmate shown", () => d.State == GameDirector.Phase.Over, 5);
            yield return Wait(0.5f);
            CheckInView("Result");
            yield return Shot("victory");
            Check("checkmate is a win", d.Game.State == GameState.Checkmate && d.Game.Winner == 1);
            yield return Press("again");
            yield return MyTurn();
            Check("play again starts afresh", d.Game.Moves.Count == 0 && d.Board.Matches(d.Game.Board));
            yield return Press("resign");
            yield return Until("resignation ends the game", () => d.State == GameDirector.Phase.Over, 3);
        }

        /// <summary>A whole game against the real computer opponent, with every one of our captures fought (then skipped).</summary>
        IEnumerator LongGame(int seed)
        {
            yield return Press("level0"); yield return Press("start");
            var mind = new ChessAI(seed);
            int battles = 0, taken = 0; bool matched = true;
            float limit = Time.realtimeSinceStartup + 75;
            while (Time.realtimeSinceStartup < limit)
            {
                yield return MyTurn();
                if (d.State == GameDirector.Phase.Over) break;
                if (!d.Board.Matches(d.Game.Board)) { matched = false; break; }
                foreach (Move x in d.Game.Moves) if (x.IsCapture) taken++;
                Move m = mind.Think(d.Game.Board, Difficulty.Casual);
                yield return PlayMove(m);
                if (m.IsCapture) { battles++; yield return SkipBattle(); }
            }
            Check("pieces matched the rules on every turn", matched, d.Game.Moves.Count + " moves, " + battles + " battles");
            Check("a real game was played", d.Game.Moves.Count >= 12);
            Say("info  ended as " + d.Game.State + ", " + d.Game.Board.ToFen());
            yield return Shot("end");
        }
    }
#endif
}
