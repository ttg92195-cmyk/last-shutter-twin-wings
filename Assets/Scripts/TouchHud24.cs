// Native Android counterpart of the WebGL phone shell: touch.js v19-v23 (stick,
// look, context pills, tools tray), world-tap21.js (world tap lane) and the DOM
// objective header (mobile-ui19.js). Local input and presentation only.
// The MobileInput19 bit contract, TouchFrame21 semantics and the mode/flags
// context protocol are preserved exactly, so every existing gameplay consumer
// (SlicePlayer, SliceDemo, CoopRescue, MissingGuard17, SoloRoutePresentation23)
// runs unchanged on a native build.
using System.Collections.Generic;
using UnityEngine;

namespace LastShutter
{
    internal sealed class TouchHud24 : MonoBehaviour
    {
        static TouchHud24 self;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!self && MobileViewport19.Active)
            {
                var go = new GameObject("TouchHud24");
                DontDestroyOnLoad(go);
                self = go.AddComponent<TouchHud24>();
            }
#endif
        }

        void OnDestroy()
        {
            if (self == this) self = null;
        }

        // ---- key bits: exact mirror of MobileInput19.Bit() / touch.js ----
        const int BitE = 1 << 0, BitI = 1 << 1, BitF = 1 << 2, BitShift = 1 << 3, BitJ = 1 << 4,
            BitM = 1 << 5, BitP = 1 << 6, BitG = 1 << 7, BitX = 1 << 8, BitB = 1 << 9,
            BitQ = 1 << 10, BitR = 1 << 11, BitT = 1 << 12, BitSpace = 1 << 13,
            Bit1 = 1 << 14, Bit2 = 1 << 15, Bit3 = 1 << 16, Bit4 = 1 << 17,
            BitLeft = 1 << 18, BitRight = 1 << 19, BitLBracket = 1 << 20, BitRBracket = 1 << 21,
            BitTab = 1 << 22, BitEnter = 1 << 23, BitEscape = 1 << 24, BitV = 1 << 25,
            BitH = 1 << 26, BitN = 1 << 27, BitC = 1 << 28, BitLeave = 1 << 29;

        static int Bit24(string key)
        {
            switch (key)
            {
                case "E": return BitE; case "I": return BitI; case "F": return BitF; case "Shift": return BitShift;
                case "J": return BitJ; case "M": return BitM; case "P": return BitP; case "G": return BitG;
                case "X": return BitX; case "B": return BitB; case "Q": return BitQ; case "R": return BitR;
                case "T": return BitT; case "Space": return BitSpace; case "1": return Bit1; case "2": return Bit2;
                case "3": return Bit3; case "4": return Bit4; case "Left": return BitLeft; case "Right": return BitRight;
                case "[": return BitLBracket; case "]": return BitRBracket; case "Tab": return BitTab;
                case "Enter": return BitEnter; case "Escape": return BitEscape; case "V": return BitV;
                case "H": return BitH; case "N": return BitN; case "C": return BitC; case "Leave": return BitLeave;
                default: return 0;
            }
        }

        // ---- sampled frame (touch.js snapshot semantics) ----
        bool playing;                 // false while the lobby sheet owns the screen
        int mode, flags;
        bool expanded;                // tools tray open
        int held, down;               // bitmasks; down/deltas drained once per Unity frame
        float mx, mz, dyaw, dpitch;
        bool sprint;                  // Shift is a toggle, cleared when the stick is released
        double leaveConfirmUntil;
        bool dirty = true;
        bool builtBM;

        sealed class Button
        {
            public string key, label;
            public int bit;
            public bool toggleSprint, confirmLeave;
            public int touch = -1;
            public Rect rect;
            public bool accent;       // false = dock (gold), true = tray (tide)
        }
        readonly List<Button> dock = new List<Button>(8);
        readonly List<Button> tray = new List<Button>(8);
        Button tools, ghost;
        bool ghostVisible;
        string tipText;
        Rect stickRect, headerRect, routePanelRect, routePillRect, tipRect;
        bool routePillOpen;
        string routePillLabel;

        // ---- pointer routing ----
        int stickId = -1, lookId = -1, routeTap = -1;
        float lookGain = 1f;
        Vector2 lookLast, stickOffset;

        // ---- world tap (world-tap21.js mirror) ----
        int tapPid = -1, tapSerial;
        Vector2 tapOrigin, tapNow, tapPoint;
        float tapStart;
        long tapPendingUntil;
        const float TapHoldSeconds = .23f;
        const float TapSlopPixels = 9f;
        const long TapAgeMs = 900;

        // ---- objective header + route notes caches ----
        static string objTask = "", objMeta = "";
        static float objStamina;
        static int routeStatus;
        static string routePlace = "", routeLead = "", routeDetail = "", routeTrip = "";
        static bool routeCommandQueued;

        // ---- presentation ----
        GUIStyle pillStyle, tipStyle, taskStyle, metaStyle, routeTitleStyle, routeBodyStyle;
        static Texture2D white, circle;

        internal static Texture2D White()
        {
            if (white) return white;
            white = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var fill = new Color(1f, 1f, 1f, 1f);
            for (int i = 0; i < 16; i++) white.SetPixel(i & 3, i >> 2, fill);
            white.Apply(false, true);
            white.hideFlags = HideFlags.HideAndDontSave;
            return white;
        }

        static Texture2D Circle()
        {
            if (circle) return circle;
            const int size = 128;
            circle = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float r = size * .5f - 1f, c = size * .5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(c, c));
                    float a = d <= r - 1.5f ? 1f : d <= r ? (r - d) / 1.5f : 0f;
                    circle.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            circle.Apply(false, true);
            circle.hideFlags = HideFlags.HideAndDontSave;
            return circle;
        }

        static readonly Color Ink24 = new Color(.04f, .05f, .06f, .62f);
        static readonly Color Card24 = new Color(.05f, .06f, .07f, .82f);
        static readonly Color Paper24 = new Color(.95f, .92f, .85f, .96f);
        static readonly Color Tide24 = new Color(.16f, .55f, .52f, .96f);
        static readonly Color Gold24 = new Color(.85f, .64f, .22f, .96f);
        static readonly Color Danger24 = new Color(.72f, .12f, .07f, .96f);

        // ---- public bridge used by the existing consumers ----

        internal static void SetObjective(string task, string meta, float stamina)
        {
            objTask = task ?? "";
            objMeta = meta ?? "";
            objStamina = Mathf.Clamp01(stamina);
        }

        internal static void RouteView(int status, string place, string lead, string detail, string trip)
        {
            routeStatus = status;
            routePlace = place ?? "";
            routeLead = lead ?? "";
            routeDetail = detail ?? "";
            routeTrip = trip ?? "";
        }

        internal static bool TakeRouteCommand()
        {
            bool queued = routeCommandQueued;
            routeCommandQueued = false;
            return queued;
        }

        internal static void InvalidateLabels()
        {
            if (self) self.dirty = true;
        }

        internal static void SetView(int newMode, int newFlags)
        {
            var s = self;
            if (!s) return;
            if (newMode < 0) newMode = 0;
            if (newFlags < 0) newFlags = 0;
            if (newMode == s.mode && newFlags == s.flags) return;
            // Crossing a mode boundary must not carry a held action into the next view.
            if (newMode != s.mode || ((newFlags ^ s.flags) & 64) != 0)
            {
                s.ResetTouches();
                s.expanded = false;
            }
            s.mode = newMode;
            s.flags = newFlags;
            s.dirty = true;
        }

        internal static void Sample(out bool enabled, out int heldBits, out int downBits,
            out float x, out float z, out float yaw, out float pitch)
        {
            var s = self;
            if (!s)
            {
                enabled = false; heldBits = downBits = 0; x = z = yaw = pitch = 0f;
                return;
            }
            bool live = s.playing;
            enabled = true;
            heldBits = live ? s.held : 0;
            downBits = live ? s.down : 0;
            x = live ? s.mx : 0f;
            z = live ? s.mz : 0f;
            yaw = live ? s.dyaw : 0f;
            pitch = live ? s.dpitch : 0f;
            s.down = 0;
            s.dyaw = 0f;
            s.dpitch = 0f;
        }

        internal static void TapSample(out int state, out int gesture, out float x, out float y)
        {
            var s = self;
            state = 0; gesture = 0; x = 0f; y = 0f;
            if (!s || !s.playing) return;
            // Mirror live(): only the travel play view accepts world taps.
            bool live = s.mode == 2 && (s.flags & 64) == 0 && !s.expanded;
            if (!live) { s.tapPid = -1; s.tapPendingUntil = 0; return; }
            if (s.tapPid < 0 && s.tapPendingUntil <= 0) return;
            gesture = s.tapSerial;
            long now = (long)(Time.unscaledTime * 1000d);
            if (s.tapPendingUntil > 0)
            {
                if (now <= s.tapPendingUntil)
                {
                    state = 1;
                    x = s.tapPoint.x;
                    y = s.tapPoint.y;
                }
                s.tapPendingUntil = 0;
            }
            else
            {
                x = s.tapNow.x / Screen.width;
                y = 1f - s.tapNow.y / Screen.height;
                state = Time.unscaledTime - s.tapStart >= TapHoldSeconds ? 2 : 3;
            }
        }

        // ---- lifecycle ----

        void Update()
        {
            bool lobby = CoopNetClient.AndroidLobbyVisible;
            if (playing == lobby)
            {
                playing = !lobby;
                if (!playing) { ResetTouches(); expanded = false; }
                dirty = true;
            }
            if (L10n.BM != builtBM) dirty = true;
            if (dirty) { BuildButtons(); dirty = false; }
            ComputeRects();
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                switch (t.phase)
                {
                    case TouchPhase.Began: BeginTouch(t); break;
                    case TouchPhase.Moved:
                    case TouchPhase.Stationary: MoveTouch(t); break;
                    case TouchPhase.Ended: EndTouch(t, false); break;
                    case TouchPhase.Canceled: EndTouch(t, true); break;
                }
            }
        }

        void ResetTouches()
        {
            stickId = lookId = tapPid = -1;
            mx = mz = dyaw = dpitch = 0f;
            held = down = 0;
            sprint = false;
            leaveConfirmUntil = 0;
            tapPendingUntil = 0;
            routeTap = -1;
            stickOffset = Vector2.zero;
            for (int i = 0; i < dock.Count; i++) dock[i].touch = -1;
            for (int i = 0; i < tray.Count; i++) tray[i].touch = -1;
            if (tools != null) tools.touch = -1;
            if (ghost != null) ghost.touch = -1;
        }

        Button Make(string key, string en, string ms, bool trayButton, bool toggleSprint = false, bool confirmLeave = false)
        {
            return new Button
            {
                key = key,
                label = L10n.BM && !string.IsNullOrEmpty(ms) ? ms : en,
                bit = Bit24(key),
                toggleSprint = toggleSprint,
                confirmLeave = confirmLeave,
                accent = trayButton
            };
        }

        // Faithful port of touch.js sets(): the context pill list per mode/flags.
        void BuildButtons()
        {
            builtBM = L10n.BM;
            dock.Clear();
            tray.Clear();
            tools = null;
            ghost = null;
            ghostVisible = false;
            tipText = null;
            bool paired = (flags & 1) != 0;
            bool host = (flags & 2) != 0;
            bool leaving = Time.unscaledTime * 1000d < leaveConfirmUntil;
            switch (mode)
            {
                case 1:
                    dock.Add(Make("Enter", "Begin shift", "Mula syif", false));
                    if ((flags & 4) != 0) dock.Add(Make("N", "Night shift", "Syif malam", false));
                    tray.Add(Make("V", "Sound", "Bunyi", true));
                    tray.Add(Make("H", "Motion", "Gerakan", true));
                    break;
                case 2:
                    dock.Add(Make("I", "Inspect", "Periksa", false));
                    dock.Add(Make("F", "Light", "Suluh", false));
                    dock.Add(Make("Shift", "Run", "Lari", false, true));
                    tray.Add(Make("E", "Use", "Guna", true));
                    tray.Add(Make("M", "Map", "Peta", true));
                    tray.Add(Make("J", "Journal", "Jurnal", true));
                    tray.Add(Make("P", "Pause", "Jeda", true));
                    tray.Add(Make("Tab", "Next page", "Hal. berikut", true));
                    if (paired)
                    {
                        tray.Add(Make("G", "Pin", "Tanda", true));
                        tray.Add(Make("X", "Ghost here", "Hantu di sini", true));
                        tray.Add(Make("B", "Stay back", "Jangan dekat", true));
                        tray.Add(Make("Q", "Route", "Laluan", true));
                        tray.Add(Make("T", "Radio lure", "Umpan radio", true));
                        tray.Add(Make("Space", "Call out", "Beritahu", true));
                    }
                    if ((flags & 128) != 0)
                    {
                        dock.Clear();
                        dock.Add(Make("E", "Use", "Guna", false));
                        dock.Add(Make("1", "1", null, false));
                        dock.Add(Make("2", "2", null, false));
                        dock.Add(Make("3", "3", null, false));
                        if (paired) dock.Add(Make("4", "4", null, false));
                        tray.Insert(0, Make("I", "Inspect", "Periksa", true));
                        tray.Insert(1, Make("F", "Light", "Suluh", true));
                        tray.Insert(2, Make("Shift", "Run", "Lari", true, true));
                    }
                    if ((flags & 256) != 0)
                    {
                        dock.Clear();
                        dock.Add(Make("I", "Inspect", "Periksa", false));
                        dock.Add(Make("[", "\u25c0 Claim", "\u25c0 Tuntutan", false));
                        dock.Add(Make("]", "Claim \u25b6", "Tuntutan \u25b6", false));
                        dock.Add(Make("E", "Use", "Guna", false));
                        tray.Insert(0, Make("F", "Light", "Suluh", true));
                        tray.Insert(1, Make("Shift", "Run", "Lari", true, true));
                    }
                    if ((flags & 64) != 0)
                    {
                        dock.Clear();
                        dock.Add(Make("I", "Close notes", "Tutup nota", false));
                        dock.Add(Make("Tab", "Next page", "Hal. berikut", false));
                        tray.Clear();
                        tray.Add(Make("M", "Map", "Peta", true));
                        tray.Add(Make("J", "Journal", "Jurnal", true));
                        tray.Add(Make("P", "Pause", "Jeda", true));
                    }
                    break;
                case 3:
                    dock.Add(Make("Left", "Back", "Sebelum", false));
                    dock.Add(Make("Right", "Next", "Seterus", false));
                    dock.Add(Make("R", "Radio", "Radio", false));
                    dock.Add(Make("E", "Exit CCTV", "Keluar CCTV", false));
                    tray.Add(Make("I", "Inspect", "Periksa", true));
                    if (paired)
                    {
                        tray.Add(Make("Space", "Call code", "Sebut kod", true));
                        tray.Add(Make("X", "Ghost here", "Hantu di sini", true));
                        tray.Add(Make("B", "Stay back", "Jangan dekat", true));
                    }
                    break;
                case 4:
                    dock.Add(Make("M", "Close map", "Tutup peta", false));
                    if (paired) dock.Add(Make("Q", "Route", "Laluan", false));
                    tray.Add(Make("P", "Pause", "Jeda", true));
                    break;
                case 5:
                    dock.Add(Make("Left", "Back", "Sebelum", false));
                    dock.Add(Make("Right", "Next", "Seterus", false));
                    dock.Add(Make("J", "Close file", "Tutup fail", false));
                    tray.Add(Make("P", "Pause", "Jeda", true));
                    break;
                case 6:
                    dock.Add(Make("Enter", "Resume game", "Sambung permainan", false));
                    dock.Add(Make("V", (flags & 512) != 0 ? "Sound: off" : "Sound: on",
                        (flags & 512) != 0 ? "Bunyi: mati" : "Bunyi: hidup", false));
                    dock.Add(Make("H", (flags & 1024) != 0 ? "Motion: reduced" : "Motion: normal",
                        (flags & 1024) != 0 ? "Gerakan: kurang" : "Gerakan: biasa", false));
                    if (paired) dock.Add(Make("Leave", leaving ? "Confirm leave" : "Leave room",
                        leaving ? "Sahkan keluar" : "Keluar bilik", false, false, true));
                    else if ((flags & 32) != 0) dock.Add(Make("R", "Restart practice", "Ulang latihan", false));
                    break;
                case 7:
                    dock.Add(Make("Space", "Knock", "Ketuk", false));
                    dock.Add(Make("R", "All clear", "Selamat", false));
                    dock.Add(Make("M", "Map", "Peta", false));
                    tray.Add(Make("X", "Ghost here", "Hantu di sini", true));
                    tray.Add(Make("B", "Stay back", "Jangan dekat", true));
                    tray.Add(Make("P", "Pause", "Jeda", true));
                    break;
                case 8:
                    dock.Add(Make("Space", "Skip scene", "Langkau", false));
                    break;
                case 9:
                    if (paired)
                    {
                        if (host) dock.Add(Make("R", "Rematch", "Main lagi", false));
                        dock.Add(Make("Escape", "Leave", "Keluar", false));
                    }
                    else
                    {
                        dock.Add(Make("R", "Restart", "Mula semula", false));
                        if ((flags & 8) != 0) dock.Add(Make("C", "Retry", "Cuba lagi", false));
                    }
                    if ((flags & 16) != 0) dock.Add(Make("J", "Visitor File", "Fail Pelawat", false));
                    break;
                case 10:
                    dock.Add(Make("Space", "Skip", "Langkau", false));
                    dock.Add(Make("P", "Pause / play", "Jeda / main", false));
                    dock.Add(Make("Enter", "Continue", "Teruskan", false));
                    break;
                case 11:
                    dock.Add(Make("E", "Leave locker", "Keluar loker", false));
                    dock.Add(Make("P", "Pause", "Jeda", false));
                    if (paired)
                    {
                        tray.Add(Make("X", "Ghost here", "Hantu di sini", true));
                        tray.Add(Make("B", "Stay back", "Jangan dekat", true));
                    }
                    break;
            }
            tools = new Button { key = null, label = L10n.BM ? (expanded ? "Tutup \u00d7" : "Alat") : (expanded ? "Close \u00d7" : "Tools") };
            bool canMark = paired && ((mode == 2 && (flags & 64) == 0) || mode == 3 || mode == 7 || mode == 11);
            ghostVisible = canMark && !expanded;
            if (canMark) ghost = new Button { key = "X", label = L10n.BM ? "Tanda hantu" : "Mark ghost" };
            bool travel = mode == 2 && (flags & 64) == 0;
            tipText = travel ? (L10n.BM ? "KETIK BARANG \u00b7 LERET UNTUK LIHAT" : "TAP AN ITEM \u00b7 DRAG TO LOOK") : null;
            // Route notes toggle (the desktop [Q] pill; the DOM panel owns it in the browser).
            routePillOpen = mode == 4 && routeStatus > 0;
            routePillLabel = routeStatus == 2
                ? (L10n.BM ? "[Q]  Kembali ke peta" : "[Q]  Back to map")
                : (L10n.BM ? "[Q]  Nota rondaan" : "[Q]  Field notes");
        }

        void ComputeRects()
        {
            float w = Screen.width, h = Screen.height;
            float u = Mathf.Min(w / 640f, h / 355f);
            Rect sa = Screen.safeArea;
            float mR = Mathf.Max(14f * u, w - sa.xMax + 10f * u);
            float mB = Mathf.Max(14f * u, h - sa.yMax + 10f * u);
            float mL = Mathf.Max(14f * u, sa.xMin + 10f * u);
            float bw = 178f * u, bh = 54f * u, gap = 10f * u;

            tools.rect = new Rect(w - mR - bw, h - mB - bh, bw, bh);
            float y = tools.rect.yMin - gap;
            for (int i = 0; i < dock.Count; i++)
            {
                dock[i].rect = new Rect(w - mR - bw, y - bh, bw, bh);
                y = dock[i].rect.yMin - gap;
            }
            if (expanded)
                for (int i = 0; i < tray.Count; i++)
                {
                    tray[i].rect = new Rect(w - mR - bw, y - bh, bw, bh);
                    y = tray[i].rect.yMin - gap;
                }
            if (ghost != null) ghost.rect = new Rect(w - mR - bw, y - bh, bw, bh);

            float stickSize = 118f * u;
            stickRect = new Rect(mL + 12f * u, h - mB - stickSize - 12f * u, stickSize, stickSize);
            headerRect = new Rect(sa.xMin + 12f * u, sa.yMin + 12f * u, sa.width - 24f * u, 54f * u);
            routePanelRect = new Rect(sa.xMin + 12f * u, headerRect.yMax + 10f * u,
                Mathf.Min(sa.width - 24f * u, 640f * u), 236f * u);
            routePillRect = new Rect(sa.xMax - 200f * u, headerRect.yMax + 10f * u, 188f * u, 44f * u);
            tipRect = new Rect(0f, h - mB - 26f * u, w, 22f * u);
        }

        // ---- touch routing ----

        Button HitButton(Vector2 p)
        {
            for (int i = 0; i < dock.Count; i++)
                if (dock[i].touch < 0 && dock[i].rect.Contains(p)) return dock[i];
            if (expanded)
                for (int i = 0; i < tray.Count; i++)
                    if (tray[i].touch < 0 && tray[i].rect.Contains(p)) return tray[i];
            if (tools != null && tools.touch < 0 && tools.rect.Contains(p)) return tools;
            if (ghostVisible && ghost != null && ghost.touch < 0 && ghost.rect.Contains(p)) return ghost;
            return null;
        }

        bool InStick(Vector2 p)
        {
            Vector2 c = stickRect.center;
            return Vector2.Distance(p, c) <= stickRect.width * .58f;
        }

        void BeginTouch(Touch t)
        {
            if (!playing || mode == 0) return;
            Vector2 p = t.position;
            // The map's field-notes pill queues the same command as the [Q] key.
            if (routePillOpen && routeTap < 0 && routePillRect.Contains(p))
            {
                routeTap = t.fingerId;
                routeCommandQueued = true;
                return;
            }
            var b = HitButton(p);
            if (b != null)
            {
                b.touch = t.fingerId;
                if (b == tools)
                {
                    expanded = !expanded;
                    ResetTouches();
                    dirty = true;
                    return;
                }
                if (b.confirmLeave)
                {
                    double now = Time.unscaledTime * 1000d;
                    if (leaveConfirmUntil > now) { down |= BitLeave; leaveConfirmUntil = 0; }
                    else leaveConfirmUntil = now + 2800d;
                }
                else if (b.toggleSprint)
                {
                    sprint = !sprint;
                    if (sprint) { held |= BitShift; down |= BitShift; }
                    else held &= ~BitShift;
                }
                else if (b.bit != 0)
                {
                    held |= b.bit;
                    down |= b.bit;
                }
                return;
            }
            if (stickId < 0 && InStick(p))
            {
                stickId = t.fingerId;
                MoveStick(p);
                return;
            }
            if (lookId < 0)
            {
                lookId = t.fingerId;
                lookGain = 125f / Mathf.Max(320f, Mathf.Min(1000f, Screen.width));
                lookLast = p;
                // The same finger drives the world tap lane (world-tap21.js mirror).
                tapPid = t.fingerId;
                tapOrigin = p;
                tapNow = p;
                tapStart = Time.unscaledTime;
                tapSerial = (tapSerial + 1) & 0x3fffffff;
                if (tapSerial == 0) tapSerial = 1;
            }
        }

        void MoveStick(Vector2 p)
        {
            Vector2 c = stickRect.center;
            Vector2 v = (p - c) / (stickRect.width * .5f);
            float m = v.magnitude;
            if (m > 1f) { v /= m; m = 1f; }
            float gain = m < .105f ? 0f : (m - .105f) / (.895f * Mathf.Max(.0001f, m));
            mx = v.x * gain;
            mz = v.y * gain;   // Unity y grows upward; the DOM negates its downward y.
            stickOffset = v * (stickRect.width * .5f) * .56f;
        }

        void MoveTouch(Touch t)
        {
            Vector2 p = t.position;
            if (t.fingerId == stickId) { MoveStick(p); return; }
            if (t.fingerId == lookId)
            {
                dyaw += (p.x - lookLast.x) * lookGain;
                dpitch += (lookLast.y - p.y) * lookGain;   // DOM clientY grows downward.
                lookLast = p;
                if (tapPid == t.fingerId && (p - tapOrigin).magnitude > TapSlopPixels) tapPid = -1;
            }
        }

        void EndTouch(Touch t, bool cancelled)
        {
            if (t.fingerId == routeTap) routeTap = -1;
            var b = FindByTouch(t.fingerId);
            if (b != null)
            {
                b.touch = -1;
                if (!b.toggleSprint && !b.confirmLeave)
                {
                    held &= ~b.bit;
                    if (cancelled) down &= ~b.bit;
                }
                return;
            }
            if (t.fingerId == stickId)
            {
                stickId = -1;
                mx = mz = 0f;
                stickOffset = Vector2.zero;
                sprint = false;
                held &= ~BitShift;
                return;
            }
            if (t.fingerId == lookId)
            {
                if (!cancelled)
                {
                    dyaw += (t.position.x - lookLast.x) * lookGain;
                    dpitch += (lookLast.y - t.position.y) * lookGain;
                }
                else dyaw = dpitch = 0f;
                lookId = -1;
                if (tapPid == t.fingerId)
                {
                    if (!cancelled)
                    {
                        tapPoint.x = t.position.x / Screen.width;
                        tapPoint.y = 1f - t.position.y / Screen.height;
                        tapPendingUntil = (long)(Time.unscaledTime * 1000d) + TapAgeMs;
                    }
                    tapPid = -1;
                }
            }
        }

        Button FindByTouch(int fingerId)
        {
            for (int i = 0; i < dock.Count; i++) if (dock[i].touch == fingerId) return dock[i];
            if (expanded)
                for (int i = 0; i < tray.Count; i++) if (tray[i].touch == fingerId) return tray[i];
            if (tools != null && tools.touch == fingerId) return tools;
            if (ghost != null && ghost.touch == fingerId) return ghost;
            return null;
        }

        // ---- drawing ----

        void EnsureStyles()
        {
            if (pillStyle != null) return;
            pillStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false, clipping = TextClipping.Clip };
            tipStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
            taskStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, richText = false, clipping = TextClipping.Clip };
            metaStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, richText = false, clipping = TextClipping.Clip };
            routeTitleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, richText = false };
            routeBodyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = true, richText = false };
        }

        static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, White(), ScaleMode.StretchToFill);
            GUI.color = Color.white;
        }

        void DrawPill(Button b, Color accent)
        {
            bool pressed = b.touch >= 0 || (b.toggleSprint && sprint);
            WorldHudMask21.Paint(b.rect);
            Fill(b.rect, pressed ? Gold24 : Card24);
            Fill(new Rect(b.rect.x, b.rect.y, 2.5f * Mathf.Max(1f, b.rect.height * .05f), b.rect.height), pressed ? Paper24 : accent);
            pillStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(b.rect.height * .30f));
            pillStyle.normal.textColor = pressed ? Ink24 : Paper24;
            var rect = new Rect(b.rect.x + 8f, b.rect.y, b.rect.width - 16f, b.rect.height);
            GUI.Label(rect, new GUIContent(b.label), pillStyle);
        }

        void DrawHeader()
        {
            float u = Mathf.Min(Screen.width / 640f, Screen.height / 355f);
            WorldHudMask21.Paint(headerRect);
            Fill(headerRect, Card24);
            Fill(new Rect(headerRect.x, headerRect.y, 3f * u, headerRect.height), Tide24);
            taskStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(15f * u));
            taskStyle.normal.textColor = Paper24;
            float metaW = Mathf.Min(230f * u, headerRect.width * .42f);
            var taskRect = new Rect(headerRect.x + 10f * u, headerRect.y, headerRect.width - metaW - 20f * u, headerRect.height);
            GUI.Label(taskRect, new GUIContent(objTask), taskStyle);
            metaStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * u));
            metaStyle.normal.textColor = Gold24;
            GUI.Label(new Rect(headerRect.xMax - metaW - 8f * u, headerRect.y + 6f * u, metaW, headerRect.height - 12f * u), new GUIContent(objMeta), metaStyle);
            Fill(new Rect(headerRect.x, headerRect.yMax - 2.5f * u, headerRect.width * objStamina, 2.5f * u), Tide24);
        }

        void DrawStick()
        {
            float u = Mathf.Min(Screen.width / 640f, Screen.height / 355f);
            GUI.color = new Color(.3f, .34f, .36f, .5f);
            GUI.DrawTexture(stickRect, Circle(), ScaleMode.StretchToFill);
            GUI.color = Color.white;
            Vector2 c = stickRect.center + stickOffset;
            float nub = 50f * u;
            GUI.color = new Color(.95f, .92f, .85f, .75f);
            GUI.DrawTexture(new Rect(c.x - nub * .5f, c.y - nub * .5f, nub, nub), Circle(), ScaleMode.StretchToFill);
            GUI.color = Color.white;
            tipStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * u));
            tipStyle.normal.textColor = new Color(.95f, .92f, .85f, .55f);
            GUI.Label(tipRect, new GUIContent(tipText), tipStyle);
        }

        void DrawRoutePanel()
        {
            float u = Mathf.Min(Screen.width / 640f, Screen.height / 355f);
            if (routeStatus == 2)
            {
                WorldHudMask21.Paint(routePanelRect);
                Fill(routePanelRect, Card24);
                Fill(new Rect(routePanelRect.x, routePanelRect.y, routePanelRect.width, 3f * u), Tide24);
                float x = routePanelRect.x + 14f * u;
                float width = routePanelRect.width - 28f * u;
                float y = routePanelRect.y + 12f * u;
                routeTitleStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(14f * u));
                routeTitleStyle.normal.textColor = Tide24;
                GUI.Label(new Rect(x, y, width, 22f * u),
                    new GUIContent(L10n.BM ? "SOLO  /  NOTA RONDAAN" : "SOLO  /  FIELD NOTES"), routeTitleStyle);
                y += 26f * u;
                routeBodyStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(17f * u));
                routeBodyStyle.normal.textColor = Gold24;
                GUI.Label(new Rect(x, y, width, 40f * u), new GUIContent(routePlace), routeBodyStyle);
                y += 42f * u;
                routeBodyStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(14f * u));
                routeBodyStyle.normal.textColor = Paper24;
                GUI.Label(new Rect(x, y, width, 58f * u), new GUIContent(routeLead), routeBodyStyle);
                y += 60f * u;
                if (!string.IsNullOrEmpty(routeDetail))
                {
                    GUI.Label(new Rect(x, y, width, 58f * u), new GUIContent(routeDetail), routeBodyStyle);
                    y += 60f * u;
                }
                if (!string.IsNullOrEmpty(routeTrip))
                {
                    routeBodyStyle.normal.textColor = Gold24;
                    GUI.Label(new Rect(x, y, width, 40f * u), new GUIContent(routeTrip), routeBodyStyle);
                }
            }
            WorldHudMask21.Paint(routePillRect);
            Fill(routePillRect, Card24);
            Fill(new Rect(routePillRect.x, routePillRect.y, 3f * u, routePillRect.height), Tide24);
            pillStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(13f * u));
            pillStyle.normal.textColor = Paper24;
            GUI.Label(new Rect(routePillRect.x + 8f, routePillRect.y, routePillRect.width - 16f, routePillRect.height),
                new GUIContent(routePillLabel), pillStyle);
        }

        void OnGUI()
        {
            if (!playing || mode == 0) return;
            EnsureStyles();
            bool travel = mode == 2 && (flags & 64) == 0;
            if (travel) DrawStick();
            bool showHeader = mode == 2 || mode == 3 || mode == 4 || mode == 5 || mode == 7 || mode == 11;
            if (showHeader && !string.IsNullOrEmpty(objTask)) DrawHeader();
            if (routePillOpen) DrawRoutePanel();
            for (int i = 0; i < dock.Count; i++) DrawPill(dock[i], Gold24);
            if (expanded)
                for (int i = 0; i < tray.Count; i++) DrawPill(tray[i], Tide24);
            DrawPill(tools, Tide24);
            if (ghostVisible && ghost != null) DrawPill(ghost, Danger24);
        }
    }
}
