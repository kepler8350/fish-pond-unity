using System.Collections.Generic;
using UnityEngine;

namespace FishPond
{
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

        GUIStyle title, header, body, small, bigButton, btnOn, btnOff, cardTitle, cardDesc, pill;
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
                LauncherSession.ApplyMonitor();   // 프로그램을 켜면 저장해 둔 모니터로
                if (d.touchCamera) TouchCamera.Start();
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
            btnOn = new GUIStyle(GUI.skin.label) { font = f, fontSize = 34, alignment = TextAnchor.MiddleCenter };
            btnOn.normal.textColor = Color.white;
            btnOff = new GUIStyle(btnOn);
            btnOff.normal.textColor = new Color(0.62f, 0.72f, 0.76f);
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

        /// <summary>켜진 버튼은 색이 꽉 차고, 꺼진 버튼은 어둡게</summary>
        bool Button(Rect r, string text, Color c, bool on = true)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            Fill(r, on ? new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f, 0.97f) : new Color(0.1f, 0.17f, 0.22f, 0.92f));
            if (on) Fill(new Rect(r.x, r.yMax - 6f, r.width, 6f), c);
            if (hover) Fill(r, new Color(1f, 1f, 1f, 0.1f));
            GUI.Label(r, text, on ? btnOn : btnOff);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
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
            // 조작 방식 (오른쪽 위)
            bool btnMode = d.controlMode == 0;
            if (Button(new Rect(x0 + pw - 380f, 62f, 380f, 56f), btnMode ? "조작: 버튼으로 잡기" : "조작: 뜰채 직접 움직이기", new Color(0.55f, 0.6f, 0.95f)))
            { d.controlMode = btnMode ? 1 : 0; LauncherSession.Save(); }
            DrawMonitors(x0, 62f);
            // 터치 카메라 (오른쪽 위, 조작 버튼 아래)
            {
                var r = new Rect(x0 + pw - 380f, 122f, 380f, 34f);
                bool tOn = d.touchCamera;
                Fill(r, tOn ? new Color(0.2f, 0.5f, 0.35f, 0.95f) : new Color(0.1f, 0.17f, 0.22f, 0.92f));
                GUI.Label(r, (tOn ? "터치 카메라 자동 켜기: 예" : "터치 카메라 자동 켜기: 아니오"), small);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    d.touchCamera = !tOn;
                    LauncherSession.Save();
                    if (d.touchCamera) TouchCamera.Start(); else TouchCamera.Stop();
                }
                var st = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
                GUI.Label(new Rect(x0 + pw - 700f, 122f, 310f, 34f), TouchCamera.Status, st);
            }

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
            float cw = (pw - 30f) / 2f, ch = 128f;
            int order = 0;
            for (int g = 0; g < LauncherSession.Games.Length; g++)
            {
                var info = LauncherSession.Games[g];
                var r = new Rect(x0 + (g % 2) * (cw + 30f), y + (g / 2) * (ch + 18f), cw, ch);
                bool sel = LauncherSession.IsSelected(g);
                if (auto && sel) order++;
                var col = info.color;
                float a = auto && !sel ? 0.25f : 0.85f;
                Fill(r, new Color(col.r * 0.45f, col.g * 0.45f, col.b * 0.45f, a));
                Fill(new Rect(r.x, r.y, 14f, r.height), new Color(col.r, col.g, col.b, auto && !sel ? 0.4f : 1f));
                GUI.Label(new Rect(r.x, r.y + 10f, r.width, 62f), info.title, cardTitle);
                GUI.Label(new Rect(r.x, r.y + 74f, r.width, 40f), info.desc, cardDesc);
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
            y += 2f * (ch + 18f) + 16f;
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

            // 뜰채·아이템 크기
            y += 80f;
            GUI.Label(new Rect(x0, y, 300f, 64f), "뜰채 크기", header);
            if (Button(new Rect(x0 + 300f, y, 80f, 64f), "-", new Color(0.5f, 0.7f, 0.85f))) { d.netScale = Mathf.Max(0.5f, Mathf.Round(d.netScale * 10f - 1f) / 10f); LauncherSession.Save(); }
            GUI.Label(new Rect(x0 + 390f, y, 220f, 64f), "<size=40>" + Mathf.RoundToInt(d.netScale * 100f) + "%</size>", body);
            if (Button(new Rect(x0 + 610f, y, 80f, 64f), "+", new Color(0.5f, 0.7f, 0.85f))) { d.netScale = Mathf.Min(2f, Mathf.Round(d.netScale * 10f + 1f) / 10f); LauncherSession.Save(); }
            {
                float gx = x0 + pw * 0.5f + 20f;
                GUI.Label(new Rect(gx, y, 280f, 64f), "아이템 크기", header);
                if (Button(new Rect(gx + 290f, y, 80f, 64f), "-", new Color(0.5f, 0.7f, 0.85f))) { d.itemScale = Mathf.Max(0.5f, Mathf.Round(d.itemScale * 10f - 1f) / 10f); LauncherSession.Save(); }
                GUI.Label(new Rect(gx + 380f, y, 150f, 64f), "<size=40>" + Mathf.RoundToInt(d.itemScale * 100f) + "%</size>", body);
                if (Button(new Rect(gx + 530f, y, 80f, 64f), "+", new Color(0.5f, 0.7f, 0.85f))) { d.itemScale = Mathf.Min(2f, Mathf.Round(d.itemScale * 10f + 1f) / 10f); LauncherSession.Save(); }
            }

            // 배경 음악
            y += 80f;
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
            y += 90f;
            if (auto)
            {
                int n = LauncherSession.SelectedGames().Count;
                string label = n > 0 ? "자동 실행 시작  (" + n + "개 게임, 한 판 " + FormatMinutes(d.minutes) + ")" : "게임을 하나 이상 골라 주세요";
                if (Button(new Rect(x0, y, pw - 240f, 90f), label, new Color(0.35f, 0.9f, 0.5f), n > 0) && n > 0)
                    LauncherSession.LaunchSequence();
            }
            else GUI.Label(new Rect(x0, y, pw - 240f, 90f), "위의 게임을 누르면 바로 시작해요", body);
            if (Button(new Rect(x0 + pw - 220f, y, 220f, 90f), "끝내기", new Color(0.85f, 0.45f, 0.4f))) Application.Quit();

            GUI.Label(new Rect(x0, H - 80f, pw, 40f),
                "버튼: 숫자키 1~4 또는 터치   |   게임 중  F10: 이 화면으로    |    Esc: 일시정지    |    F1: 게임 설정    |    F11: 전체 화면", small);

            if (bootCountdown > 0f)
            {
                var r = new Rect(W * 0.5f - 420f, H * 0.5f - 110f, 840f, 220f);
                Fill(r, new Color(0f, 0.05f, 0.09f, 0.92f));
                GUI.Label(new Rect(r.x, r.y + 30f, r.width, 80f), Mathf.CeilToInt(bootCountdown) + "초 뒤 자동 실행을 시작해요", cardTitle);
                if (Button(new Rect(r.x + 270f, r.y + 120f, 300f, 70f), "취소 (Esc)", new Color(0.85f, 0.45f, 0.4f))) bootCountdown = -1f;
            }
        }

        /// <summary>왼쪽 위: 연결된 모니터 수 + 게임 띄울 모니터 고르기</summary>
        void DrawMonitors(float x, float y)
        {
            var list = LauncherSession.Displays;
            int n = list.Count;
            if (n == 0)
            {
                GUI.Label(new Rect(x, y, 420f, 56f), "모니터 정보를 알 수 없어요", small);
                return;
            }
            int target = LauncherSession.TargetMonitor, cur = LauncherSession.CurrentMonitor;
            GUI.Label(new Rect(x, y, 170f, 56f), "모니터 " + n + "대", header);
            float bx = x + 170f;
            for (int i = 0; i < n && i < 6; i++)
            {
                if (Button(new Rect(bx, y, 64f, 56f), (i + 1).ToString(), new Color(1f, 0.75f, 0.35f), i == target) && i != target)
                    LauncherSession.SetMonitor(i);
                bx += 72f;
            }
            var t = list[target];
            string info = "게임 화면: " + (target + 1) + "번 · " + t.name + " (" + t.width + "×" + t.height + ")";
#if UNITY_EDITOR
            info += " · 에디터에서는 옮기지 않아요";
#else
            if (cur >= 0 && cur != target) info += " · 옮기는 중…";
#endif
            var st = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft };
            GUI.Label(new Rect(x, y + 58f, 900f, 34f), info, st);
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
