using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace QuestChess.EditorTools
{
    /// <summary>Works out from the scenery where a player can walk: on the ground, not up cliffs, in deep water or through solid things.</summary>
    static class WalkBaker
    {
        const string Folder = "Assets/Settings/Walk";
        const int N = WalkMap.N;
        const float Cell = WalkMap.Cell, Half = WalkMap.Half, None = -999;
        const float StepOver = 0.35f, HeadRoom = 1.85f, Steepest = 0.85f, Wade = 0.6f;
        /// <summary>Things a player can brush through or that are not in the way.</summary>
        static readonly HashSet<string> Soft = new HashSet<string> { "Leaves", "Kelp", "Cloth", "Ring", "Planet" };

        struct Tri { public Vector3 A, B, C; }

        public static TextAsset Bake(string id, GameObject far, GameObject near)
        {
            var ground = Filled(); var liquid = Filled(); var solid = new List<Tri>();
            Read(far, (slot, t) => { if (slot == "Ground") Drape(t, ground); else if (slot == "Water" || slot == "Lava") Drape(t, liquid); else if (!Soft.Contains(slot)) solid.Add(t); });
            Read(near, (slot, t) => { if (slot != "Ground" && slot != "Water" && slot != "Lava" && !Soft.Contains(slot)) solid.Add(t); });

            var blocked = new bool[N * N];
            foreach (Tri t in solid) Stamp(t, ground, blocked);
            var open = new bool[N * N];
            for (int z = 1; z < N - 1; z++)
                for (int x = 1; x < N - 1; x++)
                {
                    int i = z * N + x;
                    if (blocked[i] || blocked[i - 1] || blocked[i + 1] || blocked[i - N] || blocked[i + N]) continue; // room for the player's body
                    if (ground[i] == None || ground[i - 1] == None || ground[i + 1] == None || ground[i - N] == None || ground[i + N] == None) continue;
                    float sx = (ground[i + 1] - ground[i - 1]) / (2 * Cell), sz = (ground[i + N] - ground[i - N]) / (2 * Cell);
                    if (sx * sx + sz * sz > Steepest * Steepest) continue;
                    if (liquid[i] != None && liquid[i] - ground[i] > (id == "Volcano" ? -1.2f : Wade)) continue; // nobody paddles in lava
                    open[i] = true;
                }

            // Keep only what can be reached on foot from the table.
            var reach = new bool[N * N]; var queue = new Queue<int>();
            foreach (Vector2 s in new[] { new Vector2(0, -0.7f), new Vector2(0, 0.7f), new Vector2(-0.7f, 0), new Vector2(0.7f, 0) })
            {
                int i = Mathf.FloorToInt((s.y + Half) / Cell) * N + Mathf.FloorToInt((s.x + Half) / Cell);
                if (open[i] && !reach[i]) { reach[i] = true; queue.Enqueue(i); }
            }
            int count = 0; float furthest = 0;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(); count++;
                furthest = Mathf.Max(furthest, new Vector2((i % N + 0.5f) * Cell - Half, (i / N + 0.5f) * Cell - Half).magnitude);
                foreach (int j in new[] { i - 1, i + 1, i - N, i + N })
                    if (j >= 0 && j < N * N && open[j] && !reach[j]) { reach[j] = true; queue.Enqueue(j); }
            }
            Debug.Log("QUESTCHESS walk " + id + ": " + (count * Cell * Cell).ToString("0") + " square metres, up to " + furthest.ToString("0") + " m from the table");
            if (count * Cell * Cell < 60) throw new System.Exception("Almost nowhere to walk in " + id);

            var cells = new ushort[N * N];
            for (int i = 0; i < cells.Length; i++) cells[i] = WalkMap.Pack(ground[i] == None ? 0 : ground[i], reach[i]);
            var bytes = new byte[cells.Length * 2];
            System.Buffer.BlockCopy(cells, 0, bytes, 0, bytes.Length);
            Directory.CreateDirectory(Folder);
            string path = Folder + "/" + id + ".bytes";
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes)) File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        }

        static float[] Filled() { var a = new float[N * N]; for (int i = 0; i < a.Length; i++) a[i] = None; return a; }

        /// <summary>Every nearby triangle, placed exactly as WorldManager places the scenery, with the name of its material slot.</summary>
        static void Read(GameObject prefab, System.Action<string, Tri> use)
        {
            GameObject g = Object.Instantiate(prefab);
            g.transform.localRotation = Quaternion.Euler(0, 180, 0) * g.transform.localRotation;
            foreach (MeshFilter f in g.GetComponentsInChildren<MeshFilter>())
            {
                Matrix4x4 m = f.transform.localToWorldMatrix;
                Material[] slots = f.GetComponent<MeshRenderer>().sharedMaterials;
                using (Mesh.MeshDataArray all = MeshUtility.AcquireReadOnlyMeshData(f.sharedMesh))
                {
                    Mesh.MeshData d = all[0];
                    var v = new NativeArray<Vector3>(d.vertexCount, Allocator.TempJob);
                    d.GetVertices(v);
                    var w = new Vector3[v.Length];
                    for (int i = 0; i < w.Length; i++) w[i] = m.MultiplyPoint3x4(v[i]);
                    v.Dispose();
                    for (int s = 0; s < d.subMeshCount; s++)
                    {
                        string slot = slots[s].name.Split('.', ' ')[0];
                        var idx = new NativeArray<int>(d.GetSubMesh(s).indexCount, Allocator.TempJob);
                        d.GetIndices(idx, s);
                        for (int i = 0; i + 2 < idx.Length; i += 3)
                        {
                            var t = new Tri { A = w[idx[i]], B = w[idx[i + 1]], C = w[idx[i + 2]] };
                            if (Mathf.Min(t.A.x, Mathf.Min(t.B.x, t.C.x)) < Half && Mathf.Max(t.A.x, Mathf.Max(t.B.x, t.C.x)) > -Half
                                && Mathf.Min(t.A.z, Mathf.Min(t.B.z, t.C.z)) < Half && Mathf.Max(t.A.z, Mathf.Max(t.B.z, t.C.z)) > -Half) use(slot, t);
                        }
                        idx.Dispose();
                    }
                }
            }
            Object.DestroyImmediate(g);
        }

        static int Index(float v) { return Mathf.FloorToInt((v + Half) / Cell); }

        /// <summary>Raises the height of every cell whose middle lies under or over the triangle.</summary>
        static void Drape(Tri t, float[] h)
        {
            int x0 = Mathf.Max(0, Index(Mathf.Min(t.A.x, Mathf.Min(t.B.x, t.C.x)))), x1 = Mathf.Min(N - 1, Index(Mathf.Max(t.A.x, Mathf.Max(t.B.x, t.C.x))));
            int z0 = Mathf.Max(0, Index(Mathf.Min(t.A.z, Mathf.Min(t.B.z, t.C.z)))), z1 = Mathf.Min(N - 1, Index(Mathf.Max(t.A.z, Mathf.Max(t.B.z, t.C.z))));
            float area = (t.B.x - t.A.x) * (t.C.z - t.A.z) - (t.C.x - t.A.x) * (t.B.z - t.A.z);
            if (Mathf.Abs(area) < 1e-7f) return;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = (x + 0.5f) * Cell - Half - t.A.x, pz = (z + 0.5f) * Cell - Half - t.A.z;
                    float u = (px * (t.C.z - t.A.z) - (t.C.x - t.A.x) * pz) / area, v = ((t.B.x - t.A.x) * pz - px * (t.B.z - t.A.z)) / area;
                    if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
                    float y = t.A.y + u * (t.B.y - t.A.y) + v * (t.C.y - t.A.y);
                    if (y > h[z * N + x]) h[z * N + x] = y;
                }
        }

        /// <summary>Blocks every cell where the triangle passes between knee and head height.</summary>
        static void Stamp(Tri t, float[] ground, bool[] blocked)
        {
            float longest = Mathf.Max((t.A - t.B).magnitude, Mathf.Max((t.B - t.C).magnitude, (t.C - t.A).magnitude));
            int n = Mathf.Clamp(Mathf.CeilToInt(longest / 0.12f), 1, 400);
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n - i; j++)
                {
                    Vector3 p = t.A + (t.B - t.A) * ((float)i / n) + (t.C - t.A) * ((float)j / n);
                    int x = Index(p.x), z = Index(p.z);
                    if (x < 0 || z < 0 || x >= N || z >= N) continue;
                    float over = p.y - ground[z * N + x];
                    if (over > StepOver && over < HeadRoom) blocked[z * N + x] = true;
                }
        }
    }
}
