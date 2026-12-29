using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace QuestChess
{
    /// <summary>One controller. Gameplay reads this and never cares whether it is VR, mouse or an automated test.</summary>
    public sealed class Hand
    {
        public readonly bool Left;
        public readonly Transform Grip, Aim;
        public bool Tracked;
        public bool GripHeld, GripDown, GripUp, TriggerHeld, TriggerDown, TriggerUp, CancelDown, LaunchDown;
        public Vector2 Stick;
        /// <summary>Set each frame by the UI when this hand points at a button.</summary>
        public bool OverUi;
        public Vector3 Velocity;
        /// <summary>Raw button state for this frame, written by the active input source.</summary>
        internal bool rawGrip, rawTrigger, rawCancel, rawLaunch;
        bool wasCancel, wasLaunch;

        readonly Vector3[] trail = new Vector3[6];
        readonly float[] times = new float[6];
        int samples;
        internal LineRenderer Laser;
        internal GameObject Model;
        internal readonly List<Transform> Fingers = new List<Transform>();

        public Hand(bool left, Transform grip, Transform aim) { Left = left; Grip = grip; Aim = aim; }

        public Ray AimRay { get { return new Ray(Aim.position, Aim.forward); } }

        internal void Tick()
        {
            GripDown = rawGrip && !GripHeld; GripUp = !rawGrip && GripHeld; GripHeld = rawGrip;
            TriggerDown = rawTrigger && !TriggerHeld; TriggerUp = !rawTrigger && TriggerHeld; TriggerHeld = rawTrigger;
            CancelDown = rawCancel && !wasCancel; wasCancel = rawCancel;
            LaunchDown = rawLaunch && !wasLaunch; wasLaunch = rawLaunch;
            OverUi = false;

            int n = trail.Length;
            for (int i = n - 1; i > 0; i--) { trail[i] = trail[i - 1]; times[i] = times[i - 1]; }
            trail[0] = Grip.position; times[0] = Time.time;
            samples = Mathf.Min(samples + 1, n);
            float dt = times[0] - times[samples - 1];
            Velocity = samples > 1 && dt > 1e-4f ? (trail[0] - trail[samples - 1]) / dt : Vector3.zero;
        }

        public void ForgetMotion() { samples = 0; Velocity = Vector3.zero; }

        public void Buzz(float strength, float seconds)
        {
            var d = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(Left ? XRNode.LeftHand : XRNode.RightHand);
            if (d.isValid) d.SendHapticImpulse(0, Mathf.Clamp01(strength), seconds);
        }
    }

    /// <summary>Head and hands. Uses the headset when one is running, otherwise a mouse and keyboard preview.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerRig : MonoBehaviour
    {
        const float DesktopEyeHeight = 1.62f;

        public Camera Head { get; private set; }
        public Hand LeftHand { get; private set; }
        public Hand RightHand { get; private set; }
        public Hand[] Hands { get; private set; }
        public bool IsVr { get; private set; }
        /// <summary>Automated tests set this and drive the hands themselves.</summary>
        public bool Scripted;
        /// <summary>Weapon poses for the mouse preview.</summary>
        public bool DesktopSwing;

        // What the player asks for this frame. Explorer and GameDirector act on these and clear the one-off ones.
        /// <summary>x = sideways, y = forward, relative to where the player looks.</summary>
        public Vector2 WalkInput;
        /// <summary>Turn or go round: +1 is right.</summary>
        public int TurnStep;
        /// <summary>Round the table: +1 is to the player's left.</summary>
        public int SideStep;
        public bool AboveDown, SeatDown, Hurry;
        /// <summary>Raises or lowers the board.</summary>
        public float HeightInput;

        Material fade, tunnel; GameObject tunnelGo; float tunnelNow, tunnelGoal; bool flicked, wasAbove;
        const float WideView = 68;
        float fadeNow, fadeGoal, yaw, pitch = 24, swing = 1;
        readonly List<InputAction> actions = new List<InputAction>();
        /// <summary>Set when the headset is put on or the system recentres the view. The director clears it after reseating the player.</summary>
        public bool NeedsSeat { get; set; }
        bool wasWorn;
        /// <summary>The headset is reporting a real position.</summary>
        public bool HeadTracked { get { return !IsVr || Head.transform.localPosition.sqrMagnitude > 0.01f; } }
        InputAction[] grip = new InputAction[2], trigger = new InputAction[2], cancel = new InputAction[2], above = new InputAction[2], stick = new InputAction[2];
        InputAction[] pos = new InputAction[2], rot = new InputAction[2], aimPos = new InputAction[2], aimRot = new InputAction[2];

        InputAction Act(string type, params string[] paths)
        {
            var a = new InputAction(type: type == "Button" ? InputActionType.Button : InputActionType.Value, expectedControlType: type);
            foreach (string p in paths) a.AddBinding(p);
            a.Enable();
            actions.Add(a);
            return a;
        }

        public void Build()
        {
            var headGo = new GameObject("Head") { tag = "MainCamera" };
            headGo.transform.SetParent(transform, false);
            headGo.transform.localPosition = new Vector3(0, DesktopEyeHeight, 0);
            Head = headGo.AddComponent<Camera>();
            Head.nearClipPlane = 0.04f; Head.farClipPlane = 2600; Head.fieldOfView = WideView;
            Head.allowHDR = false;
            headGo.AddComponent<AudioListener>();

            LeftHand = MakeHand(true); RightHand = MakeHand(false);
            Hands = new[] { RightHand, LeftHand };

            IsVr = !Scripted && XRGeneralSettings.Instance && XRGeneralSettings.Instance.Manager && XRGeneralSettings.Instance.Manager.activeLoader;
            if (IsVr)
            {
                var driver = headGo.AddComponent<TrackedPoseDriver>();
                driver.positionInput = new InputActionProperty(Act("Vector3", "<XRHMD>/centerEyePosition"));
                driver.rotationInput = new InputActionProperty(Act("Quaternion", "<XRHMD>/centerEyeRotation"));
                for (int i = 0; i < 2; i++)
                {
                    string h = "<XRController>{" + (i == 0 ? "RightHand" : "LeftHand") + "}/";
                    pos[i] = Act("Vector3", h + "devicePosition"); rot[i] = Act("Quaternion", h + "deviceRotation");
                    aimPos[i] = Act("Vector3", h + "pointerPosition"); aimRot[i] = Act("Quaternion", h + "pointerRotation");
                    grip[i] = Act("Axis", h + "grip"); trigger[i] = Act("Axis", h + "trigger");
                    cancel[i] = Act("Button", h + "secondaryButton"); above[i] = Act("Button", h + "primaryButton"); stick[i] = Act("Vector2", h + "thumbstick", h + "primary2DAxis");
                }
                var subs = new List<XRInputSubsystem>();
                SubsystemManager.GetSubsystems(subs);
                foreach (var s in subs) { s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor); s.trackingOriginUpdated += x => NeedsSeat = true; }
            }

            // Black quad right in front of the eyes, used to hide jumps between table and battle.
            var q = new GameObject("Fade", typeof(MeshFilter), typeof(MeshRenderer));
            q.transform.SetParent(headGo.transform, false);
            q.transform.localPosition = new Vector3(0, 0, 0.08f);
            q.transform.localScale = Vector3.one * 0.6f;
            q.GetComponent<MeshFilter>().sharedMesh = Shapes.Quad();
            fade = new Material(GameAssets.I.overlay);
            q.GetComponent<MeshRenderer>().sharedMaterial = fade;
            fadeNow = fadeGoal = 1;
            ApplyFade();

            // Darkens the edges of the view while walking, which keeps most people from feeling queasy.
            tunnel = new Material(GameAssets.I.overlay) { renderQueue = 3990 };
            tunnelGo = Shapes.Flat("Tunnel", headGo.transform, Shapes.Tunnel(), tunnel).gameObject;
            tunnelGo.transform.localPosition = new Vector3(0, 0, 0.6f); tunnelGo.transform.localScale = Vector3.one * 0.36f;
            tunnelGo.SetActive(false);
        }

        Hand MakeHand(bool left)
        {
            var g = new GameObject(left ? "Left grip" : "Right grip").transform; g.SetParent(transform, false);
            var a = new GameObject(left ? "Left aim" : "Right aim").transform; a.SetParent(transform, false);
            var h = new Hand(left, g, a);
            var l = new GameObject("Laser").AddComponent<LineRenderer>();
            l.transform.SetParent(a, false);
            l.sharedMaterial = GameAssets.I.glowAdd; l.positionCount = 2; l.numCapVertices = 4;
            l.startWidth = 0.004f; l.endWidth = 0.0015f;
            l.startColor = new Color(1f, 0.82f, 0.45f, 0.7f); l.endColor = new Color(1f, 0.6f, 0.2f, 0.05f);
            l.enabled = false;
            h.Laser = l;
            h.Model = Gauntlet(g, left, h.Fingers);
            h.Model.SetActive(false);
            return h;
        }

        internal static GameObject Gauntlet(Transform parent, bool left, List<Transform> fingers)
        {
            var steel = GameAssets.I.Find("Props.Steel"); var gold = GameAssets.I.Find("Props.Trim"); var gem = GameAssets.I.Find("Props.Gem");
            var root = new GameObject("Gauntlet").transform;
            root.SetParent(parent, false);
            float s = left ? 1 : -1;
            Shapes.Solid(PrimitiveType.Sphere, root, new Vector3(0.012f * s, 0, -0.035f), new Vector3(0.045f, 0.088f, 0.095f), steel);
            Shapes.Solid(PrimitiveType.Cylinder, root, new Vector3(0.012f * s, -0.01f, -0.095f), new Vector3(0.068f, 0.022f, 0.068f), steel).localRotation = Quaternion.Euler(80, 0, 0);
            Shapes.Solid(PrimitiveType.Cylinder, root, new Vector3(0.012f * s, -0.014f, -0.118f), new Vector3(0.078f, 0.006f, 0.078f), gold).localRotation = Quaternion.Euler(80, 0, 0);
            Shapes.Solid(PrimitiveType.Sphere, root, new Vector3(0.036f * s, 0.004f, -0.035f), new Vector3(0.012f, 0.026f, 0.032f), gem);
            for (int i = 0; i < 4; i++)
            {
                var k = new GameObject("Finger").transform;
                k.SetParent(root, false);
                k.localPosition = new Vector3(0.018f * s, 0.030f - i * 0.020f, 0.008f);
                Shapes.Solid(PrimitiveType.Capsule, k, new Vector3(0, 0, 0.020f), new Vector3(0.017f, 0.021f, 0.017f), steel).localRotation = Quaternion.Euler(90, 0, 0);
                Shapes.Solid(PrimitiveType.Sphere, k, Vector3.zero, Vector3.one * 0.019f, gold);
                fingers.Add(k);
            }
            var th = Shapes.Solid(PrimitiveType.Capsule, root, new Vector3(-0.010f * s, 0.042f, -0.012f), new Vector3(0.018f, 0.026f, 0.018f), steel);
            th.localRotation = Quaternion.Euler(62, 20 * s, 0);
            return root.gameObject;
        }

        void OnDestroy() { foreach (var a in actions) a.Dispose(); }

        // ---------------------------------------------------------------- per frame
        void Update()
        {
            if (Head == null) return;
            if (IsVr) ReadVr(); else if (!Scripted) ReadDesktop();
            foreach (Hand h in Hands)
            {
                h.Tick();
                h.Model.SetActive(h.Tracked && IsVr);
                float curl = h.GripHeld ? 78 : 14;
                foreach (Transform f in h.Fingers) f.localRotation = Quaternion.Slerp(f.localRotation, Quaternion.Euler(0, h.Left ? -curl : curl, 0), Time.unscaledDeltaTime * 18);
            }
            if (fadeNow != fadeGoal) { fadeNow = Mathf.MoveTowards(fadeNow, fadeGoal, Time.unscaledDeltaTime / 0.35f); ApplyFade(); }
            if (tunnelNow != tunnelGoal)
            {
                tunnelNow = Mathf.MoveTowards(tunnelNow, tunnelGoal, Time.unscaledDeltaTime / 0.25f);
                tunnel.color = new Color(0, 0, 0, tunnelNow * 0.9f);
                tunnelGo.SetActive(tunnelNow > 0);
            }
        }

        void ReadVr()
        {
            bool on = UnityEngine.XR.OpenXR.OpenXRUtility.IsUserPresent;
            if (on && !wasWorn) NeedsSeat = true;
            wasWorn = on;
            for (int i = 0; i < 2; i++)
            {
                Hand h = Hands[i];
                h.Tracked = pos[i].controls.Count > 0;
                h.Grip.localPosition = pos[i].ReadValue<Vector3>();
                Quaternion q = rot[i].ReadValue<Quaternion>(), aq = aimRot[i].ReadValue<Quaternion>();
                h.Grip.localRotation = Valid(q) ? q : Quaternion.identity;
                bool aim = Valid(aq);
                h.Aim.localPosition = aim ? aimPos[i].ReadValue<Vector3>() : h.Grip.localPosition;
                h.Aim.localRotation = aim ? aq : h.Grip.localRotation;
                h.rawGrip = grip[i].ReadValue<float>() > (h.GripHeld ? 0.35f : 0.55f);
                h.rawTrigger = trigger[i].ReadValue<float>() > (h.TriggerHeld ? 0.35f : 0.55f);
                h.rawCancel = cancel[i].IsPressed();
                h.rawLaunch = h.rawTrigger && h.rawGrip;
                h.Stick = stick[i].ReadValue<Vector2>();
            }
            // Left stick walks. Right stick turns or goes round the table with a flick, and moves the board up and down.
            Vector2 l = LeftHand.Stick, r = RightHand.Stick;
            WalkInput = l.magnitude < 0.2f ? Vector2.zero : l * ((l.magnitude - 0.2f) / 0.8f / l.magnitude);
            bool flick = Mathf.Abs(r.x) > (flicked ? 0.35f : 0.7f) && (flicked || Mathf.Abs(r.x) > Mathf.Abs(r.y));
            TurnStep = flick && !flicked ? (r.x > 0 ? 1 : -1) : 0;
            flicked = flick;
            HeightInput = !flick && Mathf.Abs(r.y) > 0.6f && Mathf.Abs(r.y) > Mathf.Abs(r.x) ? r.y : 0;
            bool a = above[0].IsPressed() || above[1].IsPressed();
            AboveDown = a && !wasAbove; wasAbove = a;
        }

        static bool Valid(Quaternion q) { return q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.5f; }

        void ReadDesktop()
        {
            Mouse m = Mouse.current; Keyboard k = Keyboard.current;
            if (m == null || k == null) return;
            if (m.rightButton.isPressed)
            {
                Vector2 d = m.delta.ReadValue();
                yaw += d.x * 0.15f; pitch = Mathf.Clamp(pitch - d.y * 0.15f, -85, 85);
            }
            Transform c = Head.transform;
            c.localRotation = Quaternion.Euler(pitch, yaw, 0);
            WalkInput = new Vector2((k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0), (k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0));
            Hurry = k.shiftKey.isPressed;
            SideStep = k.qKey.wasPressedThisFrame ? 1 : k.eKey.wasPressedThisFrame ? -1 : 0;
            AboveDown = k.fKey.wasPressedThisFrame; SeatDown = k.rKey.wasPressedThisFrame;
            HeightInput = (k.pageUpKey.isPressed ? 1 : 0) - (k.pageDownKey.isPressed ? 1 : 0);
            // Wheels report whole notches, some in steps of 120, and touchpads small fractions.
            float wheel = m.scroll.ReadValue().y;
            if (wheel != 0) Head.fieldOfView = Mathf.Clamp(Head.fieldOfView - Mathf.Clamp(Mathf.Abs(wheel) > 20 ? wheel / 120 : wheel, -1, 1) * 5, 26, WideView);

            Hand h = RightHand;
            h.Tracked = true;
            Ray ray = Head.ScreenPointToRay(m.position.ReadValue());
            h.Aim.SetPositionAndRotation(ray.origin - c.up * 0.06f, Quaternion.LookRotation(ray.GetPoint(6) - (ray.origin - c.up * 0.06f), c.up));
            h.rawTrigger = h.rawGrip = m.leftButton.isPressed;
            h.rawCancel = k.escapeKey.isPressed;
            h.rawLaunch = k.spaceKey.isPressed;

            // The mouse button swings whatever is held in an overhead arc.
            if (DesktopSwing && m.leftButton.wasPressedThisFrame && swing >= 1) swing = 0;
            swing = Mathf.Min(1, swing + Time.unscaledDeltaTime / 0.42f);
            float a = swing < 0.3f ? Mathf.Lerp(-62, -108, swing / 0.3f) : swing < 0.62f ? Mathf.Lerp(-108, 38, (swing - 0.3f) / 0.32f) : Mathf.Lerp(38, -62, (swing - 0.62f) / 0.38f);
            h.Grip.localPosition = c.localPosition + c.localRotation * new Vector3(0.24f, -0.30f, 0.52f);
            h.Grip.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(a, -4, 0);
        }

        // ---------------------------------------------------------------- helpers
        public void ShowLaser(Hand h, bool on, float length)
        {
            h.Laser.enabled = on && IsVr;
            if (!h.Laser.enabled) return;
            Ray r = h.AimRay;
            h.Laser.SetPosition(0, r.origin + r.direction * 0.03f);
            h.Laser.SetPosition(1, r.GetPoint(length));
        }

        /// <summary>Moves the player so their head is above `feet`, facing `look`.</summary>
        public void PlaceAt(Vector3 feet, Vector3 look)
        {
            look.y = 0;
            if (!IsVr) { yaw = 0; Head.transform.localPosition = new Vector3(0, DesktopEyeHeight, 0); Head.transform.localRotation = Quaternion.Euler(pitch, 0, 0); }
            Vector3 flat = Head.transform.localRotation * Vector3.forward; flat.y = 0;
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
            transform.rotation = Quaternion.LookRotation(look) * Quaternion.Inverse(Quaternion.LookRotation(flat));
            Vector3 head = transform.rotation * Head.transform.localPosition;
            transform.position = feet - new Vector3(head.x, 0, head.z);
            foreach (Hand h in Hands) h.ForgetMotion();
        }

        public void SetPitch(float p) { pitch = p; if (!IsVr) { Head.transform.localRotation = Quaternion.Euler(pitch, yaw, 0); Head.fieldOfView = WideView; } }

        /// <summary>Turns the player on the spot.</summary>
        public void Turn(float degrees)
        {
            transform.RotateAround(Head.transform.position, Vector3.up, degrees);
            foreach (Hand h in Hands) h.ForgetMotion();
        }

        /// <summary>Narrows the view in a headset while it is being moved by the stick.</summary>
        public void Comfort(bool moving) { tunnelGoal = moving && IsVr ? 1 : 0; }

        public void Fade(bool toBlack) { fadeGoal = toBlack ? 1 : 0; }
        public bool Fading { get { return fadeNow != fadeGoal; } }
        /// <summary>The picture is fully visible, so the player can act.</summary>
        public bool Clear { get { return fadeNow == 0 && fadeGoal == 0; } }
        void ApplyFade() { fade.color = new Color(0, 0, 0, fadeNow); }
    }
}
