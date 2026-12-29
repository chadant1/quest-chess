using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace QuestChess
{
    /// <summary>A button in the world. Point and pull the trigger, or poke it with the hand.</summary>
    public sealed class UiButton : MonoBehaviour
    {
        internal static readonly List<UiButton> Active = new List<UiButton>();

        public Vector2 Size;
        public Action<Hand> Clicked;
        public TextMeshPro Label;
        public bool Selected;
        /// <summary>Optional model that grows while the button is pointed at.</summary>
        public Transform Prop;
        Vector3 propScale;
        Material face, rim;
        float glow;
        internal bool Hover;
        internal float PokeLock;

        void OnEnable() { Active.Add(this); }
        void OnDisable() { Active.Remove(this); Hover = false; }

        internal void Build(Vector2 size, Color tint)
        {
            Size = size;
            rim = new Material(GameAssets.I.glowAlpha) { renderQueue = 3001 };
            Shapes.Flat("Rim", transform, Shapes.RoundedRect(size.x + 0.008f, size.y + 0.008f, 0.018f), rim);
            face = new Material(GameAssets.I.glowAlpha) { renderQueue = 3002, color = tint };
            Shapes.Flat("Face", transform, Shapes.RoundedRect(size.x, size.y, 0.015f), face).transform.localPosition = new Vector3(0, 0, -0.001f);
            baseTint = tint;
        }
        Color baseTint;

        void Update()
        {
            glow = Mathf.MoveTowards(glow, Hover ? 1 : 0, Time.unscaledDeltaTime * 8);
            face.color = Color.Lerp(baseTint, new Color(0.42f, 0.29f, 0.10f, 0.96f), glow * 0.8f + (Selected ? 0.45f : 0));
            rim.color = Color.Lerp(new Color(0.55f, 0.42f, 0.2f, 0.6f), new Color(1f, 0.82f, 0.4f, 1), Mathf.Max(glow, Selected ? 1 : 0));
            if (Prop)
            {
                if (propScale == Vector3.zero) propScale = Prop.localScale;
                Prop.localScale = propScale * (1 + 0.18f * glow);
                Prop.Rotate(0, Time.unscaledDeltaTime * 35, 0, Space.World);
            }
        }

        internal bool Hit(Ray ray, out float distance)
        {
            distance = 0;
            Vector3 n = transform.forward;
            float d = Vector3.Dot(n, ray.direction);
            if (Mathf.Abs(d) < 1e-4f) return false;
            distance = Vector3.Dot(transform.position - ray.origin, n) / d;
            return distance > 0.02f && distance < 12 && Inside(transform.InverseTransformPoint(ray.GetPoint(distance)));
        }

        internal bool Inside(Vector3 local) { return Mathf.Abs(local.x) < Size.x / 2 && Mathf.Abs(local.y) < Size.y / 2; }

        internal void Click(Hand h)
        {
            Sfx.Play("click", transform.position, 0.6f);
            h.Buzz(0.4f, 0.03f);
            if (Clicked != null) Clicked(h);
        }
    }

    /// <summary>Builds panels, text and buttons, and routes hand input to them.</summary>
    public static class Ui
    {
        public static readonly Color Dark = new Color(0.014f, 0.016f, 0.024f, 0.975f), ButtonTint = new Color(0.05f, 0.056f, 0.075f, 0.95f);

        public static Transform Panel(string name, Transform parent, Vector3 pos, Quaternion rot, Vector2 size)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos; t.localRotation = rot;
            var gold = new Material(GameAssets.I.glowAlpha) { renderQueue = 2999, color = new Color(0.85f, 0.62f, 0.25f, 0.9f) };
            Shapes.Flat("Edge", t, Shapes.RoundedRect(size.x + 0.012f, size.y + 0.012f, 0.032f), gold).transform.localPosition = new Vector3(0, 0, 0.003f);
            Shapes.Flat("Back", t, Shapes.RoundedRect(size.x, size.y, 0.028f), new Material(GameAssets.I.glowAlpha) { renderQueue = 3000, color = Dark }).transform.localPosition = new Vector3(0, 0, 0.002f);
            return t;
        }

        /// <summary>`height` is roughly the height of a line in metres.</summary>
        public static TextMeshPro Text(Transform parent, string s, Vector3 pos, Vector2 box, float height, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = new GameObject("Text").AddComponent<TextMeshPro>();
            t.transform.SetParent(parent, false);
            t.transform.localPosition = pos;
            t.rectTransform.sizeDelta = box;
            t.enableAutoSizing = true; t.fontSizeMax = height * 12.5f; t.fontSizeMin = height * 5; t.alignment = align; t.text = s;
            t.color = new Color(0.96f, 0.93f, 0.86f);
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Overflow;
            t.fontMaterial.renderQueue = 3010;
            return t;
        }

        public static UiButton Button(Transform parent, string label, Vector3 pos, Vector2 size, float textHeight, Action<Hand> click)
        {
            var b = new GameObject("Button " + label).AddComponent<UiButton>();
            b.transform.SetParent(parent, false);
            b.transform.localPosition = pos;
            b.Build(size, ButtonTint);
            b.Clicked = click;
            b.Label = Text(b.transform, label, new Vector3(0, 0, -0.004f), new Vector2(size.x * 0.92f, textHeight * 1.7f), textHeight);
            b.Label.textWrappingMode = TextWrappingModes.NoWrap;
            return b;
        }

        public static void Tick(PlayerRig rig)
        {
            foreach (UiButton b in UiButton.Active) b.Hover = false;
            foreach (Hand h in rig.Hands)
            {
                if (!h.Tracked) continue;
                UiButton best = null; float bestD = float.MaxValue; bool poke = false;
                foreach (UiButton b in UiButton.Active)
                {
                    float d;
                    if (b.Hit(h.AimRay, out d) && d < bestD) { best = b; bestD = d; }
                    if (!rig.IsVr) continue;
                    Vector3 l = b.transform.InverseTransformPoint(h.Aim.position);
                    if (Mathf.Abs(l.z) < 0.025f && b.Inside(l) && Time.unscaledTime > b.PokeLock) { best = b; bestD = 0; poke = true; break; }
                }
                if (!best) continue;
                h.OverUi = best.Hover = true;
                rig.ShowLaser(h, true, bestD);
                if (!poke && !h.TriggerDown) continue;
                best.PokeLock = Time.unscaledTime + 0.7f;
                best.Click(h);
                h.TriggerDown = h.GripDown = false; // a click is used up here and never also moves a piece
                return;                             // the click may have changed the list of buttons
            }
        }
    }
}
