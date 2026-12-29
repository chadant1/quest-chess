using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using QuestChess.Core;
using TMPro;
using UnityEngine;

namespace QuestChess
{
    /// <summary>Runs the whole experience: menu, turns, hand control of the pieces, captures and results.</summary>
    public sealed class GameDirector : MonoBehaviour
    {
        public enum Phase { Menu, PlayerTurn, Moving, Battle, Thinking, Promotion, Over }

        public Light sun;

        public PlayerRig Rig { get; private set; }
        public BoardView Board { get; private set; }
        public WorldManager Worlds { get; private set; }
        public Battle Battle { get; private set; }
        public ChessGame Game { get; private set; }
        public Phase State { get; private set; }
        public bool HumanWhite { get; private set; }
        public Difficulty Level { get; private set; }
        public int Side { get; private set; }     // 0 white, 1 black, 2 random
        public readonly Dictionary<string, UiButton> Buttons = new Dictionary<string, UiButton>();
        /// <summary>Tests replace the computer's choice of move through this.</summary>
        public System.Func<ChessGame, Move> OpponentOverride;

        readonly ChessAI ai = new ChessAI();
        /// <summary>Where the player is: which side of the table, above it, or off exploring.</summary>
        public Explorer Roam { get; private set; }
        /// <summary>The connection to a friend on the same Wi-Fi, when there is one, and how they look.</summary>
        public FriendLink Link { get; private set; }
        public FriendView Friend { get; private set; }
        bool Online { get { return Link.Now == FriendLink.Stage.Playing; } }
        bool wantAgain, friendWantsAgain, friendLeft; float nextShow, putBack; int friendHeld = -1; string friendMenu;
        Transform seat, menu, side, promo, over;
        TextMeshPro status, moveList, tip;
        int selected = -1, chosenPromotion;
        PieceView held; Hand holder; Vector3 holdOffset; Quaternion holdTurn;
        bool rayHeld; Vector3 rayOffset;
        Move? choice;
        bool leave;
        Coroutine loop;

        void Start()
        {
            Application.targetFrameRate = 72;
            Time.fixedDeltaTime = 1 / 72f;
            gameObject.AddComponent<Sfx>().Build();
            gameObject.AddComponent<Fx>().Build();
            Worlds = new GameObject("World").AddComponent<WorldManager>();
            Worlds.Sun = sun; Worlds.Build();
            Worlds.Load(Mathf.Clamp(PlayerPrefs.GetInt("world", 0), 0, WorldDef.All.Length - 1));
            Level = (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt("level", 1), 0, 3);
            Side = Mathf.Clamp(PlayerPrefs.GetInt("side", 0), 0, 2);

            Rig = new GameObject("Player").AddComponent<PlayerRig>();
            Rig.Scripted = AutoTestHook.Requested;
            Rig.Build();
            Board = new GameObject("Board").AddComponent<BoardView>();
            Board.TableHeight = PlayerPrefs.GetFloat("height", 0.76f);
            Board.Build();
            Battle = gameObject.AddComponent<Battle>();
            Battle.Rig = Rig; Battle.Board = Board; Battle.Worlds = Worlds;
            seat = new GameObject("Seat").transform;
            Roam = new Explorer(Rig, Board, Worlds, Battle, seat) { Tilt = () => menu ? 18 : over ? 28 : Roam.Above ? 75 : 40 };
            Worlds.Viewer = Rig.Head.transform;
            useful = Useful;
            Link = new FriendLink();
            Friend = new GameObject("Friend").AddComponent<FriendView>(); Friend.Build();
            Link.Live = line => Friend.Take(line, Board.TableHeight);

            Game = new ChessGame();
            Board.Sync(Game.Board);
            ShowMenu();
            StartCoroutine(SettleIn());
        }

        IEnumerator SettleIn()
        {
            // The headset needs a moment before it reports where the head is.
            for (int i = 0; i < (Rig.IsVr ? 30 : 2); i++) yield return null;
            while (!Rig.HeadTracked) yield return null;
            Roam.Sit();
            Rig.Fade(false);
        }

        void OnDestroy() { if (Link != null) Link.Leave(); ai.Cancel(); PlayerPrefs.Save(); }

        // ---------------------------------------------------------------- menu
        UiButton Btn(string id, Transform parent, string label, Vector3 pos, Vector2 size, float h, System.Action<Hand> click)
        {
            UiButton b = Ui.Button(parent, label, pos, size, h, click);
            Buttons[id] = b;
            return b;
        }

        static void Clear(ref Transform t) { if (t) { t.gameObject.SetActive(false); Destroy(t.gameObject); } t = null; }

        void ShowMenu()
        {
            State = Phase.Menu; friendMenu = null;
            Clear(ref side); Clear(ref over); Clear(ref promo); Clear(ref menu);
            Buttons.Clear();
            Roam.SetHome(0);
            menu = Ui.Panel("Menu", seat, new Vector3(0, 1.50f, 0.95f), Quaternion.identity, new Vector2(1.72f, 0.98f));
            Ui.Text(menu, "<b>QUEST CHESS</b>", new Vector3(0, 0.425f, -0.004f), new Vector2(1.6f, 0.1f), 0.075f).color = new Color(1f, 0.82f, 0.42f);

            Ui.Text(menu, "Choose your world", new Vector3(0, 0.352f, -0.004f), new Vector2(1.6f, 0.05f), 0.032f);
            tip = Ui.Text(menu, "", new Vector3(0, 0.012f, -0.004f), new Vector2(1.6f, 0.05f), 0.030f);
            for (int i = 0; i < WorldDef.All.Length; i++)
            {
                int w = i;
                UiButton b = Btn("world" + i, menu, WorldDef.All[i].Title, new Vector3((i - 2) * 0.334f, 0.185f, -0.004f), new Vector2(0.315f, 0.25f), 0.026f, h => PickWorld(w));
                b.Label.transform.localPosition = new Vector3(0, -0.096f, -0.004f);
                var m = new Material(GameAssets.I.glowAlpha) { renderQueue = 3004 };
                foreach (GameAssets.WorldModel x in GameAssets.I.worlds) if (x.id == WorldDef.All[i].Id && x.thumb) m.mainTexture = x.thumb;
                Shapes.Flat("Thumb", b.transform, Shapes.RoundedRect(0.295f, 0.165f, 0.01f), m).transform.localPosition = new Vector3(0, 0.030f, -0.003f);
            }
            Ui.Text(menu, "Opponent", new Vector3(-0.72f, -0.095f, -0.004f), new Vector2(0.25f, 0.05f), 0.030f);
            string[] lv = { "Beginner", "Casual", "Strong", "Master" };
            for (int i = 0; i < 4; i++) { int k = i; Btn("level" + i, menu, lv[i], new Vector3(-0.42f + i * 0.345f, -0.095f, -0.004f), new Vector2(0.325f, 0.082f), 0.032f, h => { Level = (Difficulty)k; PlayerPrefs.SetInt("level", k); MarkMenu(); }); }
            Ui.Text(menu, "You play", new Vector3(-0.72f, -0.205f, -0.004f), new Vector2(0.25f, 0.05f), 0.030f);
            string[] sd = { "Ivory (first)", "Obsidian", "Surprise me" };
            for (int i = 0; i < 3; i++) { int k = i; Btn("side" + i, menu, sd[i], new Vector3(-0.363f + i * 0.46f, -0.205f, -0.004f), new Vector2(0.44f, 0.082f), 0.032f, h => { Side = k; PlayerPrefs.SetInt("side", k); MarkMenu(); }); }
            Btn("start", menu, "<b>START GAME</b>", new Vector3(-0.31f, -0.36f, -0.004f), new Vector2(0.58f, 0.13f), 0.050f, h => StartGame());
            Btn("friend", menu, "PLAY A FRIEND", new Vector3(0.31f, -0.36f, -0.004f), new Vector2(0.58f, 0.13f), 0.044f, h => { if (!switching) ShowFriendMenu("choose"); });
            MarkMenu();
        }

        // ---------------------------------------------------------------- playing a friend
        /// <summary>page: "choose", "host" or "find".</summary>
        void ShowFriendMenu(string page)
        {
            string problem = Link.Problem;
            if (page == "choose") Link.Close();
            if (page == "host") Link.HostGame(Worlds.Index, Side == 0 || (Side == 2 && Random.value < 0.5f));
            if (page == "find") Link.Search();
            if (Link.Now == FriendLink.Stage.Off && page != "choose") { problem = Link.Problem; page = "choose"; }
            friendMenu = page;
            Clear(ref menu); Buttons.Clear();
            menu = Ui.Panel("Menu", seat, new Vector3(0, 1.50f, 0.95f), Quaternion.identity, new Vector2(1.72f, 0.98f));
            Ui.Text(menu, "<b>PLAY A FRIEND</b>", new Vector3(0, 0.395f, -0.004f), new Vector2(1.6f, 0.1f), 0.070f).color = new Color(1f, 0.82f, 0.42f);
            tip = Ui.Text(menu, "", new Vector3(0, 0.255f, -0.004f), new Vector2(1.55f, 0.15f), 0.034f);
            if (page == "choose")
            {
                tip.text = problem ?? "Both of you need this game open and the same Wi-Fi.\nOne of you hosts, then the other finds the game.";
                Btn("host", menu, "<b>HOST A GAME</b>", new Vector3(-0.38f, -0.01f, -0.004f), new Vector2(0.70f, 0.20f), 0.052f, h => ShowFriendMenu("host"));
                Btn("find", menu, "<b>FIND A GAME</b>", new Vector3(0.38f, -0.01f, -0.004f), new Vector2(0.70f, 0.20f), 0.052f, h => ShowFriendMenu("find"));
                Ui.Text(menu, "The host's world and side are used: " + Worlds.Def.Title + ", " + (Side == 0 ? "host plays ivory" : Side == 1 ? "host plays obsidian" : "surprise sides"), new Vector3(0, -0.175f, -0.004f), new Vector2(1.5f, 0.05f), 0.028f);
            }
            Btn("back", menu, "Back", new Vector3(0, -0.375f, -0.004f), new Vector2(0.44f, 0.11f), 0.040f, h => { if (friendMenu == "choose") { Link.Close(); ShowMenu(); } else ShowFriendMenu("choose"); });
        }

        void FriendMenuTick()
        {
            if (friendMenu == null) return;
            if (Online) { friendMenu = null; StartCoroutine(MeetFriend()); return; }
            string dots = new string('.', 1 + (int)(Time.unscaledTime * 1.5f) % 3);
            if (friendMenu == "host") tip.text = "Waiting for your friend" + dots + "\nOn the other headset: <b>Play a friend</b>, then <b>Find a game</b>.";
            if (friendMenu != "find") return;
            if (Link.Now == FriendLink.Stage.Off) { ShowFriendMenu("choose"); return; } // joining failed, and Link.Problem says why
            if (Link.Now == FriendLink.Stage.Joining) { tip.text = "Joining" + dots; return; }
            tip.text = Link.Hosts.Count == 0 ? "Looking for a game on this Wi-Fi" + dots + "\nYour friend should choose <b>Host a game</b> first." : "Choose a game to join";
            for (int i = 0; i < 4; i++)
            {
                UiButton b; string id = "join" + i;
                bool have = Buttons.TryGetValue(id, out b) && b;
                if (i >= Link.Hosts.Count) { if (have) { Destroy(b.gameObject); Buttons.Remove(id); } continue; }
                FriendLink.Host host = Link.Hosts[i];
                bool ok = host.SameVersion && !host.Busy;
                string label = ok ? "Join the " + host.Name : host.Name + (host.SameVersion ? " (already playing)" : " (has a different version of the game)");
                if (!have) { int k = i; b = Btn(id, menu, label, new Vector3(0, 0.115f - i * 0.115f, -0.004f), new Vector2(1.1f, 0.10f), 0.038f, h => { if (k < Link.Hosts.Count && Link.Hosts[k].SameVersion && !Link.Hosts[k].Busy) Link.Join(Link.Hosts[k]); }); }
                b.Label.text = label;
            }
        }

        IEnumerator MeetFriend()
        {
            Rig.Fade(true);
            while (Rig.Fading) yield return null;
            Worlds.Load(Link.World);
            Friend.Forget();
            Begin(Core.Board.StartFen, Link.IsHost == Link.HostWhite);
            yield return null;
            Rig.Fade(false);
        }

        /// <summary>Runs every frame, battles and fades included, so the friend never seems frozen.</summary>
        void FriendTick()
        {
            Link.Tick();
            bool table = State != Phase.Battle && State != Phase.Menu;
            Friend.Tick(Online && Link.Linked && table);
            if (!Online) return;
            if (Time.unscaledTime >= nextShow)
            {
                nextShow = Time.unscaledTime + 1 / 18f;
                Link.Show(FriendView.Describe(Rig, Board.TableHeight, State == Phase.Battle, held ? held.Square : -1, held ? held.transform.localPosition : Vector3.zero));
            }
            if (State == Phase.Thinking) FriendCarries();
            if (State == Phase.Over) AnotherGame();
            if (State == Phase.Thinking || State == Phase.PlayerTurn) { string s = Status(); if (status && status.text != s) status.text = s; }
        }

        /// <summary>Moves the piece the friend is holding, and puts it back if they change their mind.</summary>
        void FriendCarries()
        {
            int now = Link.Linked && Friend.Held >= 0 && Board.At[Friend.Held] && Board.At[Friend.Held].White != HumanWhite ? Friend.Held : -1;
            if (now >= 0) putBack = Time.unscaledTime + 0.3f;
            else if (Time.unscaledTime < putBack) return; // a move usually follows, and carries on from here
            if (friendHeld != now && friendHeld >= 0 && Board.At[friendHeld]) Board.Settle(Board.At[friendHeld], friendHeld);
            friendHeld = now;
            if (now < 0) return;
            Transform t = Board.At[now].transform;
            t.localPosition = Vector3.Lerp(t.localPosition, Friend.HeldAt, 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime));
        }

        void AnotherGame()
        {
            while (Link.Events.Count > 0)
            {
                string e = Link.Events.Dequeue();
                if (e == "N") friendWantsAgain = true;
                if (e == "X") { friendLeft = true; Link.Close(); UiButton b; if (Buttons.TryGetValue("again", out b) && b) b.gameObject.SetActive(false); status.text = "Your friend left"; return; }
            }
            UiButton again;
            if (Buttons.TryGetValue("again", out again) && again) again.Label.text = wantAgain ? "Waiting..." : friendWantsAgain ? "Friend is ready!" : "Play again";
            if (wantAgain && friendWantsAgain) Begin(Core.Board.StartFen, !HumanWhite); // change sides
        }

        string Status()
        {
            if (Game.IsOver) return "Game over";
            if (Online && !Link.Linked) return "Connection lost. Reconnecting...";
            if (State == Phase.Thinking) return !Online ? "Thinking..." : Friend.Fighting ? "Friend is in battle!" : "Friend's turn";
            if (State == Phase.PlayerTurn) return Game.InCheck ? "You are in check!" : "Your move";
            return "";
        }

        /// <summary>Waits for the friend's next action. A move is left in `friendMove`; anything else ends the game.</summary>
        IEnumerator AwaitFriend()
        {
            friendMove = new Move();
            while (Link.Events.Count == 0) yield return null;
            string e = Link.Events.Dequeue();
            if (e == "R") Game.Resign(!HumanWhite);
            else if (e == "D" && Game.ClaimDraw()) { }
            else if (e == "X") FriendGone();
            else if (!ReadMove(e, out friendMove)) { Debug.LogWarning("The friend sent something that is not a legal move"); Link.Leave(); FriendGone(); }
        }
        Move friendMove;

        bool ReadMove(string e, out Move m)
        {
            m = new Move();
            if (e.Length < 6 || e.Length > 7 || !e.StartsWith("M ")) return false;
            for (int i = 2; i < 6; i++) if (i % 2 == 0 ? e[i] < 'a' || e[i] > 'h' : e[i] < '1' || e[i] > '8') return false;
            return Game.TryFind(Core.Board.ParseSquare(e.Substring(2, 2)), Core.Board.ParseSquare(e.Substring(4, 2)), e.Length == 7 ? " pnbrqk".IndexOf(e[6]) : 0, out m);
        }

        void FriendGone() { friendLeft = true; Link.Close(); Game.Resign(!HumanWhite); }

        void MarkMenu()
        {
            for (int i = 0; i < 5; i++) Buttons["world" + i].Selected = i == Worlds.Index;
            for (int i = 0; i < 4; i++) Buttons["level" + i].Selected = i == (int)Level;
            for (int i = 0; i < 3; i++) Buttons["side" + i].Selected = i == Side;
            tip.text = Worlds.Def.Blurb;
        }

        bool switching;
        void PickWorld(int i) { if (i != Worlds.Index && !switching) StartCoroutine(SwitchWorld(i)); }

        IEnumerator SwitchWorld(int i)
        {
            switching = true;
            Rig.Fade(true);
            while (Rig.Fading) yield return null;
            Worlds.Load(i);
            PlayerPrefs.SetInt("world", i);
            if (State == Phase.Menu) MarkMenu();
            yield return null;
            Rig.Fade(false);
            switching = false;
        }

        public void StartGame(string fen = Core.Board.StartFen)
        {
            Begin(fen, Side == 0 || (Side == 2 && Random.value < 0.5f));
        }

        void Begin(string fen, bool white)
        {
            wantAgain = friendWantsAgain = friendLeft = false; friendHeld = -1;
            if (loop != null) StopCoroutine(loop);
            Clear(ref menu); Clear(ref over);
            Buttons.Clear();
            HumanWhite = white;
            Roam.SetHome(HumanWhite ? 0 : 180);
            Game = new ChessGame(fen);
            Board.Sync(Game.Board);
            Roam.Sit();
            BuildSidePanel();
            Sfx.Play("start", Board.transform.position, 0.8f);
            leave = false;
            loop = StartCoroutine(Play());
        }

        void BuildSidePanel()
        {
            Clear(ref side);
            side = Ui.Panel("Game panel", seat, Vector3.zero, Quaternion.identity, new Vector2(0.56f, 0.66f));
            ArrangeSidePanel();
            status = Ui.Text(side, "", new Vector3(0, 0.275f, -0.004f), new Vector2(0.52f, 0.08f), 0.036f);
            status.color = new Color(1f, 0.82f, 0.42f);
            moveList = Ui.Text(side, "", new Vector3(0, 0.145f, -0.004f), new Vector2(0.46f, 0.17f), 0.028f, TextAlignmentOptions.TopLeft);
            Btn("undo", side, "Undo", new Vector3(-0.135f, 0.005f, -0.004f), new Vector2(0.245f, 0.075f), 0.030f, h => Undo());
            Btn("draw", side, "Claim draw", new Vector3(0.135f, 0.005f, -0.004f), new Vector2(0.245f, 0.075f), 0.030f, h => { if (State == Phase.PlayerTurn) if (Game.ClaimDraw()) { if (Online) Link.Tell("D"); choice = new Move(); } });
            Btn("resign", side, "Resign", new Vector3(-0.135f, -0.083f, -0.004f), new Vector2(0.245f, 0.075f), 0.030f, h => { if (State == Phase.PlayerTurn) { Game.Resign(HumanWhite); if (Online) Link.Tell("R"); choice = new Move(); } });
            Btn("menu", side, "Main menu", new Vector3(0.135f, -0.083f, -0.004f), new Vector2(0.245f, 0.075f), 0.030f, h => Quit());
            // Look at the board from somewhere else.
            bool vr = Rig.IsVr;
            Btn("left", side, vr ? "< Left" : "< Left (Q)", new Vector3(-0.179f, -0.171f, -0.004f), new Vector2(0.158f, 0.075f), 0.024f, h => Roam.Step(1));
            Btn("above", side, vr ? "Above" : "Above (F)", new Vector3(0, -0.171f, -0.004f), new Vector2(0.176f, 0.075f), 0.024f, h => Roam.ToggleAbove());
            Btn("right", side, vr ? "Right >" : "Right (E) >", new Vector3(0.179f, -0.171f, -0.004f), new Vector2(0.158f, 0.075f), 0.024f, h => Roam.Step(-1));
            Btn("recentre", side, vr ? "Back to my seat" : "Back to my seat (R)", new Vector3(0, -0.262f, -0.004f), new Vector2(0.515f, 0.075f), 0.028f, h => Roam.Sit());
        }

        /// <summary>To the player's left. On a screen it sits where the fixed view shows all of it.</summary>
        void ArrangeSidePanel()
        {
            if (!side) return;
            if (Rig.IsVr) { side.localPosition = new Vector3(-0.80f, 1.22f, 0.34f); side.localRotation = Quaternion.Euler(8, -48, 0); }
            else if (Roam.Above) { side.localPosition = new Vector3(-0.74f, Board.TableHeight + 0.04f, 0); side.localRotation = Quaternion.Euler(75, 0, 0); }
            else { side.localPosition = new Vector3(-0.78f, 1.02f, 0.62f); side.localRotation = Quaternion.Euler(8, -32, 0); }
        }

        void Quit()
        {
            if (State == Phase.Battle) return;
            leave = true;
            Link.Leave(); Friend.Forget();
            ai.Cancel();
            if (loop != null) StopCoroutine(loop);
            LetGo();
            StopAllCoroutines(); switching = false;
            Board.ClearMarks();
            Game = new ChessGame();
            Board.Sync(Game.Board);
            ShowMenu();
            Roam.Sit();
            Rig.Fade(false);
        }

        void RefreshPanel()
        {
            if (!status) return;
            status.text = Status();
            var sb = new StringBuilder();
            int n = Game.Notation.Count, first = Mathf.Max(0, (n - 1) / 2 - 3) * 2;
            for (int i = first; i < n; i += 2) sb.Append(i / 2 + 1).Append(". ").Append(Game.Notation[i]).Append("<pos=55%>").Append(i + 1 < n ? Game.Notation[i + 1] : "").Append('\n');
            if (n == 0) sb.Append(Rig.IsVr ? "Left stick: walk around\nRight stick: round the table\nA or X: look from above\nB or Y: back to your seat" : "W A S D: walk    Shift: run\nRight mouse button: look\nMouse wheel: zoom");
            moveList.text = sb.ToString();
            UiButton b;
            if (Buttons.TryGetValue("draw", out b)) b.gameObject.SetActive(Game.CanClaimDraw && !Game.IsOver);
            if (Buttons.TryGetValue("resign", out b)) b.gameObject.SetActive(!Game.IsOver);
            if (Buttons.TryGetValue("undo", out b)) b.gameObject.SetActive(Game.Moves.Count >= 2 && State == Phase.PlayerTurn && !Online);
        }

        void Undo()
        {
            if (State != Phase.PlayerTurn || Game.Moves.Count < 2 || Online) return;
            LetGo();
            Game.UndoLast(); Game.UndoLast();
            Board.Sync(Game.Board);
            Remark(-1);
            RefreshPanel();
        }

        // ---------------------------------------------------------------- the game itself
        IEnumerator Play()
        {
            while (!Game.IsOver && !leave)
            {
                Move move;
                if (Game.Board.WhiteToMove == HumanWhite)
                {
                    State = Phase.PlayerTurn; choice = null; selected = -1;
                    Remark(-1); RefreshPanel();
                    while (choice == null && !Link.FriendLeft) yield return null;
                    if (choice == null) { LetGo(); FriendGone(); break; }
                    move = choice.Value;
                    if (move.IsNull) break; // resigned or drew
                    if (Online) Link.Tell("M " + move.ToUci());
                }
                else if (Online)
                {
                    State = Phase.Thinking; RefreshPanel(); Remark(-1);
                    yield return AwaitFriend();
                    if (friendMove.IsNull) continue;
                    move = friendMove;
                }
                else
                {
                    State = Phase.Thinking; RefreshPanel(); Remark(-1);
                    float t0 = Time.time;
                    if (OpponentOverride != null) move = OpponentOverride(Game);
                    else
                    {
                        Board position = Game.Board.Clone(); Difficulty level = Level;
                        Task<Move> think = Task.Run(() => ai.Think(position, level));
                        while (!think.IsCompleted) yield return null;
                        if (think.IsFaulted) { Debug.LogException(think.Exception); move = Game.LegalMoves[0]; } else move = think.Result;
                    }
                    while (Time.time - t0 < 0.6f) yield return null; // never answers unnervingly fast
                }
                yield return Perform(move);
            }
            State = Phase.Over;
            RefreshPanel();
            ShowResult();
        }

        IEnumerator Perform(Move m)
        {
            State = Phase.Moving;
            bool human = Game.Board.WhiteToMove == HumanWhite;
            PieceView mover = Board.At[m.From], victim = m.IsCapture ? Board.At[m.CaptureSquare] : null;
            if (!Game.Play(m)) { Debug.LogError("Illegal move reached the board: " + m.ToUci()); yield break; }
            RefreshPanel();
            Board.ClearMarks();
            Board.At[m.From] = null;
            if (victim) Board.At[m.CaptureSquare] = null;

            if (victim && human)
            {
                State = Phase.Battle;
                Board.Settle(mover, m.From);
                side.gameObject.SetActive(false);
                yield return Battle.Run(victim, mover);
                side.gameObject.SetActive(true);
                Roam.Place();
                Rig.Fade(false);
                State = Phase.Moving;
            }
            float dist = (Board.transform.InverseTransformPoint(mover.transform.position) - BoardView.SquarePos(m.To)).magnitude;
            yield return Board.Hop(mover, m.To, Mathf.Clamp(0.22f + dist * 0.05f, 0.18f, 0.6f));
            if (victim && !human)
            {
                Breakable.BurstOnTable(victim, Board.transform);
                Sfx.Play("boom", mover.transform.position, 0.55f, 1.5f); Sfx.Play("crumble", mover.transform.position, 0.6f, 1.4f);
                Destroy(victim.gameObject);
                yield return new WaitForSeconds(0.35f);
            }
            if (m.IsCastle)
            {
                bool king = m.To > m.From;
                int from = king ? m.From + 3 : m.From - 4, to = king ? m.From + 1 : m.From - 1;
                PieceView rook = Board.At[from];
                Board.At[from] = null;
                yield return Board.Hop(rook, to, 0.35f);
            }
            if (m.Promotion != 0)
            {
                Destroy(mover.gameObject);
                Board.Spawn(m.To, Game.Board.Sq[m.To]);
                Vector3 at = Board.transform.TransformPoint(BoardView.SquarePos(m.To) + Vector3.up);
                Fx.Sparkle(at, new Color(1, 0.85f, 0.4f), 0.05f, 30); Sfx.Play("magic", at);
            }
            if (Game.InCheck && !Game.IsOver) Sfx.Play("check", Board.transform.position, 0.7f);
        }

        void ShowResult()
        {
            string title, why;
            bool draw = Game.Winner == 0, won = (Game.Winner == 1) == HumanWhite && !draw;
            title = draw ? "Draw" : won ? "Victory!" : "Defeat";
            switch (Game.State)
            {
                case GameState.Checkmate: why = "Checkmate"; break;
                case GameState.Stalemate: why = "Stalemate: no legal moves"; break;
                case GameState.InsufficientMaterial: why = "Not enough pieces left to win"; break;
                case GameState.FivefoldRepetition: why = "The same position came up five times"; break;
                case GameState.SeventyFiveMoves: why = "75 moves without progress"; break;
                case GameState.DrawClaimed: why = "Draw claimed"; break;
                default: why = friendLeft ? "Your friend left the game" : won ? "Your friend resigned" : "You resigned"; break;
            }
            Remark(-1);
            Clear(ref promo);
            Clear(ref over);
            over = Ui.Panel("Result", seat, new Vector3(0, 1.42f, 0.85f), Quaternion.identity, new Vector2(0.95f, 0.48f));
            Ui.Text(over, "<b>" + title + "</b>", new Vector3(0, 0.145f, -0.004f), new Vector2(0.9f, 0.12f), 0.095f).color = new Color(1f, 0.82f, 0.42f);
            Ui.Text(over, why, new Vector3(0, 0.03f, -0.004f), new Vector2(0.9f, 0.06f), 0.038f);
            Btn("again", over, "Play again", new Vector3(-0.225f, -0.12f, -0.004f), new Vector2(0.41f, 0.11f), 0.040f, h => { if (!Online) StartGame(); else if (!wantAgain) { wantAgain = true; Link.Tell("N"); } });
            Buttons["again"].gameObject.SetActive(!friendLeft);
            Btn("overmenu", over, "Main menu", new Vector3(0.225f, -0.12f, -0.004f), new Vector2(0.41f, 0.11f), 0.040f, h => Quit());
            Roam.FacePanels(false);
            Sfx.Play(won ? "win" : draw ? "check" : "lose", Board.transform.position, 0.9f);
            if (won) for (int i = -1; i <= 1; i++) Fx.Confetti(Board.transform.position + seat.rotation * new Vector3(i * 0.6f, 0.55f, 0.7f), 0.2f);
        }

        // ---------------------------------------------------------------- hands on the table
        void Update()
        {
            foreach (Hand h in Rig.Hands) Rig.ShowLaser(h, false, 0);
            FriendTick();
            if (!Rig.Clear) return;
            if (State != Phase.Battle)
            {
                // B or Y turns the player back to the table, as does putting the headset on or a system recentre.
                bool ask = Rig.NeedsSeat | Rig.SeatDown;
                if (Rig.IsVr) foreach (Hand h in Rig.Hands) ask |= h.CancelDown;
                if (ask && Rig.HeadTracked) { Rig.NeedsSeat = false; LetGo(); Roam.Sit(); }
            }
            Rig.SeatDown = false;
            Roam.Tick(State == Phase.Battle, State == Phase.Menu);
            ArrangeSidePanel();
            Ui.Tick(Rig);
            if (State == Phase.Menu) FriendMenuTick();
            if (State != Phase.Battle) AdjustHeight();
            if (State == Phase.PlayerTurn && choice == null) TableInput();
        }

        void AdjustHeight()
        {
            float s = Rig.HeightInput;
            if (s == 0) return;
            Board.TableHeight = Mathf.Clamp(Board.TableHeight + s * 0.25f * Time.deltaTime, 0.45f, 1.15f);
            Board.SetTable();
            PlayerPrefs.SetFloat("height", Board.TableHeight);
        }

        void Remark(int hover) { Board.ShowMarks(Game, selected, hover); }

        System.Func<int, bool> useful;

        /// <summary>Clicking here would do something: it holds a piece that can move, or the selected piece can go there.</summary>
        bool Useful(int square)
        {
            IList<Move> all = Game.LegalMoves;
            for (int i = 0; i < all.Count; i++) if (all[i].From == square || (selected >= 0 && all[i].From == selected && all[i].To == square)) return true;
            return false;
        }

        void TableInput()
        {
            int hover = -1;
            if (held) { hover = Carry(); Remark(hover); return; }
            foreach (Hand h in Rig.Hands)
            {
                if (!h.Tracked || h.OverUi) continue;
                // Reach out and pick a piece up.
                PieceView near = Rig.IsVr || Rig.Scripted ? Board.Nearest(h.Grip.position, 0.045f, HumanWhite) : null;
                if (near)
                {
                    hover = near.Square;
                    if (h.GripDown || h.TriggerDown) { Take(near, h, false); return; }
                    continue;
                }
                // Or point at it from a distance.
                Vector3 p;
                int s = Board.Pick(h.AimRay, out p, useful);
                if (s < 0) continue;
                Rig.ShowLaser(h, true, (Board.transform.TransformPoint(p) - h.Aim.position).magnitude);
                hover = s;
                if (!h.TriggerDown && !h.GripDown) continue;
                if (selected >= 0 && TryChoose(selected, s)) return;
                PieceView v = Board.At[s];
                if (v && v.White == HumanWhite) { selected = s; Sfx.Play("lift", v.transform.position, 0.5f); h.Buzz(0.3f, 0.03f); if (h.GripDown || !Rig.IsVr) { Take(v, h, true); return; } }
                else { if (selected >= 0) Sfx.Play("deny", Board.transform.position, 0.4f); selected = -1; }
            }
            Remark(hover);
        }

        void Take(PieceView v, Hand h, bool byRay)
        {
            held = v; holder = h; rayHeld = byRay; selected = v.Square;
            holdOffset = h.Grip.InverseTransformPoint(v.transform.position);
            holdTurn = Quaternion.Inverse(h.Grip.rotation) * v.transform.rotation;
            // Pointing at the top of a piece looks past its square, so remember the difference.
            rayOffset = byRay ? BoardView.SquarePos(v.Square) - RayOnBoard(h, v.Square) : Vector3.zero;
            Sfx.Play("lift", v.transform.position, 0.6f);
            h.Buzz(0.4f, 0.04f);
        }

        Vector3 RayOnBoard(Hand h, int otherwise)
        {
            Vector3 o = Board.transform.InverseTransformPoint(h.Aim.position), d = Board.transform.InverseTransformDirection(h.Aim.forward);
            return d.y < -1e-4f ? o + d * (-o.y / d.y) : BoardView.SquarePos(otherwise);
        }

        /// <summary>Moves the held piece with the hand and returns the square it would land on.</summary>
        int Carry()
        {
            int target;
            Transform t = held.transform;
            if (rayHeld)
            {
                Vector3 p = RayOnBoard(holder, held.Square) + rayOffset;
                p.x = Mathf.Clamp(p.x, -5, 5); p.z = Mathf.Clamp(p.z, -5, 5); p.y = 0.55f;
                t.localPosition = Vector3.Lerp(t.localPosition, p, 1 - Mathf.Exp(-22 * Time.deltaTime));
                target = BoardView.SquareAt(new Vector3(p.x, 0, p.z));
            }
            else
            {
                t.position = holder.Grip.TransformPoint(holdOffset);
                t.rotation = holder.Grip.rotation * holdTurn;
                target = BoardView.SquareAt(t.localPosition);
                if (t.localPosition.y > 5) target = -1;
            }
            if (holder.GripHeld || holder.TriggerHeld) return target;

            // Released.
            PieceView v = held; Hand h = holder; bool clicked = rayHeld && target == v.Square;
            held = null; holder = null;
            if (target >= 0 && target != v.Square && TryChoose(v.Square, target)) { h.Buzz(0.5f, 0.05f); return -1; }
            Board.Settle(v, v.Square);
            Sfx.Play(target == v.Square || target < 0 ? "tap" : "deny", v.transform.position, 0.5f);
            if (!clicked) selected = -1; // a quick click leaves the piece selected so a second click can move it
            return -1;
        }

        void LetGo()
        {
            if (held) Board.Settle(held, held.Square);
            held = null; holder = null; selected = -1;
        }

        bool TryChoose(int from, int to)
        {
            Move m;
            if (!Game.TryFind(from, to, Piece.Queen, out m)) return false;
            if (m.Promotion != 0) StartCoroutine(AskPromotion(from, to)); else choice = m;
            return true;
        }

        IEnumerator AskPromotion(int from, int to)
        {
            State = Phase.Promotion;
            Board.Settle(Board.At[from], from);
            chosenPromotion = 0;
            Roam.FacePanels(true);
            promo = Ui.Panel("Promotion", seat, new Vector3(0, 1.32f, 0.62f), Quaternion.Euler(8, 0, 0), new Vector2(0.92f, 0.36f));
            Ui.Text(promo, "Promote your pawn", new Vector3(0, 0.135f, -0.004f), new Vector2(0.8f, 0.06f), 0.036f);
            int[] kinds = { Piece.Queen, Piece.Knight, Piece.Rook, Piece.Bishop };
            for (int i = 0; i < 4; i++)
            {
                int k = kinds[i];
                UiButton b = Btn("promo" + k, promo, PieceView.Names[k], new Vector3((i - 1.5f) * 0.22f, -0.035f, -0.004f), new Vector2(0.20f, 0.24f), 0.028f, h => chosenPromotion = k);
                b.Label.transform.localPosition = new Vector3(0, -0.095f, -0.004f);
                b.Prop = new GameObject("Icon").transform;
                b.Prop.SetParent(b.transform, false);
                b.Prop.localPosition = new Vector3(0, -0.065f, -0.06f); b.Prop.localScale = Vector3.one * 0.075f;
                GameAssets.I.Spawn(GameAssets.I.pieces[k - 1], HumanWhite ? "White" : "Black", b.Prop);
            }
            while (chosenPromotion == 0 && !Link.FriendLeft) yield return null;
            Clear(ref promo);
            Move m;
            State = Phase.PlayerTurn;
            if (chosenPromotion != 0 && Game.TryFind(from, to, chosenPromotion, out m)) choice = m;
        }
    }
}
