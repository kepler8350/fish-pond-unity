using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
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
                if (Installing) return "센서 설치 중… (검은 창이 끝날 때까지)";
                if (Calibrating) return "센서 보정 중";
                if (Running) return Calibrated ? "센서 켜짐" : "센서 켜짐 (보정 필요)";
                if (probe == 0) return "파이썬 3.12를 설치해 주세요";
                if (probe == 1) return NewerPython ? "파이썬 3.12가 필요해요 (지금 " + pyVersion + ")" : "센서 설치가 필요해요";
                if (!string.IsNullOrEmpty(lastError)) return "센서 오류: " + lastError;
                if (proc != null) return LogReason() ?? "센서가 꺼졌어요 (카메라 연결 확인)";
                return "센서 꺼짐";
            }
        }

        // ---------------------------------------------------------------- 파이썬 찾기·설치 확인
        // 새 PC에 실행파일만 복사하면 파이썬이나 카메라 패키지가 없어서 센서가 바로 꺼짐 → 미리 확인해서 알려 줌
        static string pyExe = "py", pyPrefix = "-3 ", pyVersion = "";
        static int probe = -1;   // -1 아직 모름, 0 파이썬 없음, 1 파이썬은 있는데 패키지 없음, 2 준비됨
        static Process setupProc;

        /// <summary>파이썬은 있는데 센서 패키지(pyrealsense2·opencv·numpy)가 없음 → 「센서 설치」</summary>
        public static bool NeedsInstall { get { return probe == 1 && !NewerPython; } }
        /// <summary>파이썬이 없거나 너무 새 버전(3.13 이상, 카메라 패키지가 아직 없음) → 파이썬 3.12 설치 필요</summary>
        public static bool NoPython { get { return probe == 0 || (probe == 1 && NewerPython); } }
        public static bool Installing
        {
            get { try { return setupProc != null && !setupProc.HasExited; } catch (Exception) { return false; } }
        }
        static bool NewerPython
        {
            get
            {
                var v = pyVersion.Split('.');
                int major, minor;
                return v.Length >= 2 && int.TryParse(v[0], out major) && int.TryParse(v[1], out minor) && (major > 3 || (major == 3 && minor > 12));
            }
        }

        static int Run(string exe, string args, string dir, int timeoutMs, out string output)
        {
            output = "";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe, Arguments = args, WorkingDirectory = dir ?? "",
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                };
                if (exe.EndsWith("python.exe")) psi.EnvironmentVariables["PYTHONNOUSERSITE"] = "1";
                using (var p = Process.Start(psi))
                {
                    output = p.StandardOutput.ReadToEnd().Trim();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch (Exception) { } return -1; }
                    return p.ExitCode;
                }
            }
            catch (Exception) { return -2; }
        }

        /// <summary>쓸 파이썬을 고르고(3.12 우선) 패키지가 있는지 확인. 처음 한 번만 (몇 초)</summary>
        public static int Probe(bool force = false)
        {
            if (probe >= 0 && !force) return probe;
            probe = 0;
            var folder = Folder;
            // 1) 런처와 함께 들어 있는 파이썬 (tracker/python) — 설치 없이 바로
            if (folder != null)
            {
                var bundled = Path.Combine(folder, Path.Combine("python", "python.exe"));
                if (File.Exists(bundled))
                {
                    string ver, err;
                    if (Run(bundled, "-c \"import sys;print('%d.%d.%d' % sys.version_info[:3])\"", folder, 15000, out ver) == 0
                        && Run(bundled, "-c \"import pyrealsense2, cv2, numpy\"", folder, 30000, out err) == 0)
                    {
                        pyExe = bundled; pyPrefix = ""; pyVersion = ver; probe = 2;
                        Debug.Log("[FishPond] 런처에 들어 있는 센서용 파이썬을 씁니다 (" + ver + ")");
                        return probe;
                    }
                    Debug.LogWarning("[FishPond] 런처에 들어 있는 파이썬이 이 PC에서 안 돌아가요 → 설치된 파이썬을 찾습니다");
                }
            }
            // 2) 이 PC에 설치된 파이썬
            var tries = new[] { new[] { "py", "-3.12 " }, new[] { "py", "-3.11 " }, new[] { "py", "-3.10 " }, new[] { "py", "-3 " }, new[] { "python", "" } };
            foreach (var t in tries)
            {
                string ver;
                if (Run(t[0], t[1] + "-c \"import sys;print('%d.%d.%d' % sys.version_info[:3])\"", folder, 8000, out ver) != 0 || string.IsNullOrEmpty(ver)) continue;
                pyExe = t[0]; pyPrefix = t[1]; pyVersion = ver;
                string dummy;
                probe = Run(pyExe, pyPrefix + "-c \"import pyrealsense2, cv2, numpy\"", folder, 20000, out dummy) == 0 ? 2 : 1;
                Debug.Log("[FishPond] 센서용 파이썬: " + pyExe + " " + pyPrefix + "(" + ver + "), 패키지 " + (probe == 2 ? "있음" : "없음"));
                return probe;
            }
            Debug.LogWarning("[FishPond] 파이썬을 찾지 못했어요 (센서를 쓰려면 Python 3.12 설치)");
            return probe;
        }

        /// <summary>센서 설치: tracker 폴더의 setup_realsense.bat 를 보이는 창으로 실행 (인터넷 필요). 끝나면 다시 확인하고 센서를 켬</summary>
        public static void RunSetup()
        {
            var f = Folder;
            if (f == null || Installing) return;
            try
            {
                setupProc = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(f, "setup_realsense.bat"),
                    WorkingDirectory = f,
                    UseShellExecute = true,
                });
            }
            catch (Exception e) { lastError = "설치 파일을 열지 못했어요"; Debug.LogWarning("[FishPond] " + e.Message); }
        }

        /// <summary>센서 프로그램이 꺼졌을 때 touch_log.txt 에서 이유를 찾아 쉬운 말로</summary>
        static string LogReason(string file = "touch_log.txt")
        {
            try
            {
                var f = Folder;
                var path = f == null ? null : Path.Combine(f, file);
                if (path == null || !File.Exists(path)) return null;
                var lines = File.ReadAllLines(path);
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    var l = lines[i];
                    if (l.Contains("No module named") || l.Contains("ModuleNotFoundError") || l.Contains("pyrealsense2 가 없습니다"))
                        { probe = 1; return "센서 설치가 필요해요"; }
                    if (l.Contains("카메라를 찾지 못했")) return "카메라가 안 보여요 (USB 3 포트에 직접 꽂기)";
                    if (l.Contains("busy") || l.Contains("Busy") || l.Contains("power state")) return "다른 프로그램이 카메라를 쓰고 있어요";
                    if (l.Contains("[중단]") || l.Contains("[문제]") || l.Contains("Error:"))
                    {
                        var t = l.Replace("[중단]", "").Replace("[문제]", "").Trim();
                        return "센서 오류: " + (t.Length > 40 ? t.Substring(0, 40) + "…" : t);
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        static bool Launch(string args, out Process p)
        {
            p = null;
            var folder = Folder;
            if (folder == null) { lastError = "tracker 폴더 없음"; return false; }
            if (Probe() != 2) return false;   // 파이썬·패키지가 없으면 켜지 않고 상태에 이유를 보여 줌
            try
            {
                // 검은 명령 창은 띄우지 않음
                var psi = new ProcessStartInfo
                {
                    FileName = pyExe,
                    Arguments = pyPrefix + "realsense_touch.py " + args,
                    WorkingDirectory = folder,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                if (pyExe.EndsWith("python.exe")) psi.EnvironmentVariables["PYTHONNOUSERSITE"] = "1";   // 이 PC의 다른 파이썬 패키지와 섞이지 않게
                p = Process.Start(psi);
                lastError = null;
                checkedAt = -999f;
                Debug.Log("[FishPond] 센서 프로그램: " + pyExe + " " + psi.Arguments + " (" + folder + ")");
                return true;
            }
            catch (Exception e) { lastError = "파이썬을 실행하지 못했어요"; Debug.LogWarning("[FishPond] " + pyExe + " 실행 실패: " + e.Message); }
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
        // ---------------------------------------------------------------- 자동 보정
        // 보정 프로그램이 127.0.0.1:7779 로 「show N」을 보내면 런처가 버튼을 켬:
        // 0 = 모두 끔(검정), 1~4 = 그 버튼만 밝게, 5 = 모두 켬. 카메라가 밝아진 자리를 찾아 저장 → 모니터가 하나여도 클릭 없이 보정
        const int CalibPort = 7779;
        static volatile int calShow = 5;
        static Thread calThread;
        static UdpClient calUdp;

        /// <summary>보정 화면에 켤 버튼: 0 없음, 1~4 그 버튼만, 5 모두</summary>
        public static int CalibrationShow { get { return calShow; } }

        static void StartCalibListener()
        {
            StopCalibListener();
            calShow = 5;
            try
            {
                calUdp = new UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, CalibPort));
                calThread = new Thread(() =>
                {
                    var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    while (true)
                    {
                        try
                        {
                            var msg = Encoding.UTF8.GetString(calUdp.Receive(ref ep)).Trim();
                            int n;
                            if (msg.StartsWith("show ") && int.TryParse(msg.Substring(5), out n)) calShow = Mathf.Clamp(n, 0, 5);
                        }
                        catch (Exception) { return; }   // 소켓을 닫으면 끝
                    }
                }) { IsBackground = true, Name = "TouchCalibListener" };
                calThread.Start();
            }
            catch (Exception e) { Debug.LogWarning("[FishPond] 자동 보정 포트를 열지 못했어요: " + e.Message); }
        }

        static void StopCalibListener()
        {
            try { if (calUdp != null) calUdp.Close(); } catch (Exception) { }
            calUdp = null;
            calThread = null;
            calShow = 5;
        }

        public static void StartCalibration()
        {
            if (Calibrating) return;
            Stop();
            StartCalibListener();
            var path = ButtonsPath;
            calibFileTimeBefore = path != null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            CalibrationMessage = null;
            Launch("--calibrate-buttons --auto --delay 1.5 --parent-pid " + MyPid, out calibProc);
            if (calibProc == null) StopCalibListener();
        }

        public static void CancelCalibration()
        {
            Stop();
            StopCalibListener();
            CalibrationMessage = "보정을 취소했어요";
            CalibrationSucceeded = false;
        }

        /// <summary>런처가 매 프레임 부름: 보정이 끝났는지 확인 → 성공이면 센서를 켬</summary>
        public static void Poll()
        {
            if (setupProc != null && !Installing)
            {
                setupProc = null;
                Probe(true);
                if (probe == 2 && LauncherSession.Settings.touchCamera) Start();
            }
            if (calibProc == null) return;
            bool done;
            try { done = calibProc.HasExited; } catch (Exception) { done = true; }
            if (!done) return;
            calibProc = null;
            StopCalibListener();
            var path = ButtonsPath;
            bool ok = path != null && File.Exists(path) && File.GetLastWriteTimeUtc(path) > calibFileTimeBefore;
            CalibrationSucceeded = ok;
            CalibrationMessage = ok ? "보정 완료! 센서를 켰어요"
                : "보정 실패: " + (LogReason("touch_log_calibrate.txt") ?? "버튼을 찾지 못했어요 (바닥이 너무 밝거나 카메라가 버튼을 못 봐요)");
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
            setupProc = null;
            probe = -1;
            lastError = null;
            showWindow = false;
            checkedAt = -999f;
            CalibrationMessage = null;
            Application.quitting -= Stop;
            Application.quitting += Stop;
        }
    }
}
