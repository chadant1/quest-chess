using System.Collections;
using System.Collections.Generic;
using QuestChess.Core;
using UnityEngine;

namespace QuestChess
{
    public sealed class PieceView : MonoBehaviour
    {
        public int Kind;
        public bool White;
        public int Square;
        public static readonly float[] Heights = { 0, 1.12f, 1.31f, 1.60f, 1.34f, 1.82f, 2.02f };
        public float Height { get { return Heights[Kind]; } }
        public string Set { get { return White ? "White" : "Black"; } }
        public static readonly string[] Names = { "", "Pawn", "Knight", "Bishop", "Rook", "Queen", "King" };
    }

    /// <summary>
    /// The board and its pieces. One square is one local unit, so scale 1 is life-size and TableScale is table-top.
    /// a1 sits at local (-3.5, 0, -3.5) and white plays towards +Z.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        public const float TableScale = 0.075f, Thickness = 0.95f;

        public readonly PieceView[] At = new PieceView[64];
        Transform highlights, pedestal;
        readonly List<MeshRenderer> marks = new List<MeshRenderer>();
        int marksUsed;
        Material mMove, mCapture, mSelect, mLast, mCheck, mHover, mHalo;
        public float TableHeight = 0.76f;

        public static Vector3 SquarePos(int s) { return new Vector3((s & 7) - 3.5f, 0, (s >> 3) - 3.5f); }

        public void Build()
        {
            GameObject b = GameAssets.I.Spawn(GameAssets.I.board, "Board", transform);
            b.transform.localRotation = Quaternion.Euler(0, 180, 0) * b.transform.localRotation;
            pedestal = GameAssets.I.Spawn(GameAssets.I.pedestal, "Board", null).transform;
            highlights = new GameObject("Highlights").transform;
            highlights.SetParent(transform, false);
            mMove = Tint(0.25f, 0.95f, 0.45f, 0.8f); mCapture = Tint(1f, 0.16f, 0.1f, 0.95f); mSelect = Tint(1f, 0.8f, 0.25f, 0.95f);
            mLast = Tint(0.3f, 0.6f, 1f, 0.5f); mCheck = Tint(1f, 0.05f, 0.05f, 1f); mHover = Tint(1f, 1f, 1f, 0.55f); mHalo = Tint(1f, 0.85f, 0.35f, 1f);
            SetTable();
        }

        static Material Tint(float r, float g, float b, float a) { return new Material(GameAssets.I.glowAlpha) { color = new Color(r, g, b, a) }; }

        public void SetTable()
        {
            transform.localScale = Vector3.one * TableScale;
            transform.position = new Vector3(0, TableHeight, 0);
            pedestal.gameObject.SetActive(true);
            float under = TableHeight - Thickness * TableScale;
            pedestal.localScale = new Vector3(1, under / 0.70f, 1);
        }

        public void SetLifeSize()
        {
            transform.localScale = Vector3.one;
            transform.position = new Vector3(0, Thickness, 0);
            pedestal.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- pieces
        public PieceView Spawn(int square, int piece)
        {
            int kind = Piece.Kind(piece);
            var v = GameAssets.I.Spawn(GameAssets.I.pieces[kind - 1], piece > 0 ? "White" : "Black", transform).AddComponent<PieceView>();
            v.Kind = kind; v.White = piece > 0; v.Square = square;
            Settle(v, square);
            At[square] = v;
            return v;
        }

        public void Settle(PieceView v, int square)
        {
            v.Square = square;
            v.transform.localPosition = SquarePos(square);
            v.transform.localRotation = Facing(v.White);
            v.transform.localScale = Vector3.one;
        }

        static Quaternion Facing(bool white) { return Quaternion.Euler(0, white ? 0 : 180, 0); }

        public void Sync(Board b)
        {
            for (int s = 0; s < 64; s++)
            {
                if (At[s]) Destroy(At[s].gameObject);
                At[s] = null;
                if (b.Sq[s] != 0) Spawn(s, b.Sq[s]);
            }
        }

        /// <summary>True when the pieces on show are exactly those in the position.</summary>
        public bool Matches(Board b)
        {
            for (int s = 0; s < 64; s++)
            {
                PieceView v = At[s];
                if ((v ? (v.White ? v.Kind : -v.Kind) : 0) != b.Sq[s]) return false;
                if (v && (v.Square != s || (v.transform.localPosition - SquarePos(s)).sqrMagnitude > 1e-3f || !v.gameObject.activeSelf)) return false;
            }
            return true;
        }

        public IEnumerator Hop(PieceView v, int to, float time)
        {
            Vector3 a = v.transform.localPosition, b = SquarePos(to);
            Quaternion q = v.transform.localRotation;
            float h = v.Kind == Piece.Knight ? 1.9f : 0.45f + 0.08f * (b - a).magnitude;
            for (float t = 0; t < 1; t += Time.deltaTime / time)
            {
                float k = t * t * (3 - 2 * t);
                v.transform.localPosition = Vector3.Lerp(a, b, k) + Vector3.up * (h * 4 * t * (1 - t));
                v.transform.localRotation = Quaternion.Slerp(q, Facing(v.White), k * 2);
                yield return null;
            }
            At[to] = v;
            Settle(v, to);
            Sfx.Play("tap", v.transform.position, 0.7f, 1.15f - v.Kind * 0.05f);
        }

        // ---------------------------------------------------------------- picking
        /// <summary>
        /// First piece the ray passes through, or else the square it lands on. -1 when it misses the board.
        /// A square that is `useful` is chosen over one in front of it that is not, so a piece can be picked past one that cannot move.
        /// </summary>
        public int Pick(Ray world, out Vector3 localHit, System.Func<int, bool> useful = null)
        {
            Vector3 o = transform.InverseTransformPoint(world.origin), d = transform.InverseTransformDirection(world.direction).normalized;
            int best = -1, first = -1; float bestT = float.MaxValue, firstT = float.MaxValue;
            localHit = Vector3.zero;
            for (int s = 0; s < 64; s++)
            {
                if (!At[s] || !At[s].gameObject.activeSelf) continue;
                float t;
                // A wide base with a slimmer body on it, so a tall piece does not steal clicks meant for the one behind.
                float hit = float.MaxValue;
                if (HitsUpright(o, d, SquarePos(s), 0.36f, At[s].Height * 0.3f, out t)) hit = t;
                if (HitsUpright(o, d, SquarePos(s), 0.20f, At[s].Height, out t) && t < hit) hit = t;
                if (hit < firstT) { first = s; firstT = hit; }
                if (hit < bestT && useful != null && useful(s)) { best = s; bestT = hit; }
            }
            if (d.y < -1e-4f)
            {
                float t = -o.y / d.y;
                Vector3 p = o + d * t;
                int s = SquareAt(p);
                if (t > 0 && s >= 0)
                {
                    if (t < firstT) { first = s; firstT = t; }
                    if (t < bestT && useful != null && useful(s)) { best = s; bestT = t; }
                }
            }
            if (best < 0) { best = first; bestT = firstT; }
            if (best >= 0) localHit = o + d * bestT;
            return best;
        }

        /// <summary>Ray against an upright cylinder standing at `foot`.</summary>
        public static bool HitsUpright(Vector3 o, Vector3 d, Vector3 foot, float r, float height, out float t)
        {
            t = 0;
            float ox = o.x - foot.x, oz = o.z - foot.z;
            float a = d.x * d.x + d.z * d.z, b = ox * d.x + oz * d.z, c = ox * ox + oz * oz - r * r;
            if (a < 1e-6f) return false;
            float disc = b * b - a * c;
            if (disc < 0) return false;
            t = (-b - Mathf.Sqrt(disc)) / a;
            float y = o.y + d.y * t - foot.y;
            if (y > height && d.y < 0) { t = (foot.y + height - o.y) / d.y; float x = ox + d.x * t, z = oz + d.z * t; return t > 0 && x * x + z * z < r * r; }
            return t > 0 && y >= 0 && y <= height;
        }

        public static int SquareAt(Vector3 local)
        {
            int f = Mathf.FloorToInt(local.x + 4), r = Mathf.FloorToInt(local.z + 4);
            return f < 0 || f > 7 || r < 0 || r > 7 ? -1 : r * 8 + f;
        }

        /// <summary>Piece whose body is closest to a hand, within `reach` metres.</summary>
        public PieceView Nearest(Vector3 world, float reach, bool white)
        {
            PieceView best = null; float bestD = reach;
            foreach (PieceView v in At)
            {
                if (!v || v.White != white) continue;
                Vector3 l = transform.InverseTransformPoint(world) - v.transform.localPosition;
                l.y -= Mathf.Clamp(l.y, 0, v.Height);
                float d = Mathf.Max(0, l.magnitude - 0.2f) * transform.lossyScale.x;
                if (d < bestD) { bestD = d; best = v; }
            }
            return best;
        }

        // ---------------------------------------------------------------- highlights
        void Mark(int square, Material m, bool filled, float height = 0, float size = 0.88f)
        {
            if (marksUsed == marks.Count) marks.Add(Shapes.Flat("Mark", highlights, Shapes.Ring(), m));
            MeshRenderer r = marks[marksUsed++];
            r.gameObject.SetActive(true);
            r.sharedMaterial = m;
            r.GetComponent<MeshFilter>().sharedMesh = filled ? Shapes.Quad() : Shapes.Ring();
            r.transform.localPosition = SquarePos(square) + Vector3.up * (height + (filled ? 0.016f : 0.022f));
            r.transform.localRotation = filled ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            r.transform.localScale = Vector3.one * (filled ? 0.93f : size);
        }

        public void ClearMarks()
        {
            foreach (MeshRenderer r in marks) r.gameObject.SetActive(false);
            marksUsed = 0;
        }

        public void ShowMarks(ChessGame game, int selected, int hover)
        {
            ClearMarks();
            if (game.Moves.Count > 0)
            {
                Move last = game.Moves[game.Moves.Count - 1];
                Mark(last.From, mLast, true); Mark(last.To, mLast, true);
            }
            if (game.InCheck) Mark(game.Board.WhiteToMove ? game.Board.WhiteKing : game.Board.BlackKing, mCheck, true);
            if (selected >= 0)
            {
                Mark(selected, mSelect, true);
                int prev = -1;
                foreach (Move m in game.LegalMovesFrom(selected))
                {
                    if (m.To == prev) continue; // the four promotions share a square
                    prev = m.To;
                    Mark(m.To, m.IsCapture ? mCapture : mMove, false);
                }
            }
            if (hover < 0) return;
            Mark(hover, mHover, false);
            if (At[hover]) Mark(hover, mHalo, false, At[hover].Height + 0.2f, 0.55f); // seen even when another piece hides the square
        }
    }
}
