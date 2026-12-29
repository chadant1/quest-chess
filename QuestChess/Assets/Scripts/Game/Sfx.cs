using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuestChess
{
    /// <summary>All audio, synthesised at start-up so the game ships no sound files.</summary>
    public sealed class Sfx : MonoBehaviour
    {
        const int Rate = 24000;
        static Sfx I;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> pool = new List<AudioSource>();
        AudioSource ambience;
        int next;
        uint seed = 12345;

        float Rand() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return seed / 2147483648f - 1f; }

        public void Build()
        {
            I = this;
            for (int i = 0; i < 14; i++)
            {
                var s = new GameObject("Voice").AddComponent<AudioSource>();
                s.transform.SetParent(transform, false);
                s.playOnAwake = false; s.spatialBlend = 1; s.minDistance = 1.2f; s.maxDistance = 60; s.dopplerLevel = 0;
                pool.Add(s);
            }
            ambience = gameObject.AddComponent<AudioSource>();
            ambience.loop = true; ambience.spatialBlend = 0; ambience.volume = 0.32f;

            Make("tap", 0.16f, (t, n) => (Sin(410, t) * 0.5f + Sin(1130, t) * 0.25f + n * 0.3f) * Mathf.Exp(-t * 38));
            Make("lift", 0.12f, (t, n) => (Sin(620 + 900 * t, t) * 0.4f + n * 0.1f) * Mathf.Exp(-t * 32));
            Make("click", 0.07f, (t, n) => Sin(950, t) * 0.5f * Mathf.Exp(-t * 70));
            Make("deny", 0.24f, (t, n) => (Sin(170, t) + Sin(127, t)) * 0.35f * Mathf.Exp(-t * 11));
            Make("fuse", 1.0f, (t, n) => n * 0.22f * (0.6f + 0.4f * Sin(23, t)), 0.75f);
            Make("whoosh", 0.4f, (t, n) => n * 0.7f * Mathf.Sin(Mathf.PI * t / 0.4f), 0.22f);
            Make("hit", 0.55f, (t, n) => Sin(92 - 60 * t, t) * 0.9f * Mathf.Exp(-t * 13) + n * 0.8f * Mathf.Exp(-t * 26) + Sin(1760, t) * 0.14f * Mathf.Exp(-t * 9), 0.6f);
            Make("crumble", 1.3f, (t, n) => n * (Mathf.Abs(Sin(11 + 5 * t, t)) > 0.72f ? 1f : 0.22f) * Mathf.Exp(-t * 3.1f), 0.38f);
            Make("boom", 1.9f, (t, n) => Sin(58 - 16 * t, t) * 1.0f * Mathf.Exp(-t * 3.2f) + n * 1.3f * Mathf.Exp(-t * 4.6f), 0.16f);
            Make("cannon", 1.4f, (t, n) => Sin(74 - 26 * t, t) * 1.1f * Mathf.Exp(-t * 5) + n * 1.5f * Mathf.Exp(-t * 9), 0.32f);
            Make("rocket", 1.4f, (t, n) => n * 0.9f * Mathf.Min(1, t * 6) * (0.7f + 0.3f * Sin(31, t)), 0.27f);
            Make("magic", 0.9f, (t, n) => (Sin(330 + 260 * t, t) + Sin(495 + 390 * t, t) * 0.6f) * 0.28f * Mathf.Sin(Mathf.PI * Mathf.Min(1, t / 0.9f)));
            Make("check", 0.7f, (t, n) => (Sin(622, t) + Sin(t < 0.16f ? 622 : 466, t)) * 0.24f * Mathf.Exp(-t * 5));
            Make("start", 1.4f, (t, n) => Chord(t, 0.13f, 261.6f, 329.6f, 392f, 523.3f));
            Make("win", 2.6f, (t, n) => Chord(t, 0.17f, 392f, 523.3f, 659.3f, 784f, 1046.5f));
            Make("lose", 2.4f, (t, n) => Chord(t, 0.32f, 311.1f, 293.7f, 233.1f, 155.6f));
        }

        static float Sin(float hz, float t) { return Mathf.Sin(2 * Mathf.PI * hz * t); }

        static float Chord(float t, float gap, params float[] notes)
        {
            float s = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                float u = t - i * gap;
                if (u > 0) s += (Sin(notes[i], u) + 0.35f * Sin(notes[i] * 2.01f, u) + 0.15f * Sin(notes[i] * 3, u)) * Mathf.Exp(-u * 2.6f) * Mathf.Min(1, u * 90) * 0.24f;
            }
            return s;
        }

        /// <summary>`tone` is the low-pass amount applied to the noise input; 1 is raw noise.</summary>
        void Make(string id, float seconds, Func<float, float, float> f, float tone = 1)
        {
            int n = (int)(seconds * Rate);
            var d = new float[n];
            float lp = 0, gain = 1 / Mathf.Sqrt(tone);
            for (int i = 0; i < n; i++)
            {
                lp += (Rand() - lp) * tone;
                float edge = Mathf.Min(1, (n - i) / 240f) * Mathf.Min(1, i / 24f);
                d[i] = (float)Math.Tanh(f((float)i / Rate, lp * gain)) * edge;
            }
            var c = AudioClip.Create(id, n, 1, Rate, false);
            c.SetData(d, 0);
            clips[id] = c;
        }

        AudioClip Ambience(string world)
        {
            AudioClip c;
            if (clips.TryGetValue("amb" + world, out c)) return c;
            int n = Rate * 12, blend = Rate;
            var d = new float[n + blend];
            float a = 0, b = 0, e = 0, chirp = 0, chirpHz = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / Rate, w = Rand(), s;
                switch (world)
                {
                    case "Everest":
                        a += (w - a) * (0.05f + 0.035f * Mathf.Sin(t * 0.9f)); b += (w - b) * 0.012f;
                        s = (a - b) * (2.4f + 1.3f * Mathf.Sin(t * 0.52f) + 0.8f * Mathf.Sin(t * 1.7f)); break;
                    case "Ocean":
                        a += (w - a) * 0.012f; b += (a - b) * 0.05f;
                        if (Rand() > 0.99991f) { chirp = 1; chirpHz = 260 + 240 * Mathf.Abs(Rand()); }
                        chirp *= 0.99965f; chirpHz *= 1.00006f; e += chirpHz / Rate;
                        s = b * 6 + Mathf.Sin(2 * Mathf.PI * e) * chirp * 0.12f + Sin(48, t) * 0.05f; break;
                    case "Volcano":
                        a += (w - a) * 0.02f; b += (a - b) * 0.04f;
                        if (Rand() > 0.9996f) chirp = Rand();
                        chirp *= 0.985f; s = b * 8 * (1 + 0.4f * Mathf.Sin(t * 0.8f)) + chirp * w * 0.4f; break;
                    case "Moon":
                        s = 0;
                        foreach (float hz in new[] { 55f, 82.4f, 110.2f, 164.6f }) s += Sin(hz, t) * (0.5f + 0.5f * Mathf.Sin(t * hz * 0.011f + hz)) * 0.12f;
                        a += (w - a) * 0.01f; s += a * 0.3f; break;
                    default:
                        a += (w - a) * 0.11f; b += (w - b) * 0.03f;
                        if (chirp < 0.02f && Rand() > 0.9999f) { chirp = 1; chirpHz = 2100 + 1500 * Mathf.Abs(Rand()); }
                        chirp *= 0.9997f; e += chirpHz * (1 + 0.13f * Mathf.Sin(t * 75)) / Rate;
                        s = (a - b) * (0.35f + 0.2f * Mathf.Sin(t * 0.4f)) + Mathf.Sin(2 * Mathf.PI * e) * chirp * (Mathf.Sin(t * 38) > 0 ? 0.09f : 0.01f); break;
                }
                d[i] = (float)Math.Tanh(s);
            }
            for (int i = 0; i < blend; i++) { float k = (float)i / blend; d[i] = d[i] * k + d[n + i] * (1 - k); } // seamless loop
            Array.Resize(ref d, n);
            c = AudioClip.Create("amb" + world, n, 1, Rate, false);
            c.SetData(d, 0);
            return clips["amb" + world] = c;
        }

        public static void SetWorld(string world)
        {
            if (!I) return;
            I.ambience.clip = I.Ambience(world);
            I.ambience.Play();
        }

        public static void Play(string id, Vector3 at, float volume = 1, float pitch = 1)
        {
            AudioClip c;
            if (!I || !I.clips.TryGetValue(id, out c)) return;
            AudioSource s = I.pool[I.next = (I.next + 1) % I.pool.Count];
            s.transform.position = at; s.clip = c; s.volume = volume; s.pitch = pitch * UnityEngine.Random.Range(0.95f, 1.05f);
            s.Play();
        }
    }
}
