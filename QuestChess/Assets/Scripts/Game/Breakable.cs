using System.Collections.Generic;
using UnityEngine;

namespace QuestChess
{
    /// <summary>A life-size piece that breaks chunk by chunk. Chunks that lose their support fall too.</summary>
    public sealed class Breakable : MonoBehaviour
    {
        public const int ShardLayer = 8, ProjectileLayer = 9;
        public const float Radius = 0.40f;

        sealed class Chunk { public Transform T; public Bounds B; public bool Loose, Grounded; public readonly List<int> Near = new List<int>(); }

        readonly List<Chunk> chunks = new List<Chunk>();
        readonly List<Rigidbody> debris = new List<Rigidbody>();
        PieceView piece;
        GameObject whole;
        Transform shardRoot, debrisRoot;
        Color stone;
        float drag;

        public int Total { get { return chunks.Count; } }
        public int Left { get; private set; }
        public bool Destroyed { get { return Left == 0; } }
        public float Height { get { return piece.Height; } }
        public Vector3 Centre { get { return transform.TransformPoint(0, Height * 0.5f, 0); } }

        /// <summary>Attach to a piece standing on the life-size board.</summary>
        public static Breakable Prepare(PieceView v, Transform debrisRoot, float drag)
        {
            var b = v.gameObject.AddComponent<Breakable>();
            b.piece = v; b.debrisRoot = debrisRoot; b.drag = drag;
            b.stone = v.White ? new Color(0.93f, 0.88f, 0.76f, 0.75f) : new Color(0.16f, 0.13f, 0.15f, 0.75f);
            b.whole = new GameObject("Whole");
            b.whole.transform.SetParent(v.transform, false);
            for (int i = v.transform.childCount - 1; i >= 0; i--)
                if (v.transform.GetChild(i) != b.whole.transform) v.transform.GetChild(i).SetParent(b.whole.transform, true);
            LODGroup lod = v.GetComponent<LODGroup>();
            if (lod) lod.ForceLOD(0);

            b.shardRoot = GameAssets.I.Spawn(GameAssets.I.shards[v.Kind - 1], v.Set, v.transform).transform;
            foreach (MeshRenderer r in b.shardRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                Bounds local = r.GetComponent<MeshFilter>().sharedMesh.bounds;
                var c = new Chunk { T = r.transform };
                // Bounds of the chunk in the piece's own space.
                Matrix4x4 m = v.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                c.B = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
                for (int k = 0; k < 8; k++)
                    c.B.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k >> 2 & 1) * 2 - 1))));
                c.Grounded = c.B.min.y < 0.08f;
                b.chunks.Add(c);
            }
            for (int i = 0; i < b.chunks.Count; i++)
                for (int j = i + 1; j < b.chunks.Count; j++)
                {
                    Bounds e = b.chunks[i].B; e.Expand(-0.03f);
                    if (!e.Intersects(b.chunks[j].B)) continue;
                    b.chunks[i].Near.Add(j); b.chunks[j].Near.Add(i);
                }
            b.shardRoot.gameObject.SetActive(false);
            b.Left = b.chunks.Count;
            Physics.IgnoreLayerCollision(ShardLayer, ShardLayer, true);
            return b;
        }

        /// <summary>Is a point within `extra` metres of the piece's body?</summary>
        public bool Touches(Vector3 world, float extra)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            if (whole.activeSelf) return l.y > -extra && l.y < Height + extra && l.x * l.x + l.z * l.z < (Radius + extra) * (Radius + extra);
            foreach (Chunk c in chunks) if (!c.Loose && c.B.SqrDistance(l) < extra * extra) return true;
            return false;
        }

        /// <summary>Break off chunks around a point. Returns how many came loose.</summary>
        public int Hit(Vector3 world, float radius, Vector3 push, float burst)
        {
            if (Destroyed) return 0;
            whole.SetActive(false);
            shardRoot.gameObject.SetActive(true);
            Vector3 l = transform.InverseTransformPoint(world);
            int before = Left, nearest = -1; float nd = float.MaxValue;
            for (int i = 0; i < chunks.Count; i++)
            {
                if (chunks[i].Loose) continue;
                float d = (chunks[i].B.ClosestPoint(l) - l).magnitude;
                if (d < nd) { nd = d; nearest = i; }
                if ((chunks[i].B.center - l).magnitude < radius) Release(chunks[i], world, push, burst);
            }
            if (Left == before && nearest >= 0) Release(chunks[nearest], world, push, burst);

            // Anything no longer connected to the ground comes down with it.
            var held = new HashSet<int>(); var open = new Stack<int>();
            for (int i = 0; i < chunks.Count; i++) if (!chunks[i].Loose && chunks[i].Grounded && held.Add(i)) open.Push(i);
            while (open.Count > 0) foreach (int j in chunks[open.Pop()].Near) if (!chunks[j].Loose && held.Add(j)) open.Push(j);
            for (int i = 0; i < chunks.Count; i++) if (!chunks[i].Loose && !held.Contains(i)) Release(chunks[i], world, push * 0.35f, burst * 0.2f);
            if (Left <= Total * 0.4f) for (int i = 0; i < chunks.Count; i++) if (!chunks[i].Loose) Release(chunks[i], world, push * 0.5f, burst * 0.6f);

            Fx.Chips(world, push.normalized, stone);
            Sfx.Play("crumble", world, 0.8f);
            return before - Left;
        }

        public void ShatterAll(Vector3 from, float burst) { Hit(from, 100, Vector3.zero, burst); }

        void Release(Chunk c, Vector3 from, Vector3 push, float burst)
        {
            c.Loose = true; Left--;
            c.T.SetParent(debrisRoot, true);
            c.T.gameObject.layer = ShardLayer;
            var box = c.T.gameObject.AddComponent<BoxCollider>();
            box.size *= 0.7f;
            var rb = c.T.gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(c.B.size.x * c.B.size.y * c.B.size.z * 60, 0.3f, 8);
            rb.linearDamping = drag; rb.angularDamping = 0.2f + drag;
            Vector3 away = (c.T.position - from).normalized + Vector3.up * 0.35f;
            rb.linearVelocity = push * Random.Range(0.5f, 1.05f) + away * burst * Random.Range(0.55f, 1.15f);
            rb.angularVelocity = Random.insideUnitSphere * (2 + burst * 1.6f);
            debris.Add(rb);
        }

        /// <summary>How far the loose chunks have travelled on average, in metres. Used by the automated tests.</summary>
        public float DebrisSpread()
        {
            float s = 0;
            foreach (Rigidbody r in debris) if (r) s += (r.position - transform.position).magnitude;
            return debris.Count == 0 ? 0 : s / debris.Count;
        }

        // ---------------------------------------------------------------- table-top version
        /// <summary>Bursts a piece on the table without physics. Used when the computer captures.</summary>
        public static void BurstOnTable(PieceView v, Transform board)
        {
            var root = new GameObject("Burst").AddComponent<TableBurst>();
            root.transform.SetParent(board, false);
            root.transform.localPosition = v.transform.localPosition;
            root.transform.localRotation = v.transform.localRotation;
            GameAssets.I.Spawn(GameAssets.I.shards[v.Kind - 1], v.Set, root.transform);
            root.Begin(v.Height);
            Fx.Explosion(v.transform.TransformPoint(0, 0.5f, 0), 0.10f);
        }
    }

    public sealed class TableBurst : MonoBehaviour
    {
        readonly List<Transform> parts = new List<Transform>();
        readonly List<Vector3> speed = new List<Vector3>(), spin = new List<Vector3>();
        float age;

        public void Begin(float height)
        {
            foreach (MeshRenderer r in GetComponentsInChildren<MeshRenderer>())
            {
                parts.Add(r.transform);
                Vector3 d = transform.InverseTransformPoint(r.transform.position) - new Vector3(0, height * 0.35f, 0);
                speed.Add(d.normalized * Random.Range(2.5f, 5.5f) + Vector3.up * Random.Range(2f, 5f));
                spin.Add(Random.insideUnitSphere * 540);
            }
        }

        void Update()
        {
            age += Time.deltaTime;
            for (int i = 0; i < parts.Count; i++)
            {
                speed[i] += Vector3.down * 12 * Time.deltaTime;
                Vector3 p = transform.InverseTransformPoint(parts[i].position) + speed[i] * Time.deltaTime;
                if (p.y < 0.08f && speed[i].y < 0) { p.y = 0.08f; speed[i] = new Vector3(speed[i].x * 0.55f, -speed[i].y * 0.3f, speed[i].z * 0.55f); spin[i] *= 0.4f; }
                parts[i].position = transform.TransformPoint(p);
                parts[i].Rotate(spin[i] * Time.deltaTime, Space.World);
                if (age > 1.1f) parts[i].localScale *= Mathf.Max(0, 1 - Time.deltaTime * 4.5f);
            }
            if (age > 1.9f) Destroy(gameObject);
        }
    }
}
