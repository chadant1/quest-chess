using System;
using UnityEngine;

namespace QuestChess
{
    /// <summary>Moves the player: seats around and above the table, and free walking through the world.</summary>
    public sealed class Explorer
    {
        const float SeatBack = 0.66f, StepAngle = 45, TableEdge = 0.5f;

        readonly PlayerRig rig; readonly BoardView board; readonly WorldManager worlds; readonly Battle battle;
        /// <summary>Everything the player reads or presses at the table hangs from this, so it follows them round.</summary>
        readonly Transform seat;
        float home, angle, goal;

        /// <summary>Looking straight down on the board.</summary>
        public bool Above { get; private set; }
        /// <summary>How far down the mouse preview should look. A headset ignores it.</summary>
        public Func<float> Tilt;

        public Explorer(PlayerRig rig, BoardView board, WorldManager worlds, Battle battle, Transform seat)
        {
            this.rig = rig; this.board = board; this.worlds = worlds; this.battle = battle; this.seat = seat;
        }

        Vector3 Feet { get { Vector3 p = rig.Head.transform.position; p.y = 0; return p; } }
        public bool AtTable { get { return Feet.magnitude < 1.3f; } }
        public bool Gliding { get { return angle != goal; } }

        // ---------------------------------------------------------------- at the table
        /// <summary>Chooses the player's own side of the board, as a turn about the vertical.</summary>
        public void SetHome(float yaw) { home = yaw; Settle(); }

        void Settle() { angle = goal = home; Above = false; seat.rotation = Quaternion.Euler(0, angle, 0); }

        /// <summary>Back to the player's own chair.</summary>
        public void Sit() { Settle(); Place(); }

        /// <summary>To the table, at whichever side was last chosen.</summary>
        public void Place() { Stand(); rig.SetPitch(Tilt()); }

        void Stand()
        {
            Vector3 dir = seat.forward;
            float back = SeatBack, lift = 0;
            if (Above)
            {
                back = rig.IsVr ? 0.34f : 0.24f;
                lift = Mathf.Max(0, board.TableHeight + (rig.IsVr ? 1.05f : 0.90f) - rig.Head.transform.localPosition.y);
            }
            rig.PlaceAt(-dir * back + Vector3.up * lift, dir);
        }

        /// <summary>One place round the table: +1 to the player's left, -1 to their right.</summary>
        public void Step(int way)
        {
            goal += way * StepAngle;
            if (rig.IsVr) { angle = goal; seat.rotation = Quaternion.Euler(0, angle, 0); } // gliding would make a headset wearer queasy
            Place();
        }

        public void ToggleAbove() { Above = !Above; Place(); }

        /// <summary>Makes sure a panel that has just opened can be seen.</summary>
        public void FacePanels(bool evenFromAfar)
        {
            if (AtTable ? rig.IsVr && !Above : !evenFromAfar) return;
            Above = false; Place();
        }

        bool FacingTable()
        {
            Vector3 f = rig.Head.transform.forward; f.y = 0;
            return Vector3.Dot(f.normalized, -Feet.normalized) > 0.4f;
        }

        // ---------------------------------------------------------------- every frame
        public void Tick(bool fighting, bool menu)
        {
            int turn = rig.TurnStep, side = rig.SideStep; bool up = rig.AboveDown;
            rig.TurnStep = rig.SideStep = 0; rig.AboveDown = false;
            bool table = !fighting && !menu;
            if (turn != 0) { if (table && AtTable && FacingTable()) Step(-turn); else rig.Turn(turn * 30); }
            if (side != 0 && table) Step(side);
            if (up && table) ToggleAbove();
            if (Gliding && !fighting)
            {
                angle = Mathf.MoveTowards(angle, goal, 200 * Time.unscaledDeltaTime);
                seat.rotation = Quaternion.Euler(0, angle, 0);
                Stand();
            }
            Walk(fighting);
        }

        void Walk(bool fighting)
        {
            Vector2 w = Vector2.ClampMagnitude(rig.WalkInput, 1);
            bool moving = w.magnitude > 0.05f;
            rig.Comfort(moving);
            if (!moving) return;
            angle = goal; // walking off ends a glide
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f), speed = rig.Hurry ? 4.5f : 2;
            Vector3 f = rig.Head.transform.forward; f.y = 0;
            if (f.sqrMagnitude < 1e-4f) f = rig.Head.transform.up;
            f.y = 0; f.Normalize();
            Vector3 step = (f * w.y + new Vector3(f.z, 0, -f.x) * w.x) * (speed * dt), from = Feet;

            // Slide along whatever is in the way.
            if (!CanStand(from + step, from, fighting))
            {
                Vector3 a = new Vector3(step.x, 0, 0), b = new Vector3(0, 0, step.z);
                if (Mathf.Abs(step.x) < Mathf.Abs(step.z)) { Vector3 t = a; a = b; b = t; }
                step = CanStand(from + a, from, fighting) ? a : CanStand(from + b, from, fighting) ? b : Vector3.zero;
            }
            Vector3 p = rig.transform.position + step;
            float ground = Ground(from + step, fighting);
            p.y = Mathf.Lerp(p.y, ground, 1 - Mathf.Exp(-10 * dt));
            rig.transform.position = p;
            if (Above && step != Vector3.zero) Above = false;
        }

        float Ground(Vector3 p, bool fighting) { return fighting ? BoardView.Thickness : worlds.Walk.Height(p); }

        /// <summary>Anything solid can always be walked out of, only not further into.</summary>
        bool CanStand(Vector3 p, Vector3 from, bool fighting)
        {
            if (!fighting) return Outside(p, from, Vector3.zero, TableEdge) && (worlds.Walk.Walkable(p) || (!worlds.Walk.Walkable(from) && p.sqrMagnitude < from.sqrMagnitude));
            float now = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)), was = Mathf.Max(Mathf.Abs(from.x), Mathf.Abs(from.z));
            if (now > 4.9f && now > was) return false;
            if (battle.Target && !battle.Target.Destroyed && !Outside(p, from, battle.Target.transform.position, 0.7f)) return false;
            foreach (PieceView v in board.At)
                if (v && v.gameObject.activeSelf && !Outside(p, from, v.transform.position, 0.5f)) return false;
            return true;
        }

        static bool Outside(Vector3 p, Vector3 from, Vector3 middle, float radius)
        {
            middle.y = p.y = from.y = 0;
            float d = (p - middle).magnitude;
            return d >= radius || d > (from - middle).magnitude;
        }
    }
}
