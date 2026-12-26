using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
#if UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace LastShutter
{
    // One socket survives a rematch. A scene, its player, both avatar models and
    // its listeners never do. Only this object speaks the room control protocol.
    [Preserve, DefaultExecutionOrder(-450)]
    public sealed class CoopNetClient : MonoBehaviour
    {
        static CoopNetClient self;
        public static bool Active => self && self.active;
        public static bool Host => self && self.host;
        public static int Seed => self ? self.seed : 0;
        public static string Room => self ? self.room : "";
        public static string LocalCharacter => self ? self.CharacterFor(self.host) : "male";
        public static string RemoteCharacter => self ? self.CharacterFor(!self.host) : "male";
        public static string LocalName => self ? self.NameFor(self.host) : L10n.T("Guard 1", "Pengawal 1");
        public static string RemoteName => self ? self.NameFor(!self.host) : L10n.T("Guard 2", "Pengawal 2");
        public static bool AllowGameplay => !self || self.active || !self.inLobby;
        // The native Android lobby sheet owns this; the browser page and the
        // editor test panel manage their own lobby visibility.
        internal static bool AndroidLobbyVisible
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return !self || self.lobbyWanted;
#else
                return false;
#endif
            }
        }
        public static RemoteGuardAvatar Peer => self ? self.peer : null;
        internal static RemoteGuardAvatar LocalBody => self ? self.localGuard : null;
        public static event Action Started, Stopped, SyncRequired;
        public static event Action<bool> LinkChanged;
        public static bool LinkHeld => Active && self.held;
        public static event Action<string> Received;
        public static bool IsConnected => self && self.connected;

        // The relay serializes one, and only one, payload object per RELAY frame.
        [Serializable] sealed class Session
        {
            public string role = "", room = "", ws = "";
            public Profile profile = null;
        }
        [Serializable] sealed class Profile
        {
            public string name = "", character = "male";
        }
        [Serializable] sealed class RoomProfiles
        {
            public Profile host = null, guest = null;
        }
        // Bump together with public/lobby.js and server/relay.js on incompatible updates.
        const int RoomBuild = 22;
        const string ReloadShift = "Game versions don’t match. Reload both tabs and create a new shift.";
        [Serializable] sealed class CheckIn
        {
            public string type;
            public string code;
            public Profile profile;
            public int build = RoomBuild;
#if UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
            // WebGL adds the independently loaded lobby revision in the browser.
            public int lobbyBuild = RoomBuild;
#endif
        }
        [Serializable] sealed class ProfileUpdate
        {
            public string type = "SET_PROFILE", name = "", character = "male";
        }
        [Serializable] sealed class Envelope
        {
            public string type = "", role = "", code = "", reason = "", message = "";
            public int seed = 0, generation = 0, build = 0;
        }
        [Serializable] sealed class Header
        {
            public string type = "";
            public int seq = 0, rev = 0;
        }
        [Serializable] sealed class Pose
        {
            public string type = "P";
            public int seq, flags;
            public float x, y, z, yaw, pitch;
        }

        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        const string MutedPref = "LastShutter.AudioMuted";
        const string EndingsPref = "LastShutter.Endings.v1";
        readonly Queue<string> inbox = new Queue<string>();
        readonly Pose local = new Pose();
        Profile requested;
        RoomProfiles roster;
        string room = "", endpoint = "", closeReason, pendingSession;
        bool host, active, connected, connecting, inLobby, solo, reloading, rematchPending, startPending;
        int seed, lastPose, lastGhost, lastAction, lastEvent;
        double nextPose, lastHeard;
        RemoteGuardAvatar peer, localGuard;
        AudioSource mimic;
        AudioClip knock, foot;
        int mimicCount;
        bool hasPose, held, savedAudioPause;
        static bool pointer;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void LSNet_Connect(string url);
        [DllImport("__Internal")] static extern void LSNet_Send(string text);
        [DllImport("__Internal")] static extern void LSNet_Close();
        [DllImport("__Internal")] static extern void LSNet_State(string kind, string value);
        [DllImport("__Internal")] static extern int LSNet_HasLobby();
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            self = null;
            pointer = false;
            Started = Stopped = SyncRequired = null;
            LinkChanged = null;
            Received = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_WEBGL || UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
            if (!self && UnityEngine.Object.FindAnyObjectByType<SliceDemo>())
                new GameObject("LastShutterNet").AddComponent<CoopNetClient>();
#endif
        }

        void Awake()
        {
            if (self && self != this) { Destroy(gameObject); return; }
            self = this;
            DontDestroyOnLoad(gameObject);
#if UNITY_WEBGL && !UNITY_EDITOR
            inLobby = LSNet_HasLobby() != 0;
            Application.runInBackground = true;
#elif UNITY_ANDROID && !UNITY_EDITOR
            // No DOM lobby: the in-app sheet owns the room state from launch.
            inLobby = true;
            lobbyWanted = true;
            androidName = PlayerPrefs.GetString("LastShutter.Name.v1", "");
            androidFemale = PlayerPrefs.GetString("LastShutter.Character.v1", "male") == "female";
            androidEndpoint = PlayerPrefs.GetString("LastShutter.Endpoint.v1", DefaultEndpoint);
            Application.runInBackground = true;
#endif
        }

        void Start()
        {
            if (self == this) State("boot");
        }

        void State(string kind, string value = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            LSNet_State(kind, value);
#elif UNITY_EDITOR
            if (kind != "pointer" && kind != "boot")
            {
                editorStatus = kind == "left" ? value : kind + "  " + value;
                editorLobby = kind != "playing" && kind != "solo";
                if (kind == "left") editorLobby = inLobby = true;
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            // Drive the in-app lobby sheet with the same state kinds the DOM lobby receives.
            switch (kind)
            {
                case "left":
                    lobbyWanted = true;
                    androidNotice = value;
                    break;
                case "solo":
                case "playing":
                    lobbyWanted = false;
                    androidNotice = "";
                    break;
                case "room":
                case "ready":
                    androidRoom = value;
                    androidNotice = "";
                    break;
                case "waiting":
                    androidNotice = "waiting";
                    break;
                case "rematch":
                    lobbyWanted = true;
                    androidNotice = "rematch";
                    break;
            }
#endif
        }

        public static void WantsPointer(bool value)
        {
            pointer = value;
            if (self) self.State("pointer", value ? "on" : "off");
        }

        static bool ValidCode(string code)
        {
            if (code == null || code.Length != 4) return false;
            for (int i = 0; i < 4; ++i) if (Alphabet.IndexOf(code[i]) < 0) return false;
            return true;
        }

        static Profile CleanProfile(Profile profile)
        {
            string name = profile?.name ?? "";
            if (name.Length > 256) name = name.Substring(0, 256);
            var cleaned = new StringBuilder(40);
            bool space = false;
            for (int i = 0; i < name.Length;)
            {
                int width = char.IsSurrogatePair(name, i) ? 2 : 1;
                var category = CharUnicodeInfo.GetUnicodeCategory(name, i);
                char ch = name[i];
                bool valid = category == UnicodeCategory.UppercaseLetter || category == UnicodeCategory.LowercaseLetter ||
                    category == UnicodeCategory.TitlecaseLetter || category == UnicodeCategory.ModifierLetter ||
                    category == UnicodeCategory.OtherLetter || category == UnicodeCategory.DecimalDigitNumber ||
                    category == UnicodeCategory.LetterNumber || category == UnicodeCategory.OtherNumber ||
                    category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark ||
                    category == UnicodeCategory.EnclosingMark || ch == '.' || ch == '_' || ch == '-' || ch == '\'';
                if (cleaned.Length > 0 && (category == UnicodeCategory.SpaceSeparator ||
                    category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator))
                    space = true;
                if (valid)
                {
                    if (space) cleaned.Append(' ');
                    space = false;
                    cleaned.Append(name, i, width);
                }
                i += width;
            }
            name = cleaned.ToString().Normalize(NormalizationForm.FormC);
            int end = 0, count = 0;
            while (end < name.Length && count++ < 24)
                end += char.IsSurrogatePair(name, end) ? 2 : 1;
            return new Profile
            {
                name = name.Substring(0, end).TrimEnd(),
                character = profile?.character == "female" ? "female" : "male"
            };
        }

        Profile ProfileFor(bool isHost)
        {
            var canonical = isHost ? roster?.host : roster?.guest;
            return canonical ?? (isHost == host ? requested : null);
        }

        string CharacterFor(bool isHost) => ProfileFor(isHost)?.character ?? (isHost ? "male" : "female");
        string NameFor(bool isHost)
        {
            string name = ProfileFor(isHost)?.name;
            return !string.IsNullOrEmpty(name) ? name : (isHost ? L10n.T("Guard 1", "Pengawal 1") : L10n.T("Guard 2", "Pengawal 2"));
        }

        void ReadRoomProfiles(string frame)
        {
            if (!ValidCode(room)) return;
            var pair = JsonUtility.FromJson<RoomProfiles>(frame);
            if (pair?.host == null) return;
            roster = new RoomProfiles
            {
                host = CleanProfile(pair.host),
                guest = seed > 0 && pair.guest != null ? CleanProfile(pair.guest) : null
            };
            // Render canonical server profiles as plain text in the wrapper.
            // Keep null seat identity on the wire; some Unity versions inflate
            // null nested serializables to their default field values.
            string guest = roster.guest == null ? "null" : JsonUtility.ToJson(roster.guest);
            State("profiles", "{\"host\":" + JsonUtility.ToJson(roster.host) + ",\"guest\":" + guest + "}");
        }

        [Preserve]
        public void UpdateProfile(string json)
        {
            if (!connected || active || reloading || !ValidCode(room) || json == null || json.Length > 512) return;
            try
            {
                var edited = JsonUtility.FromJson<Profile>(json);
                if (edited == null) return;
                requested = CleanProfile(edited);
                Raw(JsonUtility.ToJson(new ProfileUpdate { name = requested.name, character = requested.character }));
            }
            catch (ArgumentException) { State("profile-error", "BAD_PROFILE"); }
        }


        [Preserve]
        public void InitSession(string json)
        {
            if (reloading) { pendingSession = json; return; }
            if (active || solo || connecting || connected) return;
            Session request;
            try { request = JsonUtility.FromJson<Session>(json); }
            catch (ArgumentException) { State("left", "Invalid session."); return; }
            if (request == null) { State("left", "Invalid session."); return; }
            requested = request.profile == null ? null : CleanProfile(request.profile);
            roster = null;
            if (request.role == "solo")
            {
                inLobby = false;
                solo = true;
                State("solo");
                return;
            }
            host = request.role == "host";
            room = host ? "" : (request.room ?? "").Trim().ToUpperInvariant();
            if (!host && (request.role != "guest" || !ValidCode(room)))
            { State("left", "Invalid invite. Check the four-character room code."); return; }
            if (!Uri.TryCreate(request.ws, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "wss" && uri.Scheme != "ws") || !string.IsNullOrEmpty(uri.UserInfo) ||
                uri.AbsolutePath != "/ws" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            { State("left", "Invalid room address."); return; }
            endpoint = request.ws;
            inLobby = connecting = true;
            closeReason = null;
            lastHeard = Time.realtimeSinceStartupAsDouble;
#if UNITY_WEBGL && !UNITY_EDITOR
            LSNet_Connect(endpoint);
#elif UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
            netSocket = new NativeSocket();
            netSocket.Connect(uri);
#else
            OnNetClose("Online shifts are available on the web.");
#endif
        }

        [Preserve]
        public void OnNetOpen(string unused)
        {
            if (!connecting) return;
            connecting = false;
            connected = true;
            lastHeard = Time.realtimeSinceStartupAsDouble;
            if (requested == null)
            {
                string build = RoomBuild.ToString(CultureInfo.InvariantCulture);
                string stamp = ",\"build\":" + build;
#if UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
                stamp += ",\"lobbyBuild\":" + build;
#endif
                Raw((host ? "{\"type\":\"CREATE_ROOM\"" :
                    "{\"type\":\"JOIN_ROOM\",\"code\":\"" + room + "\"") + stamp + "}");
            }
            else
                Raw(JsonUtility.ToJson(new CheckIn
                {
                    type = host ? "CREATE_ROOM" : "JOIN_ROOM", code = host ? "" : room, profile = requested
                }));
        }

        [Preserve]
        public void OnNetMessage(string message)
        {
            if (!connected || string.IsNullOrEmpty(message)) return;
            lastHeard = Time.realtimeSinceStartupAsDouble;
            if (message.Length > 16384 || inbox.Count >= 512)
            { OnNetClose("The connection fell behind. Rejoin the shift."); return; }
            // Defer scene work out of the WebGL callback and process in order.
            inbox.Enqueue(message);
        }

        [Preserve]
        public void OnNetClose(string reason)
        {
            if (connected || connecting)
                closeReason = string.IsNullOrEmpty(reason) ? "Connection lost." : reason;
        }

        [Preserve]
        public void BeginShift()
        {
            if (!host || !connected || active || reloading || seed <= 0 || startPending) return;
            startPending = true;
            Raw("{\"type\":\"START_SHIFT\",\"seed\":" + seed.ToString(CultureInfo.InvariantCulture) + "}");
        }

        [Preserve] public void ExitSession() => End("");
        public static void Leave() { if (self) self.End(""); }

        public static void Rematch()
        {
            if (!Active || !Host || self.held || self.rematchPending) return;
            self.rematchPending = true;
            self.Raw("{\"type\":\"REMATCH\"}");
        }

        void Raw(string text)
        {
            if (!connected || closeReason != null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            LSNet_Send(text);
#elif UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
            netSocket?.Send(text);
#endif
        }

        // Local WebGL presentation event, never a room packet. Keep the
        // route mask private to this browser. A held link is allowed here:
        // the guest may receive the completed state during resync.
        internal static void RecordEnding(int unlockMask)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!Active || !self.connected || self.solo || self.inLobby ||
                self.reloading || self.closeReason != null) return;
            if (unlockMask == 1 || unlockMask == 2 || unlockMask == 5 || unlockMask == 6 || unlockMask == 8 || unlockMask == 12)
                LSNet_State("ending-earned", unlockMask.ToString(CultureInfo.InvariantCulture));
#elif UNITY_ANDROID && !UNITY_EDITOR
            // The browser lobby keeps this in localStorage; the app stores the same
            // bitmask in PlayerPrefs so the lobby sheet shows identical 0/4 progress.
            if (!Active || !self.connected || self.solo || self.inLobby ||
                self.reloading || self.closeReason != null) return;
            if (unlockMask == 1 || unlockMask == 2 || unlockMask == 5 || unlockMask == 6 || unlockMask == 8 || unlockMask == 12)
            {
                PlayerPrefs.SetInt(EndingsPref, PlayerPrefs.GetInt(EndingsPref, 0) | unlockMask);
                PlayerPrefs.Save();
            }
#endif
        }

        public static void Send(string payloadJson)
        {
            if (!Active || string.IsNullOrEmpty(payloadJson) || payloadJson.Length > 7800) return;
            // Preserve ordering: an immediate guest interaction sees the same pose
            // on the host, even between normal 15 Hz samples.
            if (!Host && self.hasPose) self.FlushPose();
            self.Raw("{\"type\":\"RELAY\",\"payload\":" + payloadJson + "}");
        }

        public static void PublishPose(Vector3 pos, float yaw, float pitch, int flags)
        {
            if (!Active || !InBounds(pos) || !Finite(yaw) || !Finite(pitch)) return;
            var p = self.local;
            p.x = pos.x; p.y = pos.y; p.z = pos.z;
            p.yaw = Mathf.Repeat(yaw, 360f);
            p.pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, pitch), -90f, 90f);
            p.flags = flags & 63;
            self.hasPose = true;
            self.localGuard.Accept(pos, p.yaw, p.pitch, p.flags);
            if (Time.realtimeSinceStartupAsDouble >= self.nextPose) self.FlushPose();
        }

        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        static bool InBounds(Vector3 p) => Mathf.Abs(p.x) <= 300f && Mathf.Abs(p.y) <= 300f && Mathf.Abs(p.z) <= 300f;

        void FlushPose()
        {
            ++local.seq;
            hasPose = false;
            double now = Time.realtimeSinceStartupAsDouble;
            nextPose = Math.Max(now - .033, Math.Min(nextPose, now)) + 1.0 / 15.0;
            Raw("{\"type\":\"RELAY\",\"payload\":" + JsonUtility.ToJson(local) + "}");
        }

        void Relay(string frame)
        {
            if (!active) return;
            int key = frame.IndexOf("\"payload\"", StringComparison.Ordinal);
            int start = key < 0 ? -1 : frame.IndexOf('{', key + 9);
            int end = frame.LastIndexOf('}');
            if (start < 0 || end <= start) throw new ArgumentException("Missing relay payload");
            string payload = frame.Substring(start, end - start);
            var h = JsonUtility.FromJson<Header>(payload);
            switch (h.type)
            {
                case "P":
                    if (h.seq <= lastPose) return;
                    var p = JsonUtility.FromJson<Pose>(payload);
                    var pos = new Vector3(p.x, p.y, p.z);
                    if (!InBounds(pos) || !Finite(p.yaw) || !Finite(p.pitch) || p.flags < 0 || p.flags > 63) return;
                    lastPose = h.seq;
                    peer.Accept(pos, p.yaw, p.pitch, p.flags);
                    return;
                case "G":
                    if (host || h.seq <= lastGhost) return;
                    lastGhost = h.seq; break;
                case "A":
                    if (!host || h.seq <= lastAction) return;
                    lastAction = h.seq; break;
                case "E":
                    if (host || h.rev <= lastEvent) return;
                    lastEvent = h.rev; break;
                default: return;
            }
            Received?.Invoke(payload);
        }

        // This is a network barrier, not the local P menu. Never reload or
        // reassign either guard: the host retains its complete live simulation.
        void HoldLink(bool freeze)
        {
            if (held == freeze) return;
            if (freeze) savedAudioPause = AudioListener.pause;
            AudioListener.pause = freeze || savedAudioPause;
            held = freeze;
            rematchPending = false;
            if (active) LinkChanged?.Invoke(freeze);
        }

        void Control(string frame)
        {
            var m = JsonUtility.FromJson<Envelope>(frame);
            if ((m.type == "ROOM_CREATED" || m.type == "ROOM_READY") && m.build != RoomBuild)
            {
                End(ReloadShift);
                return;
            }
            switch (m.type)
            {
                case "PING": Raw("{\"type\":\"PONG\"}"); return;
                case "PONG": return;
                case "ROOM_CREATED":
                    if (!host || m.role != "host" || !ValidCode(m.code)) throw new ArgumentException("Invalid room");
                    room = m.code;
                    State("room", room);
                    return;
                case "ROOM_READY":
                    if (m.code != room || m.role != (host ? "host" : "guest") || m.seed <= 0)
                        throw new ArgumentException("Invalid assignment");
                    if (seed == m.seed) return;
                    seed = m.seed;
                    startPending = false;
                    if (active)
                    {
                        State("rematch");
                        StopMatch();
                        StartCoroutine(Reload(true));
                    }
                    else
                    {
                        State("ready", room);
                        Acknowledge();
                    }
                    return;
                case "ROOM_PROFILES":
                    if (!active) ReadRoomProfiles(frame);
                    return;
                case "WAITING_READY": State("waiting"); return;
                case "START_SHIFT":
                    if (active || m.seed != seed || seed <= 0 || reloading) return;
                    StartMatch();
                    return;
                case "SHIFT_HOLD":
                    if (active && seed == m.seed) HoldLink(true);
                    return;
                case "SHIFT_SYNC":
                    if (!active || seed != m.seed || m.generation < 1) return;
                    HoldLink(true);
                    nextPose = 0;
                    SyncRequired?.Invoke();
                    Raw("{\"type\":\"SYNC_READY\",\"seed\":" + seed.ToString(CultureInfo.InvariantCulture) +
                        ",\"generation\":" + m.generation.ToString(CultureInfo.InvariantCulture) + "}");
                    return;
                case "SHIFT_RESUMED":
                    if (active && seed == m.seed) HoldLink(false);
                    return;
                case "RELAY": Relay(frame); return;
                case "PEER_DISCONNECTED":
                    End(m.reason == "RESUME_EXPIRED" ? "Reconnect window expired. Create a new shift." :
                        "Your partner left the shift. Create or join a new shift.");
                    return;
                case "ERROR":
                    if (m.reason == "PROFILE_LOCKED" || m.reason == "PROFILE_RATE_LIMIT" ||
                        (m.reason == "BAD_PROFILE" && ValidCode(room) && (seed > 0 || host)))
                    {
                        State("profile-error", m.reason);
                        return;
                    }
                    // Old in-flight poses can reach the relay after it rotates the seed.
                    if (m.reason == "STALE_PACKET" || (m.reason == "NOT_STARTED" && !active)) return;
                    if (m.reason == "RATE_LIMIT" && active && rematchPending)
                    { rematchPending = false; return; }
                    End(string.IsNullOrEmpty(m.message) ? "Room unavailable." : m.message);
                    return;
            }
        }

        void Acknowledge()
        {
            Raw("{\"type\":\"CLIENT_READY\",\"seed\":" + seed.ToString(CultureInfo.InvariantCulture) + "}");
        }

        void StartMatch()
        {
            lastPose = lastGhost = lastAction = lastEvent = local.seq = 0;
            nextPose = 0;
            hasPose = startPending = rematchPending = false;
            peer = RemoteGuardAvatar.Create(!host, false);
            localGuard = RemoteGuardAvatar.Create(host, true);
            active = true;
            inLobby = false;
            State("playing");
            Started?.Invoke();
            State("pointer", pointer ? "on" : "off");
        }

        void StopMatch()
        {
            if (!active) return;
            active = false;
            HoldLink(false);
            inLobby = true;
            WantsPointer(false);
            Stopped?.Invoke();
            if (peer) Destroy(peer.gameObject);
            if (localGuard) Destroy(localGuard.gameObject);
            if (mimic) Destroy(mimic.gameObject);
            peer = localGuard = null;
            mimic = null;
        }

        IEnumerator Reload(bool rematch)
        {
            reloading = true;
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
                yield return SceneManager.LoadSceneAsync(scene.buildIndex, LoadSceneMode.Single);
            else
                yield return SceneManager.LoadSceneAsync(scene.name, LoadSceneMode.Single);
            // New SliceDemo.Start subscriptions must be in place before acknowledging.
            yield return null;
            reloading = false;
            if (rematch && connected && seed > 0)
            {
                Acknowledge();
                if (host) BeginShift();
            }
            if (pendingSession != null)
            {
                string next = pendingSession;
                pendingSession = null;
                InitSession(next);
            }
        }

        void Close()
        {
            connected = connecting = false;
            closeReason = null;
            inbox.Clear();
#if UNITY_WEBGL && !UNITY_EDITOR
            LSNet_Close();
#elif UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
            netSocket?.Dispose();
            netSocket = null;
#endif
        }

        void End(string reason)
        {
            bool reset = active || solo;
            Close();
            pendingSession = null;
            StopMatch();
            host = solo = startPending = rematchPending = false;
            seed = 0;
            room = "";
            requested = null;
            roster = null;
            inLobby = true;
            State("left", reason);
            if (reset && !reloading) StartCoroutine(Reload(false));
        }

        void Update()
        {
#if UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
            netSocket?.Poll(this);
            if ((connected || connecting) && Time.realtimeSinceStartupAsDouble - lastHeard > 50)
                OnNetClose("Connection timed out.");
#if UNITY_EDITOR
            if (Input.GetKeyDown(KeyCode.F8) && !connected && !connecting && !active && !solo &&
                (editorLobby || GameObject.Find("LAST SHUTTER | title")))
                editorLobby = inLobby = !editorLobby;
#endif
#endif
            if (closeReason != null) { End(closeReason); return; }
            while (inbox.Count > 0)
            {
                string frame = inbox.Dequeue();
                try { Control(frame); }
                catch (ArgumentException ex)
                {
                    Debug.LogError("Twin Wings message rejected: " + ex.Message);
                    End("The shift could not synchronise. Join again.");
                    return;
                }
            }
        }

        internal static void Mimic(Vector3 worldPos, bool rescueKnock = false)
        {
            if (!Active || !InBounds(worldPos)) return;
            if (!self.mimic)
            {
                self.mimic = new GameObject("Visitor 17 | false echo").AddComponent<AudioSource>();
                self.mimic.playOnAwake = false;
                self.mimic.spatialBlend = 1f;
                self.mimic.dopplerLevel = 0f;
                self.mimic.rolloffMode = AudioRolloffMode.Linear;
                self.mimic.minDistance = 1.5f;
                self.mimic.maxDistance = 24f;
                self.knock = Resources.Load<AudioClip>("LastShutterAudio/Actions/LockerRattle");
                self.foot = Resources.Load<AudioClip>("LastShutterAudio/Steps/Ghost03");
            }
            self.StartCoroutine(self.FalseEcho(worldPos, rescueKnock));
        }

        IEnumerator FalseEcho(Vector3 worldPos, bool rescueKnock)
        {
            bool rattle = rescueKnock || (++mimicCount & 1) == 1;
            float amp = rescueKnock ? .85f : .47f;
            mimic.transform.position = worldPos;
            if (PlayerPrefs.GetInt(MutedPref, 0) == 0) mimic.PlayOneShot(rattle ? knock : foot, amp);
            yield return new WaitForSecondsRealtime(rattle ? .35f : .54f);
            if (mimic && active && PlayerPrefs.GetInt(MutedPref, 0) == 0)
                mimic.PlayOneShot(rattle ? knock : foot, amp * .83f);
        }

        void OnDestroy()
        {
            if (self != this) return;
            active = false;
            HoldLink(false);
            Close();
            self = null;
        }

#if UNITY_EDITOR || (UNITY_ANDROID && !UNITY_EDITOR)
        // One native socket serves the Editor test panel and the Android lobby
        // sheet with exactly the same framing, role and seed handshake as the page.
        NativeSocket netSocket;
#if UNITY_EDITOR
        bool editorLobby;
        string editorStatus = "", editorURL = "ws://127.0.0.1:8080/ws", editorRoom = "";
        void OnGUI()
        {
            if (!editorLobby || active) return;
            GUILayout.BeginArea(new Rect(24, 24, 350, 266), GUI.skin.box);
            GUILayout.Label(L10n.T("TWIN WINGS  /  Editor room test   ·   F8", "TWIN WINGS  /  Ujian bilik   ·   F8"));
            if (!connecting && !connected)
            {
                editorURL = GUILayout.TextField(editorURL);
                editorRoom = GUILayout.TextField(editorRoom, 4).ToUpperInvariant();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(L10n.T("Create Private Shift", "Cipta syif peribadi")))
                    InitSession(JsonUtility.ToJson(new Session { role = "host", ws = editorURL }));
                if (GUILayout.Button(L10n.T("Join Shift", "Sertai syif")))
                    InitSession(JsonUtility.ToJson(new Session { role = "guest", room = editorRoom, ws = editorURL }));
                GUILayout.EndHorizontal();
                if (GUILayout.Button(L10n.T("Back to solo", "Kembali ke mod solo"))) editorLobby = inLobby = false;
            }
            else
            {
                GUILayout.Label((host ? L10n.T("HOST  ", "HOS  ") : L10n.T("GUEST  ", "TETAMU  ")) + room);
                if (host && seed > 0 && !reloading && GUILayout.Button(L10n.T("Start Shift", "Mula syif"))) BeginShift();
                if (GUILayout.Button(L10n.T("Leave room", "Keluar dari bilik"))) Leave();
            }
            GUILayout.Label(editorStatus);
            GUILayout.EndArea();
        }
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        // ---- In-app lobby sheet: the native counterpart of the page lobby ----
        internal const string DefaultEndpoint = "wss://last-shutter-twin-wings.harisharraz02.workers.dev/ws";
        bool lobbyWanted = true;
        string androidNotice = "", androidRoom = "";
        string androidName = "", androidCode = "", androidEndpoint = DefaultEndpoint;
        bool androidFemale, androidAdvanced;
        GUIStyle lbTitle, lbLabel, lbField, lbPill, lbNote;
        float lbU;

        void EnsureLobbyStyles()
        {
            if (lbTitle != null) return;
            lbTitle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, richText = false };
            lbLabel = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, richText = false };
            lbNote = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, wordWrap = true, richText = false };
            lbField = new GUIStyle(GUI.skin.textField) { alignment = TextAnchor.MiddleLeft };
            lbPill = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
        }

        static readonly Color Ink24 = new Color(.05f, .06f, .075f, .94f);
        static readonly Color Card24 = new Color(.10f, .12f, .13f, .96f);
        static readonly Color Paper24 = new Color(.95f, .92f, .85f);
        static readonly Color Tide24 = new Color(.16f, .55f, .52f);
        static readonly Color Gold24 = new Color(.85f, .64f, .22f);
        static readonly Color Danger24 = new Color(.72f, .12f, .07f);

        void Fill24(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, TouchHud24.White(), ScaleMode.StretchToFill);
            GUI.color = Color.white;
        }

        bool Pill24(Rect r, string label, bool on, Color accent)
        {
            bool click = false;
            var e = Event.current;
            if (e != null && e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { click = true; e.Use(); }
            Fill24(r, on ? Gold24 : Card24);
            Fill24(new Rect(r.x, r.y, 2.5f * lbU, r.height), on ? Paper24 : accent);
            var text = new GUIContent(label);
            lbPill.fontSize = Mathf.Max(11, Mathf.RoundToInt(15 * lbU));
            lbPill.normal.textColor = on ? Ink24 : Paper24;
            GUI.Label(new Rect(r.x + 6 * lbU, r.y, r.width - 12 * lbU, r.height), text, lbPill);
            return click;
        }

        string StartPayload24(string role)
        {
            PlayerPrefs.SetString("LastShutter.Name.v1", androidName);
            PlayerPrefs.SetString("LastShutter.Character.v1", androidFemale ? "female" : "male");
            PlayerPrefs.SetString("LastShutter.Endpoint.v1", androidEndpoint);
            PlayerPrefs.Save();
            var session = new Session
            {
                role = role,
                ws = androidEndpoint,
                profile = new Profile { name = androidName, character = androidFemale ? "female" : "male" }
            };
            if (role == "guest") session.room = androidCode.Trim().ToUpperInvariant();
            return JsonUtility.ToJson(session);
        }

        void OnGUI()
        {
            if (!AndroidLobbyVisible || active) return;
            EnsureLobbyStyles();
            float w = Screen.width, h = Screen.height;
            lbU = Mathf.Clamp(Mathf.Min(w / 640f, h / 355f), 1.15f, 2.3f);
            float u = lbU;
            float pw = Mathf.Min(w - 30 * u, 620 * u);
            float x = (w - pw) * .5f, y = 18 * u;
            float ph = h - y - 18 * u;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, 0, w, h), TouchHud24.White(), ScaleMode.StretchToFill);
            GUI.color = new Color(0, 0, 0, .8f);
            GUI.DrawTexture(new Rect(0, 0, w, h), TouchHud24.White(), ScaleMode.StretchToFill);
            GUI.color = Color.white;
            Fill24(new Rect(x, y, pw, ph), Ink24);
            Fill24(new Rect(x, y, pw, 3 * u), Tide24);

            float pad = 16 * u, row = 46 * u, cur = y + 14 * u;
            Rect Line(float frac = 1f) { var r = new Rect(x + pad, cur, (pw - 2 * pad) * frac, row); cur += row + 9 * u; return r; }

            lbTitle.fontSize = Mathf.Max(14, Mathf.RoundToInt(21 * u));
            lbTitle.normal.textColor = Paper24;
            GUI.Label(Line(), "LAST SHUTTER  |  TWIN WINGS", lbTitle);
            cur -= 8 * u;

            string status = connecting ? L10n.T("Connecting to the relay…", "Menyambung ke relay…")
                : connected ? (host ? (ValidCode(room)
                        ? L10n.T("Room ", "Bilik ") + room + L10n.T("  ·  waiting for your partner", "  ·  menunggu rakan anda")
                        : L10n.T("Creating room…", "Mencipta bilik…"))
                    : L10n.T("Joined room ", "Menyertai bilik ") + room)
                : androidNotice;
            lbNote.fontSize = Mathf.Max(11, Mathf.RoundToInt(14 * u));
            lbNote.normal.textColor = string.IsNullOrEmpty(androidNotice) && !connected && !connecting ? Paper24 : (!connected && !connecting && androidNotice.Length > 0 ? Danger24 : Gold24);
            if (!string.IsNullOrEmpty(status)) GUI.Label(Line(), status, lbNote); else cur += 6 * u;

            int endings = 0, mask = PlayerPrefs.GetInt(EndingsPref, 0);
            if ((mask & 1) != 0) endings++;
            if ((mask & 2) != 0) endings++;
            if ((mask & 4) != 0) endings++;
            if ((mask & 8) != 0) endings++;
            var info = new Rect(x + pad, cur, pw - 2 * pad, 24 * u);
            lbLabel.fontSize = Mathf.Max(10, Mathf.RoundToInt(13 * u));
            lbLabel.normal.textColor = Tide24;
            GUI.Label(info, L10n.T("Co-op endings unlocked: ", "Penghujung co-op terbuka: ") + endings + "/4", lbLabel);
            cur += 26 * u;

            // Language + graphics row.
            float hw = (pw - 2 * pad - 10 * u) * .5f;
            if (Pill24(new Rect(x + pad, cur, hw, row), L10n.BM ? "Bahasa · BM" : "Language · EN", L10n.BM, Tide24))
            {
                L10n.SetBM(!L10n.BM);
                TouchHud24.InvalidateLabels();
                StartCoroutine(Reload(false));
                return;
            }
            int q = PlayerPrefs.GetInt("ls.mobile.quality.v22", 1);
            if (Pill24(new Rect(x + pad + hw + 10 * u, cur, hw, row),
                L10n.T("Graphics: ", "Grafik: ") + (q == 0 ? L10n.T("Smooth", "Lancar") : q == 2 ? L10n.T("Detail", "Terperinci") : L10n.T("Balanced", "Seimbang")), q != 1, Tide24))
            {
                PlayerPrefs.SetInt("ls.mobile.quality.v22", (q + 2) % 3);
                PlayerPrefs.Save();
            }
            cur += row + 9 * u;

            // Name + character row.
            lbLabel.fontSize = Mathf.Max(11, Mathf.RoundToInt(14 * u));
            lbLabel.normal.textColor = Paper24;
            GUI.Label(new Rect(x + pad, cur + 12 * u, 90 * u, row), L10n.T("Name", "Nama"), lbLabel);
            lbField.fontSize = Mathf.Max(12, Mathf.RoundToInt(15 * u));
            androidName = GUI.TextField(new Rect(x + pad + 88 * u, cur, pw - 2 * pad - 88 * u - hw - 10 * u, row), androidName, 24, lbField);
            if (Pill24(new Rect(x + pad + pw - 2 * pad - hw, cur, hw, row), androidFemale ? L10n.T("Guard 02 · F", "Pengawal 02 · P") : L10n.T("Guard 01 · M", "Pengawal 01 · L"), androidFemale, Tide24))
                androidFemale = !androidFemale;
            cur += row + 9 * u;

            // Solo / create row.
            if (Pill24(Line(.5f), L10n.T("SOLO SHIFT", "SYIF SOLO"), false, Gold24) && !connected && !connecting)
                InitSession(StartPayload24("solo"));
            if (Pill24(new Rect(x + pad + hw + 10 * u, cur - row - 9 * u, hw, row), L10n.T("CREATE ROOM", "CIPTA BILIK"), false, Gold24) && !connected && !connecting)
                InitSession(StartPayload24("host"));

            // Join row.
            lbLabel.normal.textColor = Paper24;
            GUI.Label(new Rect(x + pad, cur + 12 * u, 130 * u, row), L10n.T("Invite code", "Kod jemputan"), lbLabel);
            float codeW = 150 * u;
            androidCode = GUI.TextField(new Rect(x + pad + 128 * u, cur, codeW, row), androidCode, 4, lbField).Trim().ToUpperInvariant();
            if (Pill24(new Rect(x + pad + 128 * u + codeW + 10 * u, cur, hw, row), L10n.T("JOIN", "SERTAI"), false, Gold24) && !connected && !connecting)
                InitSession(StartPayload24("guest"));
            cur += row + 9 * u;

            // Connected actions.
            if (connected)
            {
                float bw = (pw - 2 * pad - 10 * u) * .5f;
                if (host && seed > 0 && !reloading)
                {
                    if (Pill24(new Rect(x + pad, cur, bw, row), L10n.T("START SHIFT", "MULA SYIF"), true, Gold24)) BeginShift();
                }
                if (Pill24(new Rect(x + pad + bw + 10 * u, cur, bw, row), L10n.T("LEAVE ROOM", "KELUAR BILIK"), false, Danger24)) Leave();
                cur += row + 9 * u;
            }

            // Advanced server row.
            if (Pill24(Line(.6f), L10n.T("Server settings ▸", "Tetapan pelayan ▸"), androidAdvanced, Tide24)) androidAdvanced = !androidAdvanced;
            if (androidAdvanced)
            {
                androidEndpoint = GUI.TextField(Line(), androidEndpoint, 256, lbField);
                if (Pill24(Line(.35f), L10n.T("Save", "Simpan"), false, Tide24))
                {
                    PlayerPrefs.SetString("LastShutter.Endpoint.v1", androidEndpoint);
                    PlayerPrefs.Save();
                }
            }
        }
#endif

        sealed class NativeSocket : IDisposable
        {
            readonly ClientWebSocket socket = new ClientWebSocket();
            readonly CancellationTokenSource cancel = new CancellationTokenSource();
            readonly ConcurrentQueue<string> waiting = new ConcurrentQueue<string>();
            readonly ConcurrentQueue<byte[]> writes = new ConcurrentQueue<byte[]>();
            readonly SemaphoreSlim available = new SemaphoreSlim(0);
            volatile bool disposed;
            const string Open = "\u0001", Closed = "\u0002";

            public void Connect(Uri uri) { _ = Task.Run(() => Loop(uri)); }
            public void Poll(CoopNetClient owner)
            {
                while (!disposed && waiting.TryDequeue(out var msg))
                {
                    if (msg == Open) owner.OnNetOpen("");
                    else if (msg.StartsWith(Closed, StringComparison.Ordinal)) owner.OnNetClose(msg.Substring(1));
                    else owner.OnNetMessage(msg);
                }
            }
            public void Send(string text)
            {
                if (disposed) return;
                if (writes.Count > 256) { waiting.Enqueue(Closed + "Connection fell behind."); return; }
                writes.Enqueue(Encoding.UTF8.GetBytes(text));
                available.Release();
            }
            async Task WriteLoop(CancellationToken token)
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        await available.WaitAsync(token).ConfigureAwait(false);
                        if (writes.TryDequeue(out var data))
                            await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, token)
                                .ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    if (!disposed) waiting.Enqueue(Closed + ex.Message);
                }
            }

            async Task Loop(Uri endpoint)
            {
                var token = cancel.Token;
                Task writer = null;
                try
                {
                    await socket.ConnectAsync(endpoint, token).ConfigureAwait(false);
                    waiting.Enqueue(Open);
                    writer = WriteLoop(token);
                    var data = new byte[16384];
                    while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
                    {
                        int used = 0;
                        WebSocketReceiveResult result;
                        do
                        {
                            if (used >= data.Length) throw new InvalidOperationException("Room packet exceeded limit.");
                            result = await socket.ReceiveAsync(new ArraySegment<byte>(data, used, data.Length - used), token)
                                .ConfigureAwait(false);
                            if (result.MessageType != WebSocketMessageType.Text)
                            { waiting.Enqueue(Closed + "Room closed."); return; }
                            used += result.Count;
                        }
                        while (!result.EndOfMessage);
                        if (waiting.Count >= 512) throw new InvalidOperationException("Room connection fell behind.");
                        waiting.Enqueue(Encoding.UTF8.GetString(data, 0, used));
                    }
                }
                catch (Exception ex)
                {
                    if (!disposed) waiting.Enqueue(Closed + ex.Message);
                }
                finally
                {
                    cancel.Cancel();
                    if (writer != null) await writer.ConfigureAwait(false);
                    socket.Dispose();
                    if (!disposed) waiting.Enqueue(Closed + "Connection closed.");
                }
            }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                cancel.Cancel();
            }
        }
#endif
    }
}

