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
            public string selected = "0,1,2,3";
            public bool autoRunOnBoot = false; // 자동: 프로그램을 켜면 바로 자동 실행
            public int controlMode = 0;        // 0 버튼: 뜰채가 저절로 다니고 내 앞 버튼을 눌러 잡기, 1 뜰채를 직접 움직이기
            public float netScale = 1f;        // 뜰채 크기 배율 (0.5 ~ 2)
            public float itemScale = 1f;       // 생물·쓰레기 크기 배율 (0.5 ~ 2)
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
}
