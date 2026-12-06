using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FishPond
{
    /// <summary>
    /// RealSense 바닥 터치 인식 프로그램(tracker/realsense_touch.py)을 창 없이 켜고 끕니다.
    ///  · 실행파일: BadaGames.exe 옆의 tracker 폴더 (빌드할 때 함께 복사됨)
    ///  · 에디터: 프로젝트의 tools/tracker 폴더
    /// 프로그램은 런처가 꺼지면 스스로 끝납니다 (--parent-pid).
    /// 처음 한 번 tracker 폴더의 setup_realsense.bat(설치) → touch_calibrate.bat(보정)을 해 두어야 합니다.
    /// </summary>
    public static class TouchCamera
    {
        static Process proc;
        static string lastError;

        /// <summary>
        /// 터치 프로그램 폴더. 보정 파일(touch_buttons.json)이 있는 쪽을 먼저 씀:
        /// 실행파일 옆 tracker → 프로젝트의 tools/tracker (실행파일이 Builds/Launcher 에 있을 때 ../../tools/tracker)
        /// </summary>
        public static string Folder
        {
            get
            {
                var root = Path.GetDirectoryName(Application.dataPath);
                var candidates = new[]
                {
                    Path.Combine(root, "tracker"),
                    Path.Combine(root, Path.Combine("tools", "tracker")),
                    Path.GetFullPath(Path.Combine(root, Path.Combine("..", Path.Combine("..", Path.Combine("tools", "tracker"))))),
                };
                foreach (var c in candidates)
                    if (File.Exists(Path.Combine(c, "realsense_touch.py")) && File.Exists(Path.Combine(c, "touch_buttons.json"))) return c;
                foreach (var c in candidates)
                    if (File.Exists(Path.Combine(c, "realsense_touch.py"))) return c;
                return null;
            }
        }

        public static bool Available { get { return Folder != null; } }
        public static bool Calibrated
        {
            get
            {
                var f = Folder;
                return f != null && (File.Exists(Path.Combine(f, "touch_buttons.json")) || File.Exists(Path.Combine(f, "touch_calib.json")));
            }
        }

        /// <summary>터치 프로그램이 남긴 프로세스 번호 (tracker/touch.pid)</summary>
        static Process PidProcess()
        {
            var f = Folder;
            if (f == null) return null;
            var path = Path.Combine(f, "touch.pid");
            try
            {
                if (!File.Exists(path)) return null;
                int pid;
                if (!int.TryParse(File.ReadAllText(path).Trim(), out pid)) return null;
                var p = Process.GetProcessById(pid);
                if (p.HasExited || p.ProcessName.IndexOf("python", StringComparison.OrdinalIgnoreCase) < 0) return null;
                return p;
            }
            catch (Exception) { return null; }
        }

        static float checkedAt = -999f;
        static bool running;

        /// <summary>켜져 있나 (1초에 한 번만 확인)</summary>
        public static bool Running
        {
            get
            {
                if (Time.unscaledTime - checkedAt < 1f) return running;
                checkedAt = Time.unscaledTime;
                running = false;
                try { if (proc != null && !proc.HasExited) running = true; }
                catch (Exception) { }
                if (!running) running = PidProcess() != null;
                return running;
            }
        }

        public static string Status
        {
            get
            {
                if (!Available) return "터치 카메라 프로그램이 없어요";
                if (Running) return Calibrated ? "터치 카메라 켜짐" : "터치 카메라 켜짐 (보정 전)";
                if (!string.IsNullOrEmpty(lastError)) return "터치 카메라 오류: " + lastError;
                if (proc != null) return "터치 카메라가 꺼졌어요 (설치·연결 확인)";
                return "터치 카메라 꺼짐";
            }
        }

        /// <summary>창 없이 켬. 이미 켜져 있으면 그대로.</summary>
        public static void Start()
        {
            if (Running) return;
            var folder = Folder;
            if (folder == null) { lastError = "tracker 폴더 없음"; return; }
            int pid;
            try { pid = Process.GetCurrentProcess().Id; } catch (Exception) { pid = 0; }
            string script = "realsense_touch.py --parent-pid " + pid;
            // 파이썬 실행기(py)가 있으면 py -3, 없으면 python
            foreach (var exe in new[] { "py", "python" })
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = (exe == "py" ? "-3 " : "") + script,
                        WorkingDirectory = folder,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    proc = Process.Start(psi);
                    lastError = null;
                    checkedAt = -999f;
                    Debug.Log("[FishPond] 터치 카메라 시작: " + exe + " " + psi.Arguments + " (" + folder + ")");
                    return;
                }
                catch (Exception e) { lastError = "파이썬을 찾지 못했어요"; Debug.LogWarning("[FishPond] " + exe + " 실행 실패: " + e.Message); }
            }
        }

        public static void Stop()
        {
            // py 실행기가 띄운 진짜 파이썬까지 끔
            var p = PidProcess();
            try { if (p != null) p.Kill(); } catch (Exception) { }
            try { if (proc != null && !proc.HasExited) proc.Kill(); } catch (Exception) { }
            proc = null;
            checkedAt = -999f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            proc = null;
            lastError = null;
            checkedAt = -999f;
            Application.quitting -= Stop;
            Application.quitting += Stop;
        }
    }
}
