using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace QuestChess
{
    public enum Weapon { None, Hammer, Cannon, Bomb, Throw }

    /// <summary>
    /// The first-person capture. The board becomes life-size, the player picks a weapon and destroys the captured piece,
    /// then everything returns to the table. The capture always stands, so chess rules are never affected.
    /// </summary>
    public sealed class Battle : MonoBehaviour
    {
        public PlayerRig Rig;
        public BoardView Board;
        public WorldManager Worlds;

        public bool Running { get; private set; }
        public bool Choosing { get; private set; }
        public Weapon Chosen { get; private set; }
        public Breakable Target { get; private set; }
        public readonly Dictionary<Weapon, UiButton> Rack = new Dictionary<Weapon, UiButton>();
        /// <summary>Cannon aim point and thrown piece, exposed for the automated tests.</summary>
        public Rigidbody Thrown { get; private set; }

        const float RackRange = 3.3f, HammerRange = 1.15f, CannonRange = 4.1f;

        Transform stage, debris;
        PieceView victim;
        Vector3 toVictim;
        Hand hand;
        TextMeshPro hint; Transform hintBack; float lastInput;
        bool skip;
        readonly List<GameObject> hidden = new List<GameObject>();

        public IEnumerator Run(PieceView target, PieceView attacker)
        {
            Running = true; skip = false; Chosen = Weapon.None; hand = null; Thrown = null;
            victim = target;
            Rig.Fade(true);
            while (Rig.Fading) yield return null;

            stage = new GameObject("Battle stage").transform;
            debris = new GameObject("Debris").transform; debris.SetParent(stage, false);
            Board.ClearMarks();
            Board.SetLifeSize();
            Worlds.SetBattle(true);
            Physics.gravity = Vector3.down * Worlds.Def.Gravity;
            Floor();
            attacker.gameObject.SetActive(false); hidden.Add(attacker.gameObject);

            Vector3 v = victim.transform.position;
            toVictim = -BestApproach(v, attacker.transform.position);
            ClearLane(v, v - toVictim * CannonRange);
            victim.transform.rotation = Quaternion.LookRotation(-toVictim); // it turns to face you
            Target = Breakable.Prepare(victim, debris, Worlds.Def.Drag);
            StandAt(RackRange, 6);
            hint = Ui.Text(stage, "", Vector3.zero, new Vector2(3.4f, 0.5f), 0.105f);
            hintBack = Shapes.Flat("Hint back", hint.transform, Shapes.Quad(), new Material(GameAssets.I.glowAlpha) { renderQueue = 3000, color = new Color(0.03f, 0.035f, 0.05f, 0.82f) }).transform;
            lastInput = Time.time;
            BuildRack();
            Hint("Choose how to destroy the " + PieceView.Names[victim.Kind].ToLowerInvariant() + "\n<size=62%>" + (Rig.IsVr ? "B or Y" : "Esc") + " skips the battle</size>");
            Rig.Fade(false);
            while (Rig.Fading) yield return null;

            float started = Time.time;
            Choosing = true;
            while (Chosen == Weapon.None && !skip) { Tremble(Time.time - started); CheckSkip(); yield return null; }
            Choosing = false;
            foreach (UiButton b in Rack.Values) Destroy(b.gameObject);
            Rack.Clear();
            Sfx.Play("magic", v + Vector3.up, 0.6f);

            if (!skip)
                switch (Chosen)
                {
                    case Weapon.Hammer: yield return Hammer(); break;
                    case Weapon.Cannon: yield return Cannon(); break;
                    case Weapon.Bomb: yield return Bomb(); break;
                    case Weapon.Throw: yield return Throw(); break;
                }
            if (!Target.Destroyed)
            {
                Fx.Explosion(Target.Centre); Sfx.Play("boom", Target.Centre);
                Target.ShatterAll(Target.Centre, 6);
            }

            // Savour it in slow motion.
            Vector3 end = Target.Centre;
            Hint("<b>" + PieceView.Names[victim.Kind].ToUpperInvariant() + " DESTROYED</b>");
            Fx.Confetti(new Vector3(v.x, v.y + 1.6f, v.z));
            foreach (Hand h in Rig.Hands) h.Buzz(0.8f, 0.25f);
            SetTimeScale(0.35f);
            yield return new WaitForSecondsRealtime(skip ? 0.3f : 1.1f);
            SetTimeScale(1);
            yield return new WaitForSecondsRealtime(skip ? 0.3f : 1.5f);

            Rig.Fade(true);
            while (Rig.Fading) yield return null;
            Rig.DesktopSwing = false;
            foreach (GameObject g in hidden) if (g) g.SetActive(true);
            hidden.Clear();
            Destroy(stage.gameObject);
            Destroy(victim.gameObject);
            Physics.gravity = Vector3.down * 9.81f;
            Worlds.SetBattle(false);
            Board.SetTable();
            Target = null;
            Running = false;
        }

        void OnDisable() { SetTimeScale(1); }

        static void SetTimeScale(float s) { Time.timeScale = s; Time.fixedDeltaTime = s / 72f; }

        /// <summary>The player can skip at any time, and a battle nobody is playing finishes itself.</summary>
        void CheckSkip()
        {
            foreach (Hand h in Rig.Hands)
            {
                if (h.CancelDown) skip = true;
                if (h.GripHeld || h.TriggerHeld || h.Velocity.magnitude > 0.6f) lastInput = Time.time;
            }
            if (Time.time - lastInput > 60) skip = true;
        }

        // ---------------------------------------------------------------- staging
        void Floor()
        {
            var a = new GameObject("Board floor").AddComponent<BoxCollider>();
            a.transform.SetParent(stage, false);
            a.size = new Vector3(10.4f, BoardView.Thickness, 10.4f); a.center = new Vector3(0, BoardView.Thickness / 2, 0);
            var b = new GameObject("Ground").AddComponent<BoxCollider>();
            b.transform.SetParent(stage, false);
            float r = Worlds.Def.GroundRadius;
            b.size = new Vector3(r * 2, 2, r * 2); b.center = new Vector3(0, -1, 0);
        }

        /// <summary>Direction from the victim to where the player should stand: near the attacker's side, on the board, with a clear view.</summary>
        Vector3 BestApproach(Vector3 v, Vector3 attacker)
        {
            Vector3 want = attacker - v; want.y = 0;
            if (want.sqrMagnitude < 0.01f) want = Vector3.back;
            want.Normalize();
            Vector3 best = want; float bestCost = float.MaxValue;
            for (int i = 0; i < 32; i++)
            {
                Vector3 d = Quaternion.Euler(0, i * 11.25f, 0) * want, p = v + d * CannonRange;
                float cost = Vector3.Angle(d, want) * 0.012f + 9 * Mathf.Max(0, Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) - 4.7f);
                foreach (PieceView o in Board.At)
                    if (o && o != victim && o.gameObject.activeSelf && InLane(o.transform.position, v, v + d * RackRange)) cost += 0.8f;
                if (cost < bestCost) { bestCost = cost; best = d; }
            }
            return best;
        }

        static bool InLane(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, b - a) / (b - a).sqrMagnitude);
            return (p - Vector3.Lerp(a, b, t)).magnitude < 0.85f;
        }

        void ClearLane(Vector3 v, Vector3 player)
        {
            foreach (PieceView o in Board.At)
                if (o && o != victim && o.gameObject.activeSelf && InLane(o.transform.position, v, player)) { o.gameObject.SetActive(false); hidden.Add(o.gameObject); }
        }

        void StandAt(float range, float pitch)
        {
            Vector3 v = victim.transform.position;
            Rig.PlaceAt(new Vector3(v.x, BoardView.Thickness, v.z) - toVictim * range, toVictim);
            Rig.SetPitch(pitch);
        }

        IEnumerator BlinkTo(float range, float pitch)
        {
            Rig.Fade(true);
            while (Rig.Fading) yield return null;
            StandAt(range, pitch);
            Rig.Fade(false);
            while (Rig.Fading) yield return null;
        }

        void Hint(string s)
        {
            hint.text = s;
            Vector3 v = victim.transform.position;
            hint.transform.position = new Vector3(v.x, BoardView.Thickness + PieceView.Heights[victim.Kind] + 0.75f, v.z);
            hint.transform.rotation = Quaternion.LookRotation(toVictim);
            hint.ForceMeshUpdate();
            Bounds b = hint.textBounds;
            hintBack.localPosition = b.center + Vector3.forward * 0.01f;
            hintBack.localScale = new Vector3(b.size.x + 0.16f, b.size.y + 0.09f, 1);
        }

        /// <summary>The doomed piece shivers, and glances about.</summary>
        void Tremble(float t)
        {
            victim.transform.rotation = Quaternion.LookRotation(-toVictim) * Quaternion.Euler(Mathf.Sin(t * 47) * 0.8f, Mathf.Sin(t * 1.7f) * 9, Mathf.Sin(t * 39) * 0.8f);
        }

        void BuildRack()
        {
            Vector3 eye = Rig.Head.transform.position;
            var set = new[] { Weapon.Hammer, Weapon.Cannon, Weapon.Bomb, Weapon.Throw };
            string[] names = { "War hammer", "Cannon", "Bomb", "Grab & throw" };
            for (int i = 0; i < 4; i++)
            {
                Quaternion q = Quaternion.LookRotation(toVictim) * Quaternion.Euler(0, (i - 1.5f) * 23, 0);
                Weapon w = set[i];
                UiButton b = Ui.Button(stage, names[i], Vector3.zero, new Vector2(0.36f, 0.42f), 0.036f, h => { Chosen = w; hand = h; });
                b.transform.position = new Vector3(eye.x, BoardView.Thickness + Mathf.Clamp(eye.y - BoardView.Thickness - 0.42f, 0.75f, 1.35f), eye.z) + q * Vector3.forward * 1.12f;
                b.transform.rotation = q * Quaternion.Euler(14, 0, 0);
                b.Label.transform.localPosition = new Vector3(0, -0.165f, -0.004f);
                b.Prop = Icon(w, b.transform);
                Rack[w] = b;
            }
        }

        Transform Icon(Weapon w, Transform parent)
        {
            var t = new GameObject("Icon").transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(0, 0.03f, -0.10f);
            GameAssets a = GameAssets.I;
            switch (w)
            {
                case Weapon.Hammer:
                    Place(a.hammer, t, new Vector3(0, -0.06f, 0), 0.30f); t.localRotation = Quaternion.Euler(0, 0, -28); break;
                case Weapon.Cannon:
                    Place(a.carriage, t, new Vector3(0, -0.09f, 0.0f), 0.15f); Place(a.barrel, t, new Vector3(0, -0.09f + 0.62f * 0.15f, 0), 0.15f); t.localRotation = Quaternion.Euler(0, 60, 0); break;
                case Weapon.Bomb: Place(a.bomb, t, new Vector3(0, -0.01f, 0), 0.62f); break;
                default: Place(a.shards[victim.Kind - 1], t, new Vector3(0, -0.09f, 0), 0.20f / PieceView.Heights[victim.Kind], victim.Set); break;
            }
            return t;
        }

        static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float scale, string set = "Props")
        {
            var holder = new GameObject(prefab.name).transform;
            holder.SetParent(parent, false);
            holder.localPosition = pos; holder.localScale = Vector3.one * scale;
            GameAssets.I.Spawn(prefab, set, holder);
            return holder.gameObject;
        }

        // ---------------------------------------------------------------- hammer
        IEnumerator Hammer()
        {
            yield return BlinkTo(HammerRange, 12);
            Hint(Rig.IsVr ? "Swing hard!" : "Click to swing");
            Rig.DesktopSwing = true;
            Transform h = Place(GameAssets.I.hammer, stage, Vector3.zero, 1.12f).transform;
            Vector3 last = Vector3.zero; bool first = true; float ready = 0;
            while (!Target.Destroyed && !skip)
            {
                // Models stand along +Y; a gripped rod points along the controller's forward axis.
                h.SetPositionAndRotation(hand.Grip.position, hand.Grip.rotation * Quaternion.Euler(90, 0, 0));
                Vector3 head = h.position + h.up * (0.60f * 1.12f);
                if (!first && Time.deltaTime > 0)
                {
                    Vector3 vel = (head - last) / Time.deltaTime;
                    float speed = vel.magnitude;
                    if (speed > 5 && Time.time > ready - 0.2f && Random.value < 0.15f) Sfx.Play("whoosh", head, Mathf.Min(1, speed / 14));
                    // Check along the path so a fast swing cannot pass straight through.
                    int steps = Mathf.Clamp(Mathf.CeilToInt((head - last).magnitude / 0.08f), 1, 16);
                    for (int i = 1; i <= steps && speed > 1.8f && Time.time > ready; i++)
                    {
                        Vector3 p = Vector3.Lerp(last, head, (float)i / steps);
                        if (!Target.Touches(p, 0.10f)) continue;
                        float power = Mathf.InverseLerp(1.8f, 11f, speed);
                        Target.Hit(p, Mathf.Lerp(0.30f, 0.80f, power), Vector3.ClampMagnitude(vel, 9) * 0.55f, Mathf.Lerp(1, 3.4f, power));
                        Sfx.Play("hit", p, Mathf.Lerp(0.55f, 1, power), Mathf.Lerp(1.15f, 0.85f, power));
                        hand.Buzz(Mathf.Lerp(0.5f, 1, power), 0.14f);
                        ready = Time.time + 0.28f;
                        break;
                    }
                }
                last = head; first = false;
                CheckSkip();
                yield return null;
            }
        }

        // ---------------------------------------------------------------- cannon
        IEnumerator Cannon()
        {
            yield return BlinkTo(CannonRange, 14);
            Hint(Rig.IsVr ? "Point to aim, pull the trigger to fire" : "Move the mouse to aim, click to fire");
            Vector3 v = victim.transform.position;
            Vector3 side = Vector3.Cross(Vector3.up, toVictim);
            Vector3 basePos = new Vector3(v.x, BoardView.Thickness, v.z) - toVictim * (CannonRange - 1.35f) + side * 0.42f;
            Transform carriage = Place(GameAssets.I.carriage, stage, Vector3.zero, 0.82f).transform;
            Transform barrel = Place(GameAssets.I.barrel, stage, Vector3.zero, 0.82f).transform;
            MeshRenderer sight = Shapes.Flat("Sight", stage, Shapes.Ring(), new Material(GameAssets.I.overlay) { color = new Color(1, 0.25f, 0.1f, 0.9f) });
            float recoil = 0, ready = 0;
            var balls = new List<Transform>(); var speeds = new List<Vector3>();
            while (!Target.Destroyed && !skip)
            {
                // Aim where the hand's ray crosses the plane the target stands in.
                Ray r = hand.AimRay;
                float d = Vector3.Dot(v - r.origin, toVictim) / Mathf.Max(0.05f, Vector3.Dot(r.direction, toVictim));
                Vector3 aim = r.GetPoint(Mathf.Clamp(d, 0.5f, 30));
                sight.transform.SetPositionAndRotation(aim - toVictim * 0.45f, Quaternion.LookRotation(toVictim) * Quaternion.Euler(90, 0, 0));
                sight.transform.localScale = Vector3.one * 0.26f;
                Rig.ShowLaser(hand, true, Mathf.Clamp(d, 0.5f, 30));

                recoil = Mathf.MoveTowards(recoil, 0, Time.deltaTime * 0.9f);
                Vector3 pivot = basePos + Vector3.up * (0.62f * 0.82f);
                Vector3 dir = (aim - pivot).normalized;
                Vector3 flat = new Vector3(dir.x, 0, dir.z).normalized;
                carriage.SetPositionAndRotation(basePos - flat * recoil * 0.6f, Quaternion.LookRotation(flat));
                barrel.SetPositionAndRotation(pivot - flat * recoil * 0.6f - dir * recoil * 0.4f, Quaternion.LookRotation(dir));

                if (hand.TriggerDown && Time.time > ready)
                {
                    Vector3 muzzle = pivot + dir * 0.74f;
                    Transform ball = Shapes.Solid(PrimitiveType.Sphere, stage, Vector3.zero, Vector3.one * 0.17f, GameAssets.I.Find("Props.Steel"));
                    ball.position = muzzle;
                    balls.Add(ball); speeds.Add(dir * 24);
                    Fx.Muzzle(muzzle, dir);
                    Sfx.Play("cannon", muzzle, 1);
                    hand.Buzz(1, 0.22f);
                    recoil = 0.5f; ready = Time.time + 0.9f;
                }
                for (int i = balls.Count - 1; i >= 0; i--)
                {
                    speeds[i] += Physics.gravity * 0.25f * Time.deltaTime;
                    Vector3 from = balls[i].position, to = from + speeds[i] * Time.deltaTime;
                    int steps = Mathf.Max(1, Mathf.CeilToInt((to - from).magnitude / 0.1f));
                    bool gone = (to - v).magnitude > 40;
                    for (int k = 1; k <= steps && !gone; k++)
                    {
                        Vector3 p = Vector3.Lerp(from, to, (float)k / steps);
                        if (Target.Touches(p, 0.09f))
                        {
                            Fx.Explosion(p, 0.7f); Sfx.Play("boom", p, 0.9f, 1.2f);
                            Target.Hit(p, 0.95f, speeds[i] * 0.34f, 3.5f);
                            speeds[i] *= 0.55f; to = p + speeds[i] * 0.02f;
                            break;
                        }
                        if (p.y < BoardView.Thickness && Mathf.Abs(p.x) < 5.2f && Mathf.Abs(p.z) < 5.2f)
                        {
                            Fx.Chips(p, Vector3.up, new Color(0.7f, 0.65f, 0.55f, 0.7f)); Sfx.Play("hit", p, 0.7f);
                            gone = true;
                        }
                    }
                    balls[i].position = to;
                    if (gone) { Destroy(balls[i].gameObject); balls.RemoveAt(i); speeds.RemoveAt(i); }
                }
                CheckSkip();
                yield return null;
            }
            Destroy(sight.gameObject);
        }

        // ---------------------------------------------------------------- bomb
        IEnumerator Bomb()
        {
            const float fuse = 3.2f, blast = 1.9f;
            while (!Target.Destroyed && !skip)
            {
                Hint(Rig.IsVr ? "Squeeze the grip to light it\n<size=70%>then throw!</size>" : "Hold the mouse button to light it\n<size=70%>then let go to throw</size>");
                Transform bomb = Place(GameAssets.I.bomb, stage, Vector3.zero, 1).transform;
                bool lit = false, thrown = false; float left = fuse, hiss = 0, air = 0;
                Vector3 vel = Vector3.zero;
                while (!skip)
                {
                    Vector3 tip = bomb.position + bomb.up * 0.22f + bomb.right * -0.1f;
                    if (!thrown)
                    {
                        Vector3 at = Rig.IsVr || Rig.Scripted ? hand.Grip.position + hand.Grip.forward * 0.06f : Rig.Head.transform.TransformPoint(0.22f, -0.2f, 0.6f);
                        bomb.SetPositionAndRotation(at, Quaternion.LookRotation(toVictim));
                        if (!lit && hand.GripDown) { lit = true; Sfx.Play("click", at, 0.7f); }
                        if (lit && hand.GripUp)
                        {
                            thrown = true;
                            vel = Rig.IsVr || Rig.Scripted ? hand.Velocity * 1.7f : hand.Aim.forward * 7.5f + Vector3.up * 1.6f;
                            if (vel.magnitude < 1.2f) vel = toVictim * 1.2f;
                            Sfx.Play("whoosh", at, 0.8f);
                        }
                    }
                    else
                    {
                        air += Time.deltaTime;
                        vel += Physics.gravity * Time.deltaTime; vel *= 1 - Worlds.Def.Drag * 0.35f * Time.deltaTime;
                        Vector3 p = bomb.position + vel * Time.deltaTime;
                        bool onBoard = Mathf.Abs(p.x) < 5.2f && Mathf.Abs(p.z) < 5.2f;
                        float ground = (onBoard ? BoardView.Thickness : 0) + 0.13f;
                        if (p.y < ground && p.y > ground - 0.6f)
                        {
                            p.y = ground;
                            if (vel.y < -1) Sfx.Play("tap", p, 0.8f, 0.6f);
                            vel = new Vector3(vel.x * 0.72f, -vel.y * 0.35f, vel.z * 0.72f);
                        }
                        bomb.position = p;
                        bomb.Rotate(Vector3.Cross(Vector3.up, vel) * (Time.deltaTime * 160), Space.World);
                        if (Target.Touches(p, 0.14f)) break;
                    }
                    if (lit)
                    {
                        left -= Time.deltaTime; hiss -= Time.deltaTime;
                        Fx.Trail(tip, 0.7f, thrown);
                        if (hiss <= 0) { Sfx.Play("fuse", tip, 0.5f); hiss = 0.9f; }
                        if (thrown && air > 0.5f && vel.magnitude < 0.5f) left = Mathf.Min(left, 0.45f); // no waiting once it has stopped rolling
                        if (left <= 0) break;
                    }
                    CheckSkip();
                    yield return null;
                }
                Vector3 c = bomb.position;
                Destroy(bomb.gameObject);
                if (skip) break;
                Fx.Explosion(c, 1.5f); Sfx.Play("boom", c);
                foreach (Hand h in Rig.Hands) h.Buzz(1, 0.35f);
                if (Target.Touches(c, blast)) Target.ShatterAll(c + Vector3.down * 0.2f, 8.5f);
                else { Hint("Missed! Here's another"); yield return new WaitForSeconds(1.2f); }
            }
        }

        // ---------------------------------------------------------------- grab and throw
        IEnumerator Throw()
        {
            Transform t = victim.transform;
            Vector3 home = t.position;
            float h = victim.Height;
            while (!Target.Destroyed && !skip)
            {
                Hint(Rig.IsVr ? "Point and squeeze the grip to seize it" : "Click and hold the piece to seize it");
                Hand by = null;
                while (by == null && !skip)
                {
                    Tremble(Time.time);
                    foreach (Hand x in Rig.Hands)
                    {
                        if (!x.Tracked) continue;
                        float d;
                        bool on = BoardView.HitsUpright(x.Aim.position, x.Aim.forward, t.position, 0.55f, h, out d);
                        Rig.ShowLaser(x, true, on ? d : 6);
                        if (on && x.GripDown) by = x;
                    }
                    CheckSkip();
                    yield return null;
                }
                if (skip) yield break;

                Hint(Rig.IsVr ? "Fling it!\n<size=70%>Or pull the trigger to launch it</size>" : "Flick and let go!\n<size=70%>Or press Space to launch it</size>");
                Sfx.Play("magic", t.position, 0.8f);
                float hold = Mathf.Clamp((t.position - by.Aim.position).magnitude, 1.4f, 2.6f);
                Vector3 vel = Vector3.zero; bool launch = false;
                while (by.GripHeld && !launch && !skip)
                {
                    Rig.ShowLaser(by, false, 0);
                    hold = Mathf.MoveTowards(hold, 1.9f, Time.deltaTime);
                    Vector3 goal = by.Aim.position + by.Aim.forward * hold - Vector3.up * (h * 0.45f);
                    goal.y = Mathf.Max(goal.y, BoardView.Thickness + 0.02f);
                    Vector3 next = Vector3.Lerp(t.position, goal, 1 - Mathf.Exp(-9 * Time.deltaTime));
                    if (Time.deltaTime > 0) vel = Vector3.Lerp(vel, (next - t.position) / Time.deltaTime, 1 - Mathf.Exp(-14 * Time.deltaTime));
                    t.position = next;
                    t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(-toVictim) * Quaternion.Euler(vel.z * 4 + Mathf.Sin(Time.time * 9) * 5, 0, -vel.x * 4 + Mathf.Sin(Time.time * 7) * 6), Time.deltaTime * 6);
                    if (Random.value < Time.deltaTime * 30) Fx.Sparkle(t.TransformPoint(0, h * 0.5f, 0), new Color(0.5f, 0.8f, 1), 0.45f, 1);
                    by.Buzz(0.12f, 0.02f);
                    launch = by.LaunchDown;
                    CheckSkip();
                    yield return null;
                }
                if (skip) yield break;

                Vector3 v = vel * 1.9f;
                if (!launch && v.magnitude < 3.2f)
                {
                    Hint("Too gentle. Give it a proper throw!");
                    Sfx.Play("deny", t.position, 0.6f);
                    for (float k = 0; k < 1; k += Time.deltaTime * 2.5f) { t.position = Vector3.Lerp(t.position, home, k); yield return null; }
                    t.position = home;
                    continue;
                }

                Rigidbody rb = victim.gameObject.AddComponent<Rigidbody>();
                Thrown = rb;
                rb.mass = 6; rb.linearDamping = Worlds.Def.Drag * 0.5f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var col = victim.gameObject.AddComponent<CapsuleCollider>();
                col.radius = 0.32f; col.height = h; col.center = new Vector3(0, h / 2, 0);
                var bump = victim.gameObject.AddComponent<BumpSensor>();
                rb.linearVelocity = launch ? Vector3.up * 11 + toVictim * 3.5f : Vector3.ClampMagnitude(v, 22);
                rb.angularVelocity = launch ? new Vector3(0, 9, 0) : Vector3.Cross(Vector3.up, v) * 0.5f;
                Sfx.Play(launch ? "rocket" : "whoosh", t.position, 1);
                by.Buzz(0.8f, 0.2f);
                float fly = 0, limit = launch ? 1.5f : 4.5f;
                while (fly < limit && !bump.Bumped && t.position.y > -45 && !skip)
                {
                    fly += Time.deltaTime;
                    if (launch) { rb.AddForce(Vector3.up * 13 - Physics.gravity, ForceMode.Acceleration); Fx.Trail(t.position, 2.4f, true); }
                    CheckSkip();
                    yield return null;
                }
                Vector3 c = Target.Centre, keep = rb.linearVelocity;
                if (launch) { Fx.Explosion(c, 2); Fx.Confetti(c, 2); Fx.Confetti(c + Vector3.up, 2.5f); } else Fx.Explosion(c, 0.5f);
                Sfx.Play("boom", launch ? Vector3.Lerp(Rig.Head.transform.position, c, 0.4f) : c);
                Target.Hit(bump.Bumped ? bump.Point : c, 100, bump.Bumped ? bump.Speed * 0.35f : keep * 0.6f, launch ? 9 : 4.5f);
                Destroy(col); rb.isKinematic = true;
            }
        }
    }

    /// <summary>Reports the first solid bump a thrown piece takes.</summary>
    public sealed class BumpSensor : MonoBehaviour
    {
        public bool Bumped { get; private set; }
        public Vector3 Point { get; private set; }
        public Vector3 Speed { get; private set; }
        float born;
        void Awake() { born = Time.time; }
        void OnCollisionEnter(Collision c)
        {
            if (Bumped || (Time.time - born < 0.12f && c.relativeVelocity.magnitude < 3)) return;
            Bumped = true; Point = c.GetContact(0).point; Speed = -Vector3.Reflect(-c.relativeVelocity, c.GetContact(0).normal);
            if (Vector3.Dot(Speed, c.GetContact(0).normal) < 0) Speed = Vector3.Reflect(Speed, c.GetContact(0).normal);
        }
    }
}
