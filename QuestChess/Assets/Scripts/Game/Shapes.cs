using UnityEngine;

namespace QuestChess
{
    /// <summary>Small meshes and textures made in code.</summary>
    public static class Shapes
    {
        static Mesh quad, ring;
        static Texture2D soft;

        public static Mesh Quad()
        {
            if (quad) return quad;
            quad = RoundedRect(1, 1, 0);
            return quad;
        }

        /// <summary>Flat panel facing -Z (towards a reader looking along +Z).</summary>
        public static Mesh RoundedRect(float w, float h, float r)
        {
            int k = r > 0 ? 6 : 0, n = 4 * (k + 1);
            var v = new Vector3[n + 1]; var uv = new Vector2[n + 1]; var c = new Color[n + 1]; var t = new int[n * 3];
            uv[n] = Vector2.one * 0.5f; c[n] = Color.white;
            for (int q = 0, i = 0; q < 4; q++)
                for (int j = 0; j <= k; j++, i++)
                {
                    float a = (q + (k == 0 ? 0.5f : (float)j / k)) * Mathf.PI / 2;
                    float sx = q == 0 || q == 3 ? 1 : -1, sy = q < 2 ? 1 : -1;
                    v[i] = new Vector3(sx * (w / 2 - r) + (k == 0 ? 0 : r * Mathf.Cos(a)), sy * (h / 2 - r) + (k == 0 ? 0 : r * Mathf.Sin(a)), 0);
                    uv[i] = new Vector2(v[i].x / w + 0.5f, v[i].y / h + 0.5f); c[i] = Color.white;
                }
            for (int i = 0; i < n; i++) { t[i * 3] = n; t[i * 3 + 1] = (i + 1) % n; t[i * 3 + 2] = i; }
            var m = new Mesh { name = "Panel", vertices = v, uv = uv, colors = c, triangles = t };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Flat ring of outer radius 0.5 lying on the ground.</summary>
        public static Mesh Ring()
        {
            if (ring) return ring;
            const int n = 40;
            var v = new Vector3[n * 2]; var c = new Color[n * 2]; var t = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v[i * 2] = d * 0.5f; v[i * 2 + 1] = d * 0.36f; c[i * 2] = Color.white; c[i * 2 + 1] = new Color(1, 1, 1, 0.25f);
                int j = (i + 1) % n, k = i * 6;
                t[k] = i * 2; t[k + 1] = i * 2 + 1; t[k + 2] = j * 2; t[k + 3] = j * 2; t[k + 4] = i * 2 + 1; t[k + 5] = j * 2 + 1;
            }
            ring = new Mesh { name = "Ring", vertices = v, colors = c, uv = new Vector2[n * 2], triangles = t };
            ring.RecalculateBounds();
            return ring;
        }

        /// <summary>Upright sheet with a soft round hole of radius 1, for darkening the edges of the view.</summary>
        public static Mesh Tunnel()
        {
            const int n = 48;
            float[] r = { 1, 1.5f, 9 }, alpha = { 0, 1, 1 };
            var v = new Vector3[n * 3]; var c = new Color[n * 3]; var t = new int[n * 12];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n;
                for (int k = 0; k < 3; k++) { v[i * 3 + k] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * r[k]; c[i * 3 + k] = new Color(1, 1, 1, alpha[k]); }
                int j = (i + 1) % n;
                for (int k = 0; k < 2; k++)
                {
                    int q = i * 12 + k * 6, p = i * 3 + k, s = j * 3 + k;
                    t[q] = p; t[q + 1] = p + 1; t[q + 2] = s; t[q + 3] = s; t[q + 4] = p + 1; t[q + 5] = s + 1;
                }
            }
            var m = new Mesh { name = "Tunnel", vertices = v, colors = c, uv = new Vector2[n * 3], triangles = t };
            m.RecalculateBounds();
            return m;
        }

        public static Texture2D SoftDot()
        {
            if (soft) return soft;
            const int n = 64;
            soft = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Soft dot", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Clamp01(1 - new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f);
                    px[y * n + x] = new Color(1, 1, 1, d * d * (3 - 2 * d));
                }
            soft.SetPixels32(px); soft.Apply();
            return soft;
        }

        public static Transform Solid(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g.transform;
        }

        public static MeshRenderer Flat(string name, Transform parent, Mesh mesh, Material mat)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent, false);
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }
    }
}
