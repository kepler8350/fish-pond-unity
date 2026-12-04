using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FishPond
{
    /// <summary>
    /// 런처 설정과 지금 돌고 있는 순서(플레이리스트). 씬이 바뀌어도 유지됩니다.
    ///  · 수동: 런처에서 게임을 누르면 그 게임이 바로 시작. 끝나면 Space로 다시, F10으로 런처.
    ///  · 자동: 고른 게임을 차례대로 한 판씩, 판 사이 쉬는 시간 뒤 다음 게임으로 (끝없이 반복).
    /// </summary>
    public static class LauncherSession
    {
        public class GameInfo
        {
            public string scene, title, desc;
            public Color color;
            public GameInfo(string scene, string title, string desc, Color color)
            { this.scene = scene; this.title = title; this.desc = desc; this.color = color; }
        }

        public static readonly GameInfo[] Games =
        {
            new GameInfo("FishPond", "뜰채 바다", "물고기를 떠서 내 통에!  (경쟁)", new Color(0.32f, 0.78f, 0.95f)),
            new GameInfo("SharkRescue", "상어 구조대", "상어를 피해 물고기 구출  (협동)", new Color(0.98f, 0.55f, 0.45f)),
            new GameInfo("OceanCleanup", "바다 청소대", "쓰레기를 건져 바다 청소  (경쟁)", new Color(0.45f, 0.88f, 0.55f)),
            new GameInfo("TurtleNest", "거북이 알 지키기", "게와 갈매기에게서 알 지키기  (협동)", new Color(1f, 0.8f, 0.35f)),
        };

        public const string LauncherScene = "Launcher";
        const string Key = "FishPond.Launcher.v1";

        [Serializable]
        public class Data
        {
            public int mode = 0;               // 0 수동, 1 자동(차례대로)
            public float minutes = 1.5f;       // 한 판 시간 (분)
            public int gapSec = 15;            // 자동: 판 사이 쉬는 시간 (결과 화면 포함)
            public string selected = "0,1,2,3";
            public bool autoRunOnBoot = false; // 자동: 프로그램을 켜면 바로 자동 실행
        }

        static Data data;
        public static Data Settings
        {
            get
            {
                if (data == null)
                {
                    data = new Data();
                    try { if (PlayerPrefs.HasKey(Key)) JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Key), data); }
                    catch (Exception) { data = new Data(); }
                }
                return data;
            }
        }

        public static void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(Settings));
            PlayerPrefs.Save();
        }

        /// <summary>런처에서 시작한 게임이 진행 중</summary>
        public static bool Active { get; private set; }
        /// <summary>자동(차례대로) 실행 중</summary>
        public static bool Sequence { get { return Active && sequence; } }
        public static int RoundSeconds { get { return Mathf.Clamp(Mathf.RoundToInt(Settings.minutes * 60f), 20, 3600); } }
        public static int GapSeconds { get { return Mathf.Clamp(Settings.gapSec, 5, 600); } }

        static bool sequence;
        static readonly List<int> playlist = new List<int>();
        static int index;
        public static bool BootHandled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = false; sequence = false; playlist.Clear(); index = 0; data = null; BootHandled = false;
        }

        public static bool IsSelected(int g)
        {
            foreach (var t in Settings.selected.Split(','))
            {
                int v;
                if (int.TryParse(t.Trim(), out v) && v == g) return true;
            }
            return false;
        }

        public static void SetSelected(int g, bool on)
        {
            var list = new List<string>();
            for (int i = 0; i < Games.Length; i++)
                if (i == g ? on : IsSelected(i)) list.Add(i.ToString());
            Settings.selected = string.Join(",", list.ToArray());
        }

        public static List<int> SelectedGames()
        {
            var l = new List<int>();
            for (int i = 0; i < Games.Length; i++) if (IsSelected(i)) l.Add(i);
            return l;
        }

        public static void LaunchManual(int g)
        {
            Save();
            sequence = false;
            playlist.Clear(); playlist.Add(g); index = 0;
            Active = true;
            Load(g);
        }

        public static bool LaunchSequence()
        {
            var sel = SelectedGames();
            if (sel.Count == 0) return false;
            Save();
            sequence = true;
            playlist.Clear(); playlist.AddRange(sel); index = 0;
            Active = true;
            Load(playlist[0]);
            return true;
        }

        public static GameInfo NextGame
        {
            get { return playlist.Count == 0 ? null : Games[playlist[(index + 1) % playlist.Count]]; }
        }

        public static void Next()
        {
            if (playlist.Count == 0) { BackToLauncher(); return; }
            index = (index + 1) % playlist.Count;
            Load(playlist[index]);
        }

        public static bool LauncherAvailable { get { return Application.CanStreamedLevelBeLoaded(LauncherScene); } }

        public static void BackToLauncher()
        {
            if (!LauncherAvailable) return;
            Active = false; sequence = false;
            SceneManager.LoadScene(LauncherScene);
        }

        static void Load(int g)
        {
            var scene = Games[g].scene;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning("[FishPond] 씬이 빌드 목록에 없습니다: " + scene);
                Active = false;
                return;
            }
            SceneManager.LoadScene(scene);
        }
    }

    /// <summary>
    /// 게임 런처 화면 (Launcher 씬). 운영자가 마우스로 고릅니다.
    /// 수동/자동 선택, 게임 고르기, 한 판 시간(분), 판 사이 쉬는 시간, 배경 음악 크기.
    /// </summary>
    public class GameLauncher : MonoBehaviour
    {
        Camera cam;
        Music music;
        float bootCountdown = -1f;
        readonly List<Transform> bubbles = new List<Transform>();
        readonly List<float> bubbleSpeed = new List<float>();

        GUIStyle title, header, body, small, bigButton, cardTitle, cardDesc, pill;
        Texture2D white;

        void Start()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var g = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = g.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.1f, 0.16f);

            // 바다 물빛 배경 + 떠오르는 거품
            var water = new GameObject("Water");
            water.transform.position = new Vector3(0f, 0f, 1f);
            water.transform.localScale = new Vector3(22f, 22f, 1f);
            water.AddComponent<MeshFilter>().sharedMesh = Art.Quad;
            var mr = water.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Art.Water;
            for (int i = 0; i < 28; i++)
            {
                var b = new GameObject("bubble");
                var sr = b.AddComponent<SpriteRenderer>();
                sr.sprite = Art.Ring(0.12f);
                sr.color = new Color(0.85f, 1f, 1f, 0.35f);
                sr.sortingOrder = 5;
                float s = UnityEngine.Random.Range(0.08f, 0.3f);
                b.transform.localScale = Vector3.one * s;
                b.transform.position = new Vector3(UnityEngine.Random.Range(-9f, 9f), UnityEngine.Random.Range(-6f, 6f), 0f);
                bubbles.Add(b.transform);
                bubbleSpeed.Add(UnityEngine.Random.Range(0.3f, 0.9f));
            }

            music = new Music(gameObject, "Launcher");

            var d = LauncherSession.Settings;
            if (!LauncherSession.BootHandled)
            {
                LauncherSession.BootHandled = true;
                if (d.mode == 1 && d.autoRunOnBoot && LauncherSession.SelectedGames().Count > 0) bootCountdown = 10f;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (music != null) music.Update(dt);
            for (int i = 0; i < bubbles.Count; i++)
            {
                var p = bubbles[i].position;
                p.y += bubbleSpeed[i] * dt;
                p.x += Mathf.Sin(Time.time * 1.3f + i) * 0.003f;
                if (p.y > 6.5f) { p.y = -6.5f; p.x = UnityEngine.Random.Range(-9f, 9f); }
                bubbles[i].position = p;
            }
            if (InputBridge.Down(KeyCode.F11)) Screen.fullScreen = !Screen.fullScreen;
            if (bootCountdown > 0f)
            {
                bootCountdown -= dt;
                if (InputBridge.Down(KeyCode.Escape)) bootCountdown = -1f;
                else if (bootCountdown <= 0f) { bootCountdown = -1f; LauncherSession.LaunchSequence(); }
            }
        }

        // ---------------------------------------------------------------- 화면
        void MakeStyles()
        {
            if (title != null) return;
            white = Texture2D.whiteTexture;
            var f = Art.Font;
            title = new GUIStyle(GUI.skin.label) { font = f, fontSize = 76, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = Color.white;
            header = new GUIStyle(GUI.skin.label) { font = f, fontSize = 34, alignment = TextAnchor.MiddleLeft };
            header.normal.textColor = new Color(1f, 0.86f, 0.4f);
            body = new GUIStyle(GUI.skin.label) { font = f, fontSize = 30, alignment = TextAnchor.MiddleLeft, richText = true };
            body.normal.textColor = Color.white;
            small = new GUIStyle(body) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = new Color(0.8f, 0.92f, 0.95f);
            bigButton = new GUIStyle(GUI.skin.button) { font = f, fontSize = 34 };
            bigButton.normal.textColor = bigButton.hover.textColor = bigButton.active.textColor = Color.white;
            cardTitle = new GUIStyle(GUI.skin.label) { font = f, fontSize = 46, alignment = TextAnchor.MiddleCenter };
            cardTitle.normal.textColor = Color.white;
            cardDesc = new GUIStyle(cardTitle) { fontSize = 26 };
            cardDesc.normal.textColor = new Color(0.9f, 0.96f, 1f);
            pill = new GUIStyle(cardTitle) { fontSize = 26 };
            pill.normal.textColor = new Color(0.05f, 0.12f, 0.16f);
        }

        void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        bool Button(Rect r, string text, Color c, bool on = true)
        {
            var old = GUI.backgroundColor;
            GUI.backgroundColor = on ? c : new Color(0.35f, 0.42f, 0.46f);
            bool hit = GUI.Button(r, text, bigButton);
            GUI.backgroundColor = old;
            return hit;
        }

        void OnGUI()
        {
            MakeStyles();
            float s = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float W = Screen.width / s, H = 1080f;
            var d = LauncherSession.Settings;
            bool auto = d.mode == 1;

            float pw = Mathf.Min(W - 60f, 1500f);
            float x0 = (W - pw) * 0.5f;
            Fill(new Rect(x0 - 20f, 20f, pw + 40f, H - 40f), new Color(0.01f, 0.07f, 0.12f, 0.72f));

            GUI.Label(new Rect(x0, 40f, pw, 100f), "바다 놀이 게임", title);

            // 실행 방식
            float y = 160f;
            GUI.Label(new Rect(x0, y, 300f, 60f), "실행 방식", header);
            float bw = (pw - 300f - 20f) / 2f;
            if (Button(new Rect(x0 + 300f, y, bw, 64f), "수동: 골라서 바로 시작", new Color(0.3f, 0.75f, 1f), !auto)) { d.mode = 0; LauncherSession.Save(); }
            if (Button(new Rect(x0 + 320f + bw, y, bw, 64f), "자동: 골라 둔 게임 차례대로", new Color(0.4f, 0.9f, 0.55f), auto)) { d.mode = 1; LauncherSession.Save(); }

            // 게임 카드 2×2
            y = 250f;
            GUI.Label(new Rect(x0, y, pw, 50f), auto ? "차례대로 할 게임을 고르세요 (누를 때마다 넣기/빼기)" : "할 게임을 누르면 바로 시작해요", header);
            y += 60f;
            float cw = (pw - 30f) / 2f, ch = 150f;
            int order = 0;
            for (int g = 0; g < LauncherSession.Games.Length; g++)
            {
                var info = LauncherSession.Games[g];
                var r = new Rect(x0 + (g % 2) * (cw + 30f), y + (g / 2) * (ch + 24f), cw, ch);
                bool sel = LauncherSession.IsSelected(g);
                if (auto && sel) order++;
                var col = info.color;
                float a = auto && !sel ? 0.25f : 0.85f;
                Fill(r, new Color(col.r * 0.45f, col.g * 0.45f, col.b * 0.45f, a));
                Fill(new Rect(r.x, r.y, 14f, r.height), new Color(col.r, col.g, col.b, auto && !sel ? 0.4f : 1f));
                GUI.Label(new Rect(r.x, r.y + 18f, r.width, 62f), info.title, cardTitle);
                GUI.Label(new Rect(r.x, r.y + 86f, r.width, 40f), info.desc, cardDesc);
                if (auto)
                {
                    var pr = new Rect(r.xMax - 150f, r.y + 12f, 136f, 44f);
                    Fill(pr, sel ? new Color(1f, 0.86f, 0.4f) : new Color(0.6f, 0.66f, 0.7f));
                    GUI.Label(pr, sel ? order + "번째" : "빠짐", pill);
                }
                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    if (auto) { LauncherSession.SetSelected(g, !sel); LauncherSession.Save(); }
                    else LauncherSession.LaunchManual(g);
                }
            }

            // 시간 설정
            y += 2f * (ch + 24f) + 16f;
            GUI.Label(new Rect(x0, y, 300f, 64f), "한 판 시간", header);
            if (Button(new Rect(x0 + 300f, y, 80f, 64f), "-", new Color(0.5f, 0.7f, 0.85f))) { d.minutes = Mathf.Max(0.5f, d.minutes - 0.5f); LauncherSession.Save(); }
            GUI.Label(new Rect(x0 + 390f, y, 220f, 64f), "<size=40>" + FormatMinutes(d.minutes) + "</size>", body);
            if (Button(new Rect(x0 + 610f, y, 80f, 64f), "+", new Color(0.5f, 0.7f, 0.85f))) { d.minutes = Mathf.Min(10f, d.minutes + 0.5f); LauncherSession.Save(); }

            if (auto)
            {
                float gx = x0 + pw * 0.5f + 20f;
                GUI.Label(new Rect(gx, y, 280f, 64f), "판 사이 쉬는 시간", header);
                if (Button(new Rect(gx + 290f, y, 80f, 64f), "-", new Color(0.5f, 0.7f, 0.85f))) { d.gapSec = Mathf.Max(5, d.gapSec - 5); LauncherSession.Save(); }
                GUI.Label(new Rect(gx + 380f, y, 150f, 64f), "<size=40>" + d.gapSec + "초</size>", body);
                if (Button(new Rect(gx + 530f, y, 80f, 64f), "+", new Color(0.5f, 0.7f, 0.85f))) { d.gapSec = Mathf.Min(300, d.gapSec + 5); LauncherSession.Save(); }
            }

            // 배경 음악
            y += 84f;
            GUI.Label(new Rect(x0, y, 300f, 64f), "배경 음악", header);
            bool on = Music.Enabled;
            if (Button(new Rect(x0 + 300f, y, 160f, 64f), on ? "켜짐" : "꺼짐", new Color(0.5f, 0.85f, 0.65f), on)) Music.Enabled = !on;
            GUI.Label(new Rect(x0 + 480f, y, 100f, 64f), "크기", body);
            float v = GUI.HorizontalSlider(new Rect(x0 + 560f, y + 26f, 360f, 20f), Music.Volume, 0f, 1f);
            if (Mathf.Abs(v - Music.Volume) > 1e-3f) Music.Volume = v;
            if (auto)
            {
                if (Button(new Rect(x0 + 960f, y, pw - 960f, 64f), d.autoRunOnBoot ? "켜면 바로 자동 시작: 예" : "켜면 바로 자동 시작: 아니오",
                           new Color(0.4f, 0.9f, 0.55f), d.autoRunOnBoot))
                { d.autoRunOnBoot = !d.autoRunOnBoot; LauncherSession.Save(); }
            }

            // 시작 / 끝내기
            y += 96f;
            if (auto)
            {
                int n = LauncherSession.SelectedGames().Count;
                string label = n > 0 ? "자동 실행 시작  (" + n + "개 게임, 한 판 " + FormatMinutes(d.minutes) + ")" : "게임을 하나 이상 골라 주세요";
                if (Button(new Rect(x0, y, pw - 240f, 90f), label, new Color(0.35f, 0.9f, 0.5f), n > 0) && n > 0)
                    LauncherSession.LaunchSequence();
            }
            else GUI.Label(new Rect(x0, y, pw - 240f, 90f), "위의 게임을 누르면 스페이스바 없이 바로 시작해요", body);
            if (Button(new Rect(x0 + pw - 220f, y, 220f, 90f), "끝내기", new Color(0.85f, 0.45f, 0.4f))) Application.Quit();

            GUI.Label(new Rect(x0, H - 80f, pw, 40f),
                "게임 중  F10: 이 화면으로   ·   Esc: 일시정지   ·   F1: 게임 설정   ·   F11: 전체 화면", small);

            if (bootCountdown > 0f)
            {
                var r = new Rect(W * 0.5f - 420f, H * 0.5f - 110f, 840f, 220f);
                Fill(r, new Color(0f, 0.05f, 0.09f, 0.92f));
                GUI.Label(new Rect(r.x, r.y + 30f, r.width, 80f), Mathf.CeilToInt(bootCountdown) + "초 뒤 자동 실행을 시작해요", cardTitle);
                if (Button(new Rect(r.x + 270f, r.y + 120f, 300f, 70f), "취소 (Esc)", new Color(0.85f, 0.45f, 0.4f))) bootCountdown = -1f;
            }
        }

        public static string FormatMinutes(float m)
        {
            int sec = Mathf.RoundToInt(m * 60f);
            if (sec % 60 == 0) return (sec / 60) + "분";
            if (sec < 60) return sec + "초";
            return (sec / 60) + "분 " + (sec % 60) + "초";
        }
    }
}
