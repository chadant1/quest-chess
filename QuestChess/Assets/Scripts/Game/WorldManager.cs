using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace QuestChess
{
    public sealed class WorldDef
    {
        public string Id, Title, Blurb;
        public Color SunColor, AmbientSky, AmbientSide, AmbientGround, Fog;
        public float SunPower = 1, FogDensity, Gravity = 9.81f, Drag, GroundRadius = 60, Shadow = 0.8f;
        public Vector3 SunAngles;
        /// <summary>x = height where low fog starts, y = depth over which it thickens, z = strength.</summary>
        public Vector3 LowFog;

        public static readonly WorldDef[] All =
        {
            new WorldDef { Id = "Everest", Title = "Mount Everest", Blurb = "The roof of the world. Thin air, long drops.",
                SunColor = new Color(1f, 0.93f, 0.80f), SunPower = 1.25f, SunAngles = new Vector3(32, 215, 0), AmbientSky = new Color(0.46f, 0.60f, 0.85f), AmbientSide = new Color(0.42f, 0.50f, 0.66f), AmbientGround = new Color(0.40f, 0.44f, 0.54f),
                Fog = new Color(0.72f, 0.83f, 0.95f), FogDensity = 0.00042f, LowFog = new Vector3(-28, 55, 1), GroundRadius = 9.6f },
            new WorldDef { Id = "Ocean", Title = "Ocean Floor", Blurb = "Coral, a drowned temple and slow-motion wreckage.",
                SunColor = new Color(0.55f, 0.88f, 1f), SunPower = 1.0f, SunAngles = new Vector3(62, 205, 0), AmbientSky = new Color(0.16f, 0.40f, 0.52f), AmbientSide = new Color(0.08f, 0.26f, 0.36f), AmbientGround = new Color(0.07f, 0.16f, 0.20f),
                Fog = new Color(0.02f, 0.21f, 0.33f), FogDensity = 0.027f, Gravity = 2.6f, Drag = 0.9f },
            new WorldDef { Id = "Volcano", Title = "Volcano's Heart", Blurb = "An island of basalt in a lake of fire.",
                SunColor = new Color(1f, 0.52f, 0.28f), SunPower = 0.95f, SunAngles = new Vector3(38, 160, 0), AmbientSky = new Color(0.30f, 0.12f, 0.09f), AmbientSide = new Color(0.36f, 0.13f, 0.06f), AmbientGround = new Color(0.55f, 0.17f, 0.04f),
                Fog = new Color(0.20f, 0.055f, 0.03f), FogDensity = 0.0055f, GroundRadius = 11.5f },
            new WorldDef { Id = "Moon", Title = "Ringed-Planet Moon", Blurb = "One-sixth gravity. Things fly a very long way.",
                SunColor = new Color(1f, 0.94f, 0.86f), SunPower = 1.3f, SunAngles = new Vector3(34, 230, 0), AmbientSky = new Color(0.16f, 0.14f, 0.26f), AmbientSide = new Color(0.17f, 0.14f, 0.24f), AmbientGround = new Color(0.13f, 0.11f, 0.17f),
                Fog = new Color(0.02f, 0.015f, 0.05f), FogDensity = 0, Gravity = 1.62f },
            new WorldDef { Id = "Forest", Title = "Enchanted Forest", Blurb = "Ancient trees, standing stones and glowing mushrooms.",
                SunColor = new Color(1f, 0.88f, 0.60f), SunPower = 1.3f, SunAngles = new Vector3(48, 210, 0), AmbientSky = new Color(0.32f, 0.42f, 0.36f), AmbientSide = new Color(0.24f, 0.32f, 0.22f), AmbientGround = new Color(0.12f, 0.15f, 0.08f),
                Fog = new Color(0.42f, 0.56f, 0.46f), FogDensity = 0.011f },
        };
    }

    /// <summary>Loads one world at a time and keeps it alive: sky, light, fog, reflections, weather and creatures.</summary>
    public sealed class WorldManager : MonoBehaviour
    {
        public Light Sun;
        public WorldDef Def { get; private set; }
        public int Index { get; private set; }
        /// <summary>Where the player can walk in this world.</summary>
        public WalkMap Walk { get; private set; }
        /// <summary>Snow, bubbles and embers drift around this head, wherever it goes.</summary>
        public Transform Viewer;

        GameObject far, near;
        ReflectionProbe probe;
        ParticleSystem weather;
        readonly List<Swimmer> swimmers = new List<Swimmer>();

        sealed class Swimmer { public Transform T; public float R, Y, Speed, Phase, Wobble; public bool Jelly; }

        public void Build()
        {
            Index = -1;
            probe = new GameObject("Reflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(transform, false);
            probe.transform.position = new Vector3(0, 1.8f, 0);
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 128; probe.size = Vector3.one * 400; probe.nearClipPlane = 9.6f; probe.farClipPlane = 2500; probe.hdr = false;
        }

        public void Load(int index)
        {
            if (index == Index) return;
            Index = index;
            Def = WorldDef.All[index];
            if (far) Destroy(far);
            if (near) Destroy(near);
            if (weather) Destroy(weather.gameObject);
            foreach (Swimmer s in swimmers) Destroy(s.T.gameObject);
            swimmers.Clear();

            GameAssets.WorldModel m = null;
            foreach (GameAssets.WorldModel w in GameAssets.I.worlds) if (w.id == Def.Id) m = w;
            far = Scenery(m.far); near = Scenery(m.near);
            Walk = new WalkMap(m.walk.bytes);

            Sun.transform.rotation = Quaternion.Euler(Def.SunAngles);
            Sun.color = Def.SunColor; Sun.intensity = Def.SunPower; Sun.shadowStrength = Def.Shadow;
            RenderSettings.sun = Sun;
            m.sky.SetVector("_SunDir", -Sun.transform.forward);
            RenderSettings.skybox = m.sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Def.AmbientSky; RenderSettings.ambientEquatorColor = Def.AmbientSide; RenderSettings.ambientGroundColor = Def.AmbientGround;
            RenderSettings.fog = Def.FogDensity > 0;
            RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = Def.FogDensity; RenderSettings.fogColor = Def.Fog;
            Shader.SetGlobalVector("_QCFogLow", new Vector4(Def.LowFog.x, Def.LowFog.y > 0 ? 1 / Def.LowFog.y : 0, Def.LowFog.z, 0));
            Shader.SetGlobalVector("_QCFogLowColor", Def.Fog.linear); // globals are not converted from sRGB for us

            Weather();
            if (Def.Id == "Ocean") Sealife();
            probe.RenderProbe();
            Sfx.SetWorld(Def.Id);
        }

        GameObject Scenery(GameObject prefab)
        {
            GameObject g = GameAssets.I.Spawn(prefab, Def.Id, transform);
            // Blender's +Y (the showpiece side) should lie ahead of the white player.
            g.transform.localRotation = Quaternion.Euler(0, 180, 0) * g.transform.localRotation;
            return g;
        }

        public void SetBattle(bool on) { near.SetActive(!on); }

        // ---------------------------------------------------------------- weather
        void Weather()
        {
            Color a, b; float rate, life, size, speedY, noise; Vector3 wind; bool add = true;
            switch (Def.Id)
            {
                case "Everest": a = new Color(1, 1, 1, 0.8f); b = new Color(0.85f, 0.93f, 1, 0.5f); rate = 130; life = 4; size = 0.022f; speedY = -0.7f; wind = new Vector3(3.2f, 0, -1.4f); noise = 0.7f; add = false; break;
                case "Ocean": a = new Color(0.6f, 0.95f, 1, 0.5f); b = new Color(0.8f, 1, 0.95f, 0.25f); rate = 70; life = 8; size = 0.026f; speedY = 0.32f; wind = new Vector3(0.05f, 0, 0.03f); noise = 0.12f; break;
                case "Volcano": a = new Color(1, 0.45f, 0.08f, 1); b = new Color(1, 0.2f, 0.02f, 0.9f); rate = 75; life = 5; size = 0.026f; speedY = 0.9f; wind = new Vector3(0.3f, 0, 0.2f); noise = 0.8f; break;
                case "Forest": a = new Color(0.85f, 1, 0.35f, 1); b = new Color(0.4f, 1, 0.7f, 0.9f); rate = 22; life = 7; size = 0.036f; speedY = 0.05f; wind = Vector3.zero; noise = 0.45f; break;
                default: return;
            }
            weather = new GameObject("Weather").AddComponent<ParticleSystem>();
            weather.transform.SetParent(transform, false);
            weather.transform.position = new Vector3(0, 2.6f, 0);
            weather.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = weather.main;
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 700; m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life * 1.2f);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size * 1.5f); m.startSpeed = 0; m.startColor = new ParticleSystem.MinMaxGradient(a, b); m.prewarm = false; m.loop = true;
            var e = weather.emission; e.rateOverTime = rate;
            var s = weather.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(20, 6, 20);
            var v = weather.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = wind.x; v.y = speedY; v.z = wind.z;
            var n = weather.noise; n.enabled = true; n.strength = noise; n.frequency = 0.35f; n.quality = ParticleSystemNoiseQuality.Low;
            var c = weather.colorOverLifetime; c.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) });
            c.color = g;
            var r = weather.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(add ? GameAssets.I.glowAdd : GameAssets.I.glowAlpha) { mainTexture = Shapes.SoftDot() };
            r.shadowCastingMode = ShadowCastingMode.Off;
            weather.Play();
        }

        // ---------------------------------------------------------------- fish and jellyfish
        void Sealife()
        {
            Material fish = GameAssets.I.Find("Ocean.Coral"), glow = GameAssets.I.Find("Ocean.Glow");
            Color[] tints = { new Color(1, 0.55f, 0.1f), new Color(0.95f, 0.85f, 0.2f), new Color(0.25f, 0.55f, 1) };
            var meshes = new Mesh[3];
            for (int i = 0; i < 3; i++) meshes[i] = Fish(tints[i]);
            for (int i = 0; i < 54; i++)
            {
                int school = i / 18;
                Add(meshes[school], fish, 0.16f + 0.10f * Random.value, false, 5.5f + school * 3.2f + Random.value * 1.8f, 1.6f + school * 1.3f + Random.value * 1.1f, (school == 1 ? -1 : 1) * (0.13f - school * 0.02f), school * 2.1f + Random.value * 1.1f);
            }
            Mesh bell = Jelly();
            for (int i = 0; i < 8; i++) Add(bell, glow, 0.4f + 0.5f * Random.value, true, 7 + Random.value * 11, 3.2f + Random.value * 4, 0.012f, i * 0.8f);
        }

        void Add(Mesh mesh, Material mat, float scale, bool jelly, float r, float y, float speed, float phase)
        {
            var t = Shapes.Flat(jelly ? "Jellyfish" : "Fish", transform, mesh, mat).transform;
            t.localScale = Vector3.one * scale;
            swimmers.Add(new Swimmer { T = t, R = r, Y = y, Speed = speed, Phase = phase, Wobble = Random.value * 6, Jelly = jelly });
        }

        void Update()
        {
            if (weather && Viewer) weather.transform.position = Viewer.position + Vector3.up;
            float t = Time.time;
            foreach (Swimmer s in swimmers)
            {
                float a = s.Phase + t * s.Speed, r = s.R + Mathf.Sin(t * 0.3f + s.Wobble) * 0.5f;
                var p = new Vector3(Mathf.Cos(a) * r, s.Y + Mathf.Sin(t * 0.5f + s.Wobble * 2) * 0.3f, Mathf.Sin(a) * r);
                if (s.Jelly)
                {
                    float beat = Mathf.Sin(t * 1.8f + s.Wobble);
                    s.T.localPosition = p + Vector3.up * beat * 0.12f;
                    Vector3 k = s.T.localScale; k.y = k.x * (1 + 0.16f * beat); s.T.localScale = k;
                }
                else
                {
                    s.T.localPosition = p;
                    s.T.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * Mathf.Sign(s.Speed)) * Quaternion.Euler(0, Mathf.Sin(t * 9 + s.Wobble * 3) * 11, 0);
                }
            }
        }

        static Mesh Fish(Color c)
        {
            // Body rings along Z (nose forward), then tail and dorsal fins.
            float[] z = { 1f, 0.72f, 0.2f, -0.35f, -0.8f }, h = { 0.03f, 0.30f, 0.46f, 0.30f, 0.07f }, w = { 0.02f, 0.13f, 0.19f, 0.12f, 0.03f };
            var v = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
            for (int i = 0; i < 5; i++)
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4;
                    v.Add(new Vector3(Mathf.Cos(a) * w[i], Mathf.Sin(a) * h[i], z[i]));
                    col.Add(i == 1 || i == 3 ? Color.white : Color.Lerp(c, Color.white, Mathf.Sin(a) < -0.5f ? 0.5f : 0));
                }
            for (int i = 0; i < 4; i++)
                for (int k = 0; k < 8; k++)
                {
                    int a = i * 8 + k, b = i * 8 + (k + 1) % 8;
                    t.AddRange(new[] { a, a + 8, b, b, a + 8, b + 8 });
                }
            Fin(v, col, t, c, new Vector3(0, 0, -0.75f), new Vector3(0, 0.45f, -1.35f), new Vector3(0, 0, -1.1f), new Vector3(0, -0.45f, -1.35f));
            Fin(v, col, t, c, new Vector3(0, 0.42f, 0.4f), new Vector3(0, 0.75f, -0.1f), new Vector3(0, 0.62f, -0.4f), new Vector3(0, 0.28f, -0.4f));
            return Finish("Fish", v, col, t);
        }

        static void Fin(List<Vector3> v, List<Color> col, List<int> t, Color c, Vector3 a, Vector3 b, Vector3 d, Vector3 e)
        {
            for (int side = 0; side < 2; side++)
            {
                int o = v.Count;
                v.AddRange(new[] { a, b, d, e }); for (int i = 0; i < 4; i++) col.Add(c * 0.85f);
                t.AddRange(side == 0 ? new[] { o, o + 1, o + 2, o, o + 2, o + 3 } : new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
            }
        }

        static Mesh Jelly()
        {
            var v = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
            const int seg = 16; int rows = 6;
            for (int i = 0; i <= rows; i++)
                for (int k = 0; k < seg; k++)
                {
                    float p = i * 0.32f, a = k * Mathf.PI * 2 / seg, r = Mathf.Sin(p) * 0.5f;
                    v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Cos(p) * 0.42f, Mathf.Sin(a) * r));
                    col.Add(Color.Lerp(new Color(0.95f, 0.75f, 1), new Color(0.35f, 0.45f, 0.95f), i / (float)rows));
                }
            for (int i = 0; i < rows; i++)
                for (int k = 0; k < seg; k++)
                {
                    int a = i * seg + k, b = i * seg + (k + 1) % seg;
                    t.AddRange(new[] { a, b, a + seg, b, b + seg, a + seg });
                }
            for (int k = 0; k < 9; k++)
            {
                float a = k * Mathf.PI * 2 / 9, r = 0.32f; int o = v.Count;
                for (int j = 0; j < 7; j++)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        v.Add(new Vector3(Mathf.Cos(a) * r + 0.05f * Mathf.Sin(j + k), -j * 0.24f, Mathf.Sin(a) * r + s * 0.018f * (1 - j / 8f)));
                        col.Add(new Color(0.6f, 0.45f, 0.9f));
                    }
                for (int j = 0; j < 6; j++) { int q = o + j * 2; t.AddRange(new[] { q, q + 1, q + 2, q + 2, q + 1, q + 3, q, q + 2, q + 1, q + 2, q + 3, q + 1 }); }
            }
            return Finish("Jellyfish", v, col, t);
        }

        static Mesh Finish(string n, List<Vector3> v, List<Color> c, List<int> t)
        {
            var m = new Mesh { name = n };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
