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
            new GameInfo("FishPond", "뜰채 바다", "물고기를 떠서 내 통에!", new Color(0.32f, 0.78f, 0.95f)),
            new GameInfo("SharkRescue", "상어 구조대", "상어를 피해 물고기 구출", new Color(0.98f, 0.55f, 0.45f)),
            new GameInfo("OceanCleanup", "바다 청소대", "쓰레기를 건져 바다 청소", new Color(0.45f, 0.88f, 0.55f)),
            new GameInfo("TurtleNest", "거북이 알 지키기", "게와 갈매기에게서 알 지키기", new Color(1f, 0.8f, 0.35f)),
        };

        public const string LauncherScene = "Launcher";

        public static GameInfo Find(string scene)
        {
            foreach (var g in Games) if (g.scene == scene) return g;
            return null;
        }
        const string Key = "FishPond.Launcher.v1";

        [Serializable]
        public class Data
        {
            public int mode = 0;               // 0 수동, 1 자동(차례대로)
            public float minutes = 1.5f;       // 한 판 시간 (분)
            public int gapSec = 15;            // 자동: 판 사이 쉬는 시간 (결과 화면 포함)
            public int roundsPerGame = 1;      // 자동: 한 게임을 몇 판 하고 다음 게임으로 (게임당 시간 = 판 수 × (한 판 + 쉬는 시간))
            public string selected = "0,1,2,3";
            public bool autoRunOnBoot = false; // 자동: 프로그램을 켜면 바로 자동 실행
            public int controlMode = 0;        // 0 버튼: 뜰채가 저절로 다니고 내 앞 버튼을 눌러 잡기, 1 뜰채를 직접 움직이기
            public float netScale = 1f;        // 뜰채 크기 배율 (0.5 ~ 2)
            public float itemScale = 1f;       // 생물·쓰레기 크기 배율 (0.5 ~ 2)
            public int monitor = 0;            // 게임을 띄울 모니터 번호 (0부터, 연결 순서)
            public string monitorName = "";    // 그 모니터 이름 (연결 순서가 바뀌어도 같은 모니터를 찾게)
            public bool touchCamera = false;   // RealSense 바닥 터치 인식 프로그램을 런처가 자동으로 켬
        }

        // ---------------------------------------------------------------- 모니터
        static readonly List<DisplayInfo> displays = new List<DisplayInfo>();
        static float displaysAt = -999f;

        /// <summary>지금 연결된 모니터 목록 (2초마다 새로 읽음)</summary>
        public static List<DisplayInfo> Displays
        {
            get
            {
                if (Time.unscaledTime - displaysAt > 2f || displays.Count == 0)
                {
                    displaysAt = Time.unscaledTime;
                    displays.Clear();
                    try { Screen.GetDisplayLayout(displays); } catch (Exception) { }
                }
                return displays;
            }
        }

        /// <summary>저장해 둔 게임 모니터의 지금 번호 (이름이 같은 모니터 우선, 없으면 번호, 그것도 없으면 0)</summary>
        public static int TargetMonitor
        {
            get
            {
                var list = Displays;
                if (list.Count == 0) return 0;
                var d = Settings;
                if (!string.IsNullOrEmpty(d.monitorName))
                {
                    if (d.monitor >= 0 && d.monitor < list.Count && list[d.monitor].name == d.monitorName) return d.monitor;
                    for (int i = 0; i < list.Count; i++) if (list[i].name == d.monitorName) return i;
                }
                return Mathf.Clamp(d.monitor, 0, list.Count - 1);
            }
        }

        /// <summary>지금 창이 떠 있는 모니터 번호 (모르면 -1)</summary>
        public static int CurrentMonitor
        {
            get
            {
                var list = Displays;
                DisplayInfo cur;
                try { cur = Screen.mainWindowDisplayInfo; } catch (Exception) { return -1; }
                for (int i = 0; i < list.Count; i++)
                    if (list[i].Equals(cur)) return i;
                for (int i = 0; i < list.Count; i++)
                    if (list[i].name == cur.name && list[i].width == cur.width && list[i].height == cur.height) return i;
                return -1;
            }
        }

        public static void SetMonitor(int i)
        {
            var list = Displays;
            if (i < 0 || i >= list.Count) return;
            Settings.monitor = i;
            Settings.monitorName = list[i].name;
            Save();
            ApplyMonitor();
        }

        /// <summary>게임 창을 고른 모니터로 옮기고 그 모니터 해상도로 전체 화면 (에디터에서는 하지 않음)</summary>
        public static void ApplyMonitor()
        {
#if !UNITY_EDITOR
            var list = Displays;
            if (list.Count < 2) return;
            int t = TargetMonitor;
            var target = list[t];
            if (CurrentMonitor == t) return;
            var mode = Screen.fullScreenMode;
            if (mode == FullScreenMode.Windowed) mode = FullScreenMode.FullScreenWindow;
            var op = Screen.MoveMainWindowTo(target, Vector2Int.zero);
            if (op == null) return;
            op.completed += _ => Screen.SetResolution(target.width, target.height, mode);
#endif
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
        public static int RoundsPerGame { get { return Mathf.Clamp(Settings.roundsPerGame, 1, 60); } }
        /// <summary>한 판 + 쉬는 시간 (게임당 시간을 늘리고 줄이는 한 칸)</summary>
        public static int CycleSeconds { get { return RoundSeconds + GapSeconds; } }
        /// <summary>자동: 한 게임에 머무는 시간</summary>
        public static int GameSeconds { get { return RoundsPerGame * CycleSeconds; } }

        /// <summary>자동: 지금 게임에서 끝낸 판 수</summary>
        public static int RoundsDone { get; private set; }

        /// <summary>자동: 한 판이 끝나고 쉬는 시간이 지났을 때. 이 게임을 한 판 더 하면 true, 다음 게임으로 넘어가면 false</summary>
        public static bool FinishRound()
        {
            RoundsDone++;
            if (RoundsDone < RoundsPerGame) return true;
            Next();
            return false;
        }

        /// <summary>자동: 지금 판이 이 게임의 마지막 판인가</summary>
        public static bool LastRoundHere { get { return RoundsDone + 1 >= RoundsPerGame; } }

        static bool sequence;
        static readonly List<int> playlist = new List<int>();
        static int index;
        public static bool BootHandled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = false; sequence = false; playlist.Clear(); index = 0; data = null; BootHandled = false; RoundsDone = 0;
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
            RoundsDone = 0;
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
}
