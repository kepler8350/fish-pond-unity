using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FishPond
{
    /// <summary>
    /// RealSense 바닥 터치 센서 프로그램(tracker/realsense_touch.py)을 런처에서 켜고 끄고 보정합니다.
    ///  · 검은 명령 창은 항상 숨김. 카메라 창은 「카메라 창 보기」를 켰을 때만 보임 (기본 숨김)
    ///  · 센서를 켜 두면 게임으로 넘어가도 계속 돌고, 런처(프로그램)를 끄면 같이 꺼짐 (--parent-pid)
    ///  · 보정: 런처가 프로젝터에 버튼 4개를 그려 두고, PC 화면의 카메라 창에서 그 가운데를 1→4 클릭
    /// 폴더: 실행파일 옆 tracker → 프로젝트의 tools/tracker (보정 파일이 있는 쪽 먼저)
    /// </summary>
    public static class TouchCamera
    {
        const int CommandPort = 7778;
        const string ButtonsFile = "touch_buttons.json";

        static Process proc, calibProc;
        static string lastError;
        static bool showWindow;
        static DateTime calibFileTimeBefore;

        /// <summary>보정이 막 끝났을 때 결과 (런처가 한 번 보여 주고 지움)</summary>
        public static string CalibrationMessage;
        public static bool CalibrationSucceeded;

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
                    if (File.Exists(Path.Combine(c, "realsense_touch.py")) && File.Exists(Path.Combine(c, ButtonsFile))) return c;
                foreach (var c in candidates)
                    if (File.Exists(Path.Combine(c, "realsense_touch.py"))) return c;
                return null;
            }
        }

        public static bool Available { get { return Folder != null; } }

        static string ButtonsPath { get { var f = Folder; return f == null ? null : Path.Combine(f, ButtonsFile); } }

        public static bool Calibrated { get { var p = ButtonsPath; return p != null && File.Exists(p); } }

        /// <summary>센서 프로그램이 남긴 프로세스 번호 (tracker/touch.pid)</summary>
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

        /// <summary>센서가 켜져 있나 (1초에 한 번만 확인)</summary>
        public static bool Running
        {
            get
            {
                if (Calibrating) return false;
                if (Time.unscaledTime - checkedAt < 1f) return running;
                checkedAt = Time.unscaledTime;
                running = false;
                try { if (proc != null && !proc.HasExited) running = true; }
                catch (Exception) { }
                if (!running) running = PidProcess() != null;
                return running;
            }
        }

        public static bool Calibrating
        {
            get
            {
                try { return calibProc != null && !calibProc.HasExited; }
                catch (Exception) { return false; }
            }
        }

        public static bool ShowWindow { get { return showWindow; } }

        public static string Status
        {
            get
            {
                if (!Available) return "센서 프로그램이 없어요";
                if (Calibrating) return "센서 보정 중";
                if (Running) return Calibrated ? "센서 켜짐" : "센서 켜짐 (보정 필요)";
                if (!string.IsNullOrEmpty(lastError)) return "센서 오류: " + lastError;
                if (proc != null) return "센서가 꺼졌어요 (카메라 연결 확인)";
                return "센서 꺼짐";
            }
        }

        static bool Launch(string args, out Process p)
        {
            p = null;
            var folder = Folder;
            if (folder == null) { lastError = "tracker 폴더 없음"; return false; }
            // 파이썬 실행기(py)가 있으면 py -3, 없으면 python. 검은 명령 창은 띄우지 않음
            foreach (var exe in new[] { "py", "python" })
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = (exe == "py" ? "-3 " : "") + "realsense_touch.py " + args,
                        WorkingDirectory = folder,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    p = Process.Start(psi);
                    lastError = null;
                    checkedAt = -999f;
                    Debug.Log("[FishPond] 센서 프로그램: " + exe + " " + psi.Arguments + " (" + folder + ")");
                    return true;
                }
                catch (Exception e) { lastError = "파이썬을 찾지 못했어요"; Debug.LogWarning("[FishPond] " + exe + " 실행 실패: " + e.Message); }
            }
            return false;
        }

        static int MyPid
        {
            get { try { return Process.GetCurrentProcess().Id; } catch (Exception) { return 0; } }
        }

        /// <summary>센서 켜기 (이미 켜져 있으면 그대로). 카메라 창은 ShowWindow 설정대로.</summary>
        public static void Start(float delaySec = 0f)
        {
            if (Running || Calibrating) return;
            string a = "--parent-pid " + MyPid;
            if (showWindow) a += " --show";
            if (delaySec > 0f) a += " --delay " + delaySec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            Launch(a, out proc);
        }

        public static void Stop()
        {
            Send("quit");
            // py 실행기가 띄운 진짜 파이썬까지 끔
            var p = PidProcess();
            try { if (p != null) p.Kill(); } catch (Exception) { }
            try { if (proc != null && !proc.HasExited) proc.Kill(); } catch (Exception) { }
            try { if (calibProc != null && !calibProc.HasExited) calibProc.Kill(); } catch (Exception) { }
            proc = null;
            calibProc = null;
            checkedAt = -999f;
        }

        /// <summary>카메라 창 보이기·숨기기 (센서가 켜져 있으면 바로 반영)</summary>
        public static void SetShowWindow(bool on)
        {
            showWindow = on;
            Send(on ? "show 1" : "show 0");
        }

        /// <summary>빈 바닥 다시 기억 (바닥 위에 아무도 없을 때)</summary>
        public static void Relearn() { Send("rebg"); }

        static void Send(string msg)
        {
            try
            {
                using (var u = new UdpClient())
                {
                    var b = Encoding.UTF8.GetBytes(msg);
                    u.Send(b, b.Length, "127.0.0.1", CommandPort);
                }
            }
            catch (Exception) { }
        }

        /// <summary>보정 시작: 센서를 끄고 보정 창(카메라 화면)을 띄움</summary>
        public static void StartCalibration()
        {
            if (Calibrating) return;
            Stop();
            var path = ButtonsPath;
            calibFileTimeBefore = path != null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            CalibrationMessage = null;
            Launch("--calibrate-buttons --delay 1.5 --parent-pid " + MyPid, out calibProc);
        }

        public static void CancelCalibration()
        {
            Stop();
            CalibrationMessage = "보정을 취소했어요";
            CalibrationSucceeded = false;
        }

        /// <summary>런처가 매 프레임 부름: 보정이 끝났는지 확인 → 성공이면 센서를 켬</summary>
        public static void Poll()
        {
            if (calibProc == null) return;
            bool done;
            try { done = calibProc.HasExited; } catch (Exception) { done = true; }
            if (!done) return;
            calibProc = null;
            var path = ButtonsPath;
            bool ok = path != null && File.Exists(path) && File.GetLastWriteTimeUtc(path) > calibFileTimeBefore;
            CalibrationSucceeded = ok;
            CalibrationMessage = ok ? "보정 완료! 센서를 켰어요" : "보정이 저장되지 않았어요 (버튼 4개를 모두 클릭해야 해요)";
            if (ok)
            {
                LauncherSession.Settings.touchCamera = true;
                LauncherSession.Save();
            }
            if (LauncherSession.Settings.touchCamera) Start(1.5f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            proc = null;
            calibProc = null;
            lastError = null;
            showWindow = false;
            checkedAt = -999f;
            CalibrationMessage = null;
            Application.quitting -= Stop;
            Application.quitting += Stop;
        }
    }
}
