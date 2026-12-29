using UnityEngine;

namespace QuestChess
{
    /// <summary>Shared particle systems. Everything is pooled in five emitters, so effects cost at most five draw calls.</summary>
    public sealed class Fx : MonoBehaviour
    {
        static Fx I;
        ParticleSystem dust, spark, fire, smoke, confetti;

        public void Build()
        {
            I = this;
            dust = Emitter("Dust", 500, false, 0.6f, 1, -0.5f);
            spark = Emitter("Spark", 700, true, 1.4f, 0, 0.4f);
            fire = Emitter("Fire", 300, true, -0.2f, 1.6f, 0);
            smoke = Emitter("Smoke", 260, false, -0.12f, 2.6f, -0.4f);
            confetti = Emitter("Confetti", 400, false, 0.25f, 0, 1);
            var r = spark.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.045f; r.lengthScale = 1.2f;
        }

        ParticleSystem Emitter(string id, int max, bool additive, float gravity, float grow, float spin)
        {
            var g = new GameObject(id);
            g.transform.SetParent(transform, false);
            var p = g.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = p.main;
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = max; m.gravityModifier = gravity; m.playOnAwake = false; m.loop = false;
            var e = p.emission; e.enabled = false;
            var s = p.shape; s.enabled = false;
            var c = p.colorOverLifetime; c.enabled = true;
            var gr = new Gradient();
            gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                       new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.06f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0, 1) });
            c.color = gr;
            if (grow > 0) { var z = p.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 0.4f, 1, 1 + grow)); }
            var l = p.limitVelocityOverLifetime; l.enabled = true; l.limit = 0.6f; l.dampen = 0.06f;
            var ro = p.rotationOverLifetime; ro.enabled = spin != 0; ro.z = spin;
            var r = p.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(additive ? GameAssets.I.glowAdd : GameAssets.I.glowAlpha);
            if (id != "Confetti") mat.mainTexture = Shapes.SoftDot();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return p;
        }

        static void Emit(ParticleSystem p, int n, Vector3 at, float spread, Vector3 dir, float speed, float size, float life, Color a, Color b)
        {
            var e = new ParticleSystem.EmitParams();
            for (int i = 0; i < n; i++)
            {
                e.position = at + Random.insideUnitSphere * spread;
                e.velocity = dir + Random.onUnitSphere * speed * Random.Range(0.25f, 1f);
                e.startSize = size * Random.Range(0.5f, 1.3f);
                e.startLifetime = life * Random.Range(0.55f, 1.2f);
                e.startColor = Color.Lerp(a, b, Random.value);
                e.rotation = Random.Range(0, 360f);
                p.Emit(e, 1);
            }
        }

        static readonly Color Gold = new Color(1f, 0.75f, 0.3f), Ember = new Color(1f, 0.32f, 0.05f);

        /// <summary>`size` scales the whole effect: 1 for life-size battles, about 0.08 on the table.</summary>
        public static void Chips(Vector3 at, Vector3 dir, Color stone, float size = 1)
        {
            if (!I) return;
            Emit(I.dust, 16, at, 0.10f * size, dir * 0.8f * size, 1.6f * size, 0.22f * size, 0.9f, stone, stone * 0.7f);
            Emit(I.spark, 26, at, 0.05f * size, dir * 1.6f * size, 5.5f * size, 0.022f * size, 0.6f, Gold, Color.white);
        }

        public static void Explosion(Vector3 at, float size = 1)
        {
            if (!I) return;
            Emit(I.fire, 34, at, 0.22f * size, Vector3.up * 0.8f * size, 3.4f * size, 0.55f * size, 0.55f, Gold, Ember);
            Emit(I.spark, 80, at, 0.15f * size, Vector3.up * 2f * size, 10f * size, 0.03f * size, 1.1f, Gold, Ember);
            Emit(I.smoke, 22, at, 0.35f * size, Vector3.up * 0.7f * size, 1.7f * size, 0.65f * size, 1.9f, new Color(0.25f, 0.23f, 0.22f, 0.6f), new Color(0.5f, 0.48f, 0.46f, 0.5f));
        }

        public static void Muzzle(Vector3 at, Vector3 dir)
        {
            if (!I) return;
            Emit(I.fire, 18, at, 0.05f, dir * 4, 1.2f, 0.34f, 0.24f, Gold, Ember);
            Emit(I.smoke, 16, at, 0.08f, dir * 2.4f, 1.0f, 0.42f, 1.7f, new Color(0.75f, 0.73f, 0.7f, 0.55f), new Color(0.5f, 0.5f, 0.5f, 0.4f));
            Emit(I.spark, 24, at, 0.03f, dir * 7, 2.5f, 0.02f, 0.5f, Gold, Ember);
        }

        public static void Trail(Vector3 at, float size, bool smoky)
        {
            if (!I) return;
            Emit(I.fire, 1, at, 0.02f * size, Vector3.zero, 0.25f * size, 0.16f * size, 0.3f, Gold, Ember);
            Emit(I.spark, 1, at, 0.01f, Vector3.zero, 1.2f * size, 0.012f * size, 0.4f, Gold, Color.white);
            if (smoky) Emit(I.smoke, 1, at, 0.03f, Vector3.zero, 0.3f, 0.2f * size, 1.1f, new Color(0.6f, 0.6f, 0.6f, 0.4f), new Color(0.4f, 0.4f, 0.4f, 0.3f));
        }

        public static void Sparkle(Vector3 at, Color c, float spread, int n)
        {
            if (I) Emit(I.fire, n, at, spread, Vector3.up * 0.2f, 0.25f, 0.035f, 0.7f, c, Color.white);
        }

        public static void Confetti(Vector3 at, float size = 1)
        {
            if (!I) return;
            for (int k = 0; k < 6; k++)
            {
                Color c = Color.HSVToRGB(k / 6f, 0.85f, 1);
                Emit(I.confetti, 16, at, 0.1f * size, Vector3.up * 1.5f * size, 4.5f * size, 0.05f * size, 2.4f, c, c);
            }
        }
    }
}
