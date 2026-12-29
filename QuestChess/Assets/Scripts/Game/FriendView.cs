using System.Globalization;
using System.Text;
using UnityEngine;

namespace QuestChess
{
    /// <summary>The other player, seen as a floating knight's helmet and gauntlets, and the piece they are carrying.</summary>
    public sealed class FriendView : MonoBehaviour
    {
        /// <summary>The friend is away smashing a piece.</summary>
        public bool Fighting { get; private set; }
        /// <summary>Square of the piece in the friend's hand, or -1, and where it is above the board.</summary>
        public int Held { get; private set; }
        public Vector3 HeldAt { get; private set; }
        public Transform Head { get; private set; }

        readonly Transform[] part = new Transform[3];
        readonly Vector3[] goal = new Vector3[3];
        readonly Quaternion[] turn = { Quaternion.identity, Quaternion.identity, Quaternion.identity };
        readonly bool[] on = new bool[3];
        bool fresh;

        public void Build()
        {
            Held = -1;
            Head = part[0] = Helmet();
            for (int i = 1; i < 3; i++)
            {
                part[i] = new GameObject(i == 1 ? "Friend left" : "Friend right").transform;
                part[i].SetParent(transform, false);
                PlayerRig.Gauntlet(part[i], i == 1, new System.Collections.Generic.List<Transform>());
            }
            Forget();
        }

        Transform Helmet()
        {
            Material steel = GameAssets.I.Find("Props.Steel"), gold = GameAssets.I.Find("Props.Trim"), gem = GameAssets.I.Find("Props.Gem"), dark = GameAssets.I.Find("Props.Leather"), plume = GameAssets.I.Find("Black.Gem");
            var t = new GameObject("Friend head").transform;
            t.SetParent(transform, false);
            // The player's eyes are at the origin, looking along +Z.
            Shapes.Solid(PrimitiveType.Sphere, t, new Vector3(0, 0.03f, -0.07f), new Vector3(0.22f, 0.27f, 0.27f), steel);
            Shapes.Solid(PrimitiveType.Cylinder, t, new Vector3(0, -0.08f, -0.065f), new Vector3(0.205f, 0.07f, 0.235f), steel);
            Shapes.Solid(PrimitiveType.Cylinder, t, new Vector3(0, -0.15f, -0.065f), new Vector3(0.225f, 0.010f, 0.255f), gold);
            Shapes.Solid(PrimitiveType.Cylinder, t, new Vector3(0, 0.045f, -0.068f), new Vector3(0.232f, 0.008f, 0.282f), gold);
            Shapes.Solid(PrimitiveType.Cube, t, new Vector3(0, 0, 0.040f), new Vector3(0.150f, 0.034f, 0.040f), dark);
            for (int s = -1; s <= 1; s += 2) Shapes.Solid(PrimitiveType.Sphere, t, new Vector3(0.036f * s, 0, 0.058f), new Vector3(0.026f, 0.018f, 0.014f), gem);
            Shapes.Solid(PrimitiveType.Cube, t, new Vector3(0, -0.045f, 0.058f), new Vector3(0.014f, 0.11f, 0.016f), gold);
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 5f - 0.25f) * Mathf.PI * 0.75f;
                Shapes.Solid(PrimitiveType.Sphere, t, new Vector3(0, 0.03f + 0.158f * Mathf.Cos(a), -0.07f - 0.158f * Mathf.Sin(a)), new Vector3(0.034f, 0.085f, 0.085f), plume);
            }
            return t;
        }

        public void Forget() { fresh = false; Fighting = false; Held = -1; for (int i = 0; i < 3; i++) { on[i] = false; if (part[i]) part[i].gameObject.SetActive(false); } }

        // ---------------------------------------------------------------- what is sent
        static void Put(StringBuilder b, float f) { b.Append(' ').Append(f.ToString("0.###", CultureInfo.InvariantCulture)); }

        /// <summary>Heights are sent relative to the board, because each player sets their own table height.</summary>
        public static string Describe(PlayerRig rig, float table, bool fighting, int held, Vector3 heldAt)
        {
            var b = new StringBuilder(fighting ? "1" : "0");
            var parts = new[] { rig.Head.transform, rig.LeftHand.Grip, rig.RightHand.Grip };
            bool hands = rig.IsVr || rig.Scripted; // with a mouse there are no hands to show
            var shown = new[] { true, hands && rig.LeftHand.Tracked, hands && rig.RightHand.Tracked };
            for (int i = 0; i < 3; i++)
            {
                b.Append(shown[i] ? " 1" : " 0");
                Vector3 p = parts[i].position; Quaternion q = parts[i].rotation;
                Put(b, p.x); Put(b, p.y - table); Put(b, p.z); Put(b, q.x); Put(b, q.y); Put(b, q.z); Put(b, q.w);
            }
            b.Append(' ').Append(held); Put(b, heldAt.x); Put(b, heldAt.y); Put(b, heldAt.z);
            return b.ToString();
        }

        /// <summary>Takes in a line made by Describe. Anything malformed is ignored.</summary>
        public void Take(string line, float table)
        {
            string[] a = line.Split(' ');
            if (a.Length != 29) return;
            var f = new float[29];
            for (int i = 0; i < 29; i++)
                if (!float.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]) || float.IsNaN(f[i]) || Mathf.Abs(f[i]) > 200) return;
            Fighting = f[0] == 1;
            for (int i = 0; i < 3; i++)
            {
                int k = 1 + i * 8;
                var q = new Quaternion(f[k + 4], f[k + 5], f[k + 6], f[k + 7]);
                on[i] = f[k] == 1 && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.5f;
                if (!on[i]) continue;
                goal[i] = new Vector3(f[k + 1], f[k + 2] + table, f[k + 3]); turn[i] = q.normalized;
            }
            Held = f[25] >= 0 && f[25] < 64 ? (int)f[25] : -1;
            HeldAt = new Vector3(Mathf.Clamp(f[26], -12, 12), Mathf.Clamp(f[27], -5, 20), Mathf.Clamp(f[28], -12, 12));
            if (!fresh) { fresh = true; for (int i = 0; i < 3; i++) part[i].SetPositionAndRotation(goal[i], turn[i]); }
        }

        /// <summary>`visible` is false while the board is life-size or the friend is away.</summary>
        public void Tick(bool visible)
        {
            float k = 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime);
            for (int i = 0; i < 3; i++)
            {
                bool show = visible && fresh && on[i] && !Fighting;
                if (part[i].gameObject.activeSelf != show) { part[i].gameObject.SetActive(show); part[i].SetPositionAndRotation(goal[i], turn[i]); }
                if (show) part[i].SetPositionAndRotation(Vector3.Lerp(part[i].position, goal[i], k), Quaternion.Slerp(part[i].rotation, turn[i], k));
            }
        }
    }
}
