using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FishPond.EditorTools
{
    /// <summary>
    /// 상단 메뉴 "Fish Pond".
    /// 두 게임은 씬이 따로 있고, 실행파일도 따로 만들어집니다.
    ///   뜰채 바다   → Assets/FishPond/Scenes/FishPond.unity     → Builds/FishPond/FishPond.exe
    ///   상어 구조대 → Assets/FishPond/Scenes/SharkRescue.unity  → Builds/SharkRescue/SharkRescue.exe
    ///   바다 청소대 → Assets/FishPond/Scenes/OceanCleanup.unity → Builds/OceanCleanup/OceanCleanup.exe
    ///   거북이 알 지키기 → Assets/FishPond/Scenes/TurtleNest.unity → Builds/TurtleNest/TurtleNest.exe
    ///   게임 런처(네 게임 포함) → Assets/FishPond/Scenes/Launcher.unity → Builds/Launcher/BadaGames.exe
    /// </summary>
    [InitializeOnLoad]
    public static class FishPondMenu
    {
        public const string ScenePath = "Assets/FishPond/Scenes/FishPond.unity";
        public const string SharkScenePath = "Assets/FishPond/Scenes/SharkRescue.unity";
        public const string CleanupScenePath = "Assets/FishPond/Scenes/OceanCleanup.unity";
        public const string TurtleScenePath = "Assets/FishPond/Scenes/TurtleNest.unity";
        public const string LauncherScenePath = "Assets/FishPond/Scenes/Launcher.unity";
        static readonly string[] LauncherBuildScenes = { LauncherScenePath, ScenePath, SharkScenePath, CleanupScenePath, TurtleScenePath };
        public const string CatalogPath = "Assets/FishPond/Resources/FishPond/SpeciesCatalog.asset";
        const string FreeAssetsUrl = "https://assetstore.unity.com/3d/characters/animals/fish?free=true&orderBy=6";

        static FishPondMenu()
        {
            EditorApplication.delayCall += AutoOpen;
        }

        static void AutoOpen()
        {
            if (SessionState.GetBool("FishPond.AutoOpened", false)) return;
            SessionState.SetBool("FishPond.AutoOpened", true);
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            EnsureScene(SharkScenePath, typeof(SharkRescueGame), false);
            EnsureScene(CleanupScenePath, typeof(OceanCleanupGame), false);
            EnsureScene(TurtleScenePath, typeof(TurtleNestGame), false);
            EnsureScene(LauncherScenePath, typeof(GameLauncher), false);
            SyncBuildScenes();
            if (!string.IsNullOrEmpty(SceneManager.GetActiveScene().path)) return;
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else EnsureScene(ScenePath, typeof(FishPondGame), true);
        }

        /// <summary>씬이 없으면 만듭니다. open=false면 현재 씬을 건드리지 않고 따로 만듭니다.</summary>
        static void EnsureScene(string path, System.Type game, bool open)
        {
            if (File.Exists(path))
            {
                if (!open) return;
                var opened = EditorSceneManager.OpenScene(path);
                // 스크립트 연결이 끊긴 씬이면 게임 컴포넌트를 다시 붙임
                if (UnityEngine.Object.FindAnyObjectByType(game) == null)
                {
                    foreach (var root in opened.GetRootGameObjects()) if (root.name == game.Name) UnityEngine.Object.DestroyImmediate(root);
                    var fix = new GameObject(game.Name);
                    fix.AddComponent(game);
                    EditorSceneManager.SaveScene(opened);
                    Debug.Log("[FishPond] 씬의 게임 컴포넌트를 다시 연결했습니다: " + path);
                }
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var mode = open ? NewSceneMode.Single : NewSceneMode.Additive;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
            var go = new GameObject(game.Name);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent(game);
            EditorSceneManager.SaveScene(scene, path);
            if (!open) EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.Refresh();
            Debug.Log("[FishPond] 씬을 만들었습니다: " + path);
        }

        /// <summary>에디터에서 런처로 Play 할 때도 게임 씬을 불러올 수 있게 빌드 목록을 맞춤 (런처가 첫 번째)</summary>
        static void SyncBuildScenes()
        {
            var list = new List<EditorBuildSettingsScene>();
            foreach (var p in LauncherBuildScenes) if (File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
            var cur = EditorBuildSettings.scenes;
            bool same = cur.Length == list.Count;
            for (int i = 0; same && i < list.Count; i++) same = cur[i].path == list[i].path && cur[i].enabled;
            if (!same) EditorBuildSettings.scenes = list.ToArray();
        }

        [MenuItem("Fish Pond/게임 런처 씬 열기", priority = -1)]
        static void OpenLauncher() { OpenScene(LauncherScenePath, typeof(GameLauncher)); SyncBuildScenes(); }

        [MenuItem("Fish Pond/뜰채 바다 씬 열기", priority = 0)]
        static void OpenFishPond() { OpenScene(ScenePath, typeof(FishPondGame)); }

        [MenuItem("Fish Pond/상어 구조대 씬 열기", priority = 1)]
        static void OpenSharkRescue() { OpenScene(SharkScenePath, typeof(SharkRescueGame)); }

        [MenuItem("Fish Pond/바다 청소대 씬 열기", priority = 2)]
        static void OpenCleanup() { OpenScene(CleanupScenePath, typeof(OceanCleanupGame)); }

        [MenuItem("Fish Pond/거북이 알 지키기 씬 열기", priority = 3)]
        static void OpenTurtle() { OpenScene(TurtleScenePath, typeof(TurtleNestGame)); }

        static void OpenScene(string path, System.Type game)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureScene(path, game, true);
        }

        // ---------------------------------------------------------------- 실행파일
        [MenuItem("Fish Pond/실행파일 만들기 - 게임 런처 (네 게임 포함)", priority = 9)]
        public static void BuildLauncher()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureScene(ScenePath, typeof(FishPondGame), false);
            EnsureScene(SharkScenePath, typeof(SharkRescueGame), false);
            EnsureScene(CleanupScenePath, typeof(OceanCleanupGame), false);
            EnsureScene(TurtleScenePath, typeof(TurtleNestGame), false);
            EnsureScene(LauncherScenePath, typeof(GameLauncher), false);
            SyncBuildScenes();
            const string exe = "Builds/Launcher/BadaGames.exe";
            if (Build("바다 놀이 게임", LauncherBuildScenes, exe)) EditorUtility.RevealInFinder(Path.GetFullPath(exe));
        }

        [MenuItem("Fish Pond/실행파일 만들기 (네 게임 모두)", priority = 10)]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var current = SceneManager.GetActiveScene().path;
            EnsureScene(ScenePath, typeof(FishPondGame), false);
            EnsureScene(SharkScenePath, typeof(SharkRescueGame), false);
            bool a = Build("뜰채 바다", ScenePath, "Builds/FishPond/FishPond.exe");
            bool b = Build("상어 구조대", SharkScenePath, "Builds/SharkRescue/SharkRescue.exe");
            EnsureScene(CleanupScenePath, typeof(OceanCleanupGame), false);
            b &= Build("바다 청소대", CleanupScenePath, "Builds/OceanCleanup/OceanCleanup.exe");
            EnsureScene(TurtleScenePath, typeof(TurtleNestGame), false);
            b &= Build("거북이 알 지키기", TurtleScenePath, "Builds/TurtleNest/TurtleNest.exe");
            if (!string.IsNullOrEmpty(current) && File.Exists(current)) EditorSceneManager.OpenScene(current);
            string msg = (a && b) ? "네 게임 실행파일을 만들었습니다:\n" + Path.GetFullPath("Builds")
                                   : "빌드 중 오류가 있었습니다. Console 창을 확인하세요.";
            Debug.Log("[FishPond] " + msg);
            if (a && b) EditorUtility.RevealInFinder(Path.GetFullPath("Builds/FishPond/FishPond.exe"));
        }

        [MenuItem("Fish Pond/실행파일 만들기 - 뜰채 바다만", priority = 11)]
        static void BuildFishPond() { EnsureScene(ScenePath, typeof(FishPondGame), false); Build("뜰채 바다", ScenePath, "Builds/FishPond/FishPond.exe"); }

        [MenuItem("Fish Pond/실행파일 만들기 - 상어 구조대만", priority = 12)]
        static void BuildShark() { EnsureScene(SharkScenePath, typeof(SharkRescueGame), false); Build("상어 구조대", SharkScenePath, "Builds/SharkRescue/SharkRescue.exe"); }

        [MenuItem("Fish Pond/실행파일 만들기 - 바다 청소대만", priority = 13)]
        static void BuildCleanup() { EnsureScene(CleanupScenePath, typeof(OceanCleanupGame), false); Build("바다 청소대", CleanupScenePath, "Builds/OceanCleanup/OceanCleanup.exe"); }

        [MenuItem("Fish Pond/실행파일 만들기 - 거북이 알 지키기만", priority = 14)]
        static void BuildTurtle() { EnsureScene(TurtleScenePath, typeof(TurtleNestGame), false); Build("거북이 알 지키기", TurtleScenePath, "Builds/TurtleNest/TurtleNest.exe"); }

        static bool Build(string productName, string scene, string exePath) { return Build(productName, new[] { scene }, exePath); }

        static bool Build(string productName, string[] scenes, string exePath)
        {
            var oldName = PlayerSettings.productName;
            // 이전 빌드가 중간에 멈춰 게임 이름이 남아 있으면 프로젝트 이름으로 되돌림
            if (oldName == "뜰채 바다" || oldName == "상어 구조대" || oldName == "바다 청소대" || oldName == "거북이 알 지키기" || oldName == "바다 놀이 게임") oldName = "fish-pond-unity";
            var oldMode = PlayerSettings.fullScreenMode;
            try
            {
                PlayerSettings.productName = productName;
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                var opts = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = exePath,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None
                };
                var report = BuildPipeline.BuildPlayer(opts);
                bool ok = report.summary.result == BuildResult.Succeeded;
                Debug.Log("[FishPond] " + productName + " 빌드 " + (ok ? "성공" : "실패: " + report.summary.result) + " → " + exePath);
                // CC BY 3D 모델 출처 표기를 실행파일 옆에 함께 넣음
                if (ok && File.Exists("CREDITS.md"))
                    File.Copy("CREDITS.md", Path.Combine(Path.GetDirectoryName(exePath), "CREDITS.md"), true);
                if (ok) CopyTracker(Path.Combine(Path.GetDirectoryName(exePath), "tracker"));
                // 런처에는 센서용 파이썬(카메라 패키지 포함)을 통째로 넣음 → 다른 PC에 Builds 폴더만 복사해도 설치 없이 센서가 동작
                if (ok && exePath.Replace('\\', '/').Contains("/Launcher/")) BundlePython(Path.Combine(Path.GetDirectoryName(exePath), "tracker"));
                return ok;
            }
            finally
            {
                PlayerSettings.productName = oldName;
                PlayerSettings.fullScreenMode = oldMode;
                AssetDatabase.SaveAssets();   // 빌드 중 저장된 게임 이름이 ProjectSettings에 남지 않게
            }
        }

        /// <summary>카메라 추적·RealSense 터치 프로그램을 실행파일 옆 tracker 폴더로 복사 (보정·설정 파일은 이미 있으면 그대로 둠)</summary>
        static void CopyTracker(string dst)
        {
            const string src = "tools/tracker";
            if (!Directory.Exists(src)) return;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                var name = Path.GetFileName(f);
                var ext = Path.GetExtension(f).ToLowerInvariant();
                var to = Path.Combine(dst, name);
                if (name.StartsWith("touch_log")) continue;   // 이 PC의 실행 기록은 안 옮김
                if (ext == ".py" || ext == ".bat" || ext == ".txt") File.Copy(f, to, true);
                else if (ext == ".json" && !File.Exists(to)) File.Copy(f, to, false);
            }
        }

        // ---------------------------------------------------------------- 센서용 파이썬 묶기
        static int RunPy(string exe, string args, out string output)
        {
            output = "";
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe, Arguments = args, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    output = p.StandardOutput.ReadToEnd().Trim();
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(600000);
                    if (p.ExitCode != 0 && !string.IsNullOrEmpty(err)) output += "\n" + err.Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception e) { output = e.Message; return -1; }
        }

        /// <summary>
        /// 이 PC에서 센서가 동작하는 파이썬(3.10~3.12, pyrealsense2·opencv·numpy 포함)을 tracker/python 으로 복사.
        /// 다른 PC에서는 런처가 이 파이썬을 먼저 씀 → 파이썬·패키지 설치가 필요 없음.
        /// 이미 같은 것이 들어 있으면 건너뜀 (python/bundle.txt 로 확인).
        /// </summary>
        static void BundlePython(string trackerDir)
        {
            string exe = null, pre = null, info = null;
            foreach (var t in new[] { new[] { "py", "-3.12 " }, new[] { "py", "-3.11 " }, new[] { "py", "-3.10 " }, new[] { "python", "" } })
            {
                string o;
                if (RunPy(t[0], t[1] + "-c \"import sys;print(sys.version_info[0]*100+sys.version_info[1])\"", out o) != 0) continue;
                int v;
                if (!int.TryParse(o.Trim(), out v) || v < 310 || v > 312) continue;
                exe = t[0]; pre = t[1];
                break;
            }
            if (exe == null)
            {
                Debug.LogWarning("[FishPond] 센서용 파이썬(3.10~3.12)을 이 PC에서 못 찾아 런처에 넣지 못했어요. 다른 PC에서는 런처의 「센서 설치」를 써야 해요.");
                return;
            }
            string chk;
            if (RunPy(exe, pre + "-c \"import pyrealsense2, cv2, numpy\"", out chk) != 0)
            {
                Debug.Log("[FishPond] 이 PC 파이썬에 센서 패키지를 설치합니다…");
                string o;
                RunPy(exe, pre + "-m pip install -r \"" + Path.GetFullPath("tools/tracker/requirements_realsense.txt") + "\"", out o);
                if (RunPy(exe, pre + "-c \"import pyrealsense2, cv2, numpy\"", out chk) != 0)
                {
                    Debug.LogWarning("[FishPond] 센서 패키지를 설치하지 못해 런처에 파이썬을 넣지 못했어요:\n" + chk);
                    return;
                }
            }
            // 파이썬 위치와 패키지 위치
            const string probe = "import sys, os, pyrealsense2, cv2, numpy, platform\n" +
                "print(sys.base_prefix)\n" +
                "for m in (pyrealsense2, cv2, numpy): print(os.path.dirname(os.path.dirname(os.path.abspath(m.__file__))))\n" +
                "print(platform.python_version(), numpy.__version__, cv2.__version__)";
            string tmp = Path.Combine(Path.GetTempPath(), "fishpond_pyprobe.py");
            File.WriteAllText(tmp, probe);
            if (RunPy(exe, pre + "\"" + tmp + "\"", out info) != 0) { Debug.LogWarning("[FishPond] 파이썬 정보를 못 읽었어요: " + info); return; }
            var lines = info.Replace("\r", "").Split('\n');
            if (lines.Length < 5) return;
            string basePrefix = lines[0].Trim();
            var siteDirs = new HashSet<string> { lines[1].Trim(), lines[2].Trim(), lines[3].Trim() };
            string stamp = basePrefix + " | " + lines[4].Trim();

            string dst = Path.Combine(trackerDir, "python");
            string stampFile = Path.Combine(dst, "bundle.txt");
            if (File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == stamp && File.Exists(Path.Combine(dst, "python.exe")))
            {
                Debug.Log("[FishPond] 센서용 파이썬이 이미 들어 있어요 (" + stamp + ")");
                return;
            }
            try
            {
                EditorUtility.DisplayProgressBar("센서용 파이썬 넣는 중", basePrefix, 0.2f);
                if (Directory.Exists(dst)) Directory.Delete(dst, true);
                // 1) 파이썬 본체 (테스트·문서·tkinter 등 안 쓰는 것과 site-packages 는 빼고)
                var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "Lib/site-packages", "Lib/test", "Lib/idlelib", "Lib/tkinter", "Lib/turtledemo", "Lib/ensurepip",
                    "Lib/lib2to3", "Lib/pydoc_data", "tcl", "Doc", "Tools", "include", "libs", "Scripts",
                };
                CopyDir(basePrefix, dst, "", skip);
                // 2) 센서 패키지만 (pyrealsense2, cv2/opencv, numpy 와 그 DLL 폴더)
                EditorUtility.DisplayProgressBar("센서용 파이썬 넣는 중", "카메라 패키지", 0.6f);
                string sp = Path.Combine(dst, "Lib", "site-packages");
                Directory.CreateDirectory(sp);
                var prefixes = new[] { "pyrealsense2", "cv2", "numpy", "opencv_python" };
                foreach (var sd in siteDirs)
                {
                    if (!Directory.Exists(sd)) continue;
                    foreach (var e in Directory.GetFileSystemEntries(sd))
                    {
                        var n = Path.GetFileName(e).ToLowerInvariant();
                        bool want = false;
                        foreach (var px in prefixes) if (n.StartsWith(px)) want = true;
                        if (!want) continue;
                        if (Directory.Exists(e)) CopyDir(e, Path.Combine(sp, Path.GetFileName(e)), "", null);
                        else File.Copy(e, Path.Combine(sp, Path.GetFileName(e)), true);
                    }
                }
                // 3) Visual C++ 실행 DLL (새 PC에 없을 수 있음)
                string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
                foreach (var dll in new[] { "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll", "vcruntime140.dll", "vcruntime140_1.dll", "concrt140.dll" })
                {
                    var from = Path.Combine(sys32, dll);
                    var to = Path.Combine(dst, dll);
                    if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
                }
                File.WriteAllText(stampFile, stamp);
                // 4) 넣은 파이썬으로 바로 확인
                string ok;
                var bundled = Path.Combine(dst, "python.exe");
                int code = RunPy(bundled, "-s -c \"import pyrealsense2, cv2, numpy; print('ok')\"", out ok);
                if (code == 0) Debug.Log("[FishPond] 센서용 파이썬을 런처에 넣었어요 → " + dst + " (" + stamp + ")");
                else Debug.LogWarning("[FishPond] 런처에 넣은 파이썬 확인 실패: " + ok);
            }
            catch (Exception e) { Debug.LogWarning("[FishPond] 센서용 파이썬을 넣지 못했어요: " + e.Message); }
            finally { EditorUtility.ClearProgressBar(); }
        }

        static void CopyDir(string src, string dst, string rel, HashSet<string> skip)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                if (f.EndsWith(".pyc")) continue;
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            }
            foreach (var d in Directory.GetDirectories(src))
            {
                var name = Path.GetFileName(d);
                if (name == "__pycache__") continue;
                var r = rel.Length == 0 ? name : rel + "/" + name;
                if (skip != null && skip.Contains(r)) continue;
                CopyDir(d, Path.Combine(dst, name), r, skip);
            }
        }

        // ---------------------------------------------------------------- 기타
        static SpeciesCatalog LoadOrCreateCatalog()
        {
            var cat = AssetDatabase.LoadAssetAtPath<SpeciesCatalog>(CatalogPath);
            if (cat == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
                cat = ScriptableObject.CreateInstance<SpeciesCatalog>();
                AssetDatabase.CreateAsset(cat, CatalogPath);
                AssetDatabase.SaveAssets();
            }
            // 새로 추가된 생물이 있으면 목록에 보충
            foreach (var d in SpeciesDefaults.Create())
                if (!cat.species.Exists(s => s.id == d.id)) cat.species.Add(d);
            return cat;
        }

        [MenuItem("Fish Pond/생물 설정 에셋 열기 (에셋 교체용)", priority = 20)]
        static void CreateCatalog()
        {
            var cat = LoadOrCreateCatalog();
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            Selection.activeObject = cat;
            EditorGUIUtility.PingObject(cat);
        }

        // 가져온 에셋의 파일 이름에서 찾을 단어 (앞쪽이 우선)
        static readonly Dictionary<SpeciesId, string[]> Keywords = new Dictionary<SpeciesId, string[]>
        {
            { SpeciesId.Angelfish, new[] { "EmperorAngelfish", "Emperor", "Angelfish" } },
            { SpeciesId.Sardine, new[] { "Sardine" } },
            { SpeciesId.Clownfish, new[] { "Clownfish", "Clown_fish", "Clown" } },
            { SpeciesId.BlueTang, new[] { "BlueTang", "Blue_Tang", "Blue Tang", "Dory", "Surgeonfish" } },
            { SpeciesId.YellowTang, new[] { "YellowTang", "Yellow_Tang", "Yellow Tang" } },
            { SpeciesId.Butterflyfish, new[] { "Butterflyfish", "Butterfly_fish" } },
            { SpeciesId.Pufferfish, new[] { "Pufferfish", "Puffer" } },
            { SpeciesId.Lionfish, new[] { "Lionfish", "Lion_fish" } },
            { SpeciesId.SeaTurtle, new[] { "SeaTurtle", "Sea_Turtle", "Turtle" } },
            { SpeciesId.Stingray, new[] { "Stingray", "Eagle_Ray", "Eagle Ray", "Manta" } },
            { SpeciesId.Octopus, new[] { "Octopus" } },
            { SpeciesId.Squid, new[] { "Squid" } },
            { SpeciesId.Jellyfish, new[] { "Jellyfish" } },
            // 바다 청소대 쓰레기
            { SpeciesId.TrashBottle, new[] { "Plastic_Bottle", "PlasticBottle", "Water_Bottle", "Bottle" } },
            { SpeciesId.TrashBag, new[] { "Trash_Bag", "Plastic_Bag", "PlasticBag", "Shopping_Bag", "Carrier_Bag" } },
            { SpeciesId.TrashCan, new[] { "Soda_Can", "SodaCan", "Coke_Can", "Beer_Can", "Drink_Can", "Aluminum_Can" } },
            { SpeciesId.TrashCup, new[] { "Plastic_Cup", "PlasticCup", "Coffee_Cup", "Paper_Cup", "Cup" } },
            { SpeciesId.TrashNet, new[] { "Fishing_Net", "FishingNet", "Ghost_Net", "Net_Pile" } },
            { SpeciesId.TrashTire, new[] { "Tire", "Tyre" } },
            // 거북이 알 지키기
            { SpeciesId.Crab, new[] { "Crab" } },
            { SpeciesId.Seagull, new[] { "Seagull", "Gull" } },
            { SpeciesId.Hatchling, new[] { "Hatchling", "Baby_Turtle", "Baby_Sea_Turtle" } },
            { SpeciesId.TurtleEgg, new[] { "Turtle_Egg", "Egg" } },
        };

        /// <summary>
        /// Asset Store·Sketchfab 등에서 가져온 모델을 이름으로 찾아 생물에 연결합니다.
        /// 프리팹을 먼저 찾고, 없으면 모델(FBX 등)을 씁니다. 헤엄 애니메이터 컨트롤러도 함께 찾습니다.
        /// </summary>
        /// <summary>
        /// 브라우저 다운로드 폴더의 .glb(Sketchfab 등)를 Assets/Sketchfab 폴더로 한 번에 복사해 가져옵니다.
        /// 이미 프로젝트에 같은 이름이 있으면 건너뛰고, "이름 (1).glb"처럼 같은 파일을 여러 번 받은 것은 하나만 가져옵니다.
        /// </summary>
        [MenuItem("Fish Pond/다운로드 폴더의 glb 모델 가져오기", priority = 18)]
        public static void ImportDownloadedGlb()
        {
            var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!Directory.Exists(downloads)) { Debug.LogWarning("[FishPond] 다운로드 폴더를 찾지 못했습니다: " + downloads); return; }
            const string dest = "Assets/Sketchfab";
            Directory.CreateDirectory(dest);
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject"))
                existing.Add(Path.GetFileName(AssetDatabase.GUIDToAssetPath(guid)));
            var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            // 다운로드 폴더 바로 아래 + 한 단계 하위 폴더(Chrome 저장 위치가 Downloads\Asset 등인 경우).
            // 하위 폴더는 최근 14일 안에 받은 파일만 봅니다 (예전 다른 작업 파일이 섞이지 않게).
            var fileList = new List<string>(Directory.GetFiles(downloads, "*.glb"));
            var recent = DateTime.Now.AddDays(-14);
            foreach (var sub in Directory.GetDirectories(downloads))
            {
                try
                {
                    foreach (var f in Directory.GetFiles(sub, "*.glb"))
                        if (File.GetLastWriteTime(f) >= recent) fileList.Add(f);
                }
                catch (Exception) { }
            }
            var files = fileList.ToArray();
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var f in files) sizes[Path.GetFileName(f)] = new FileInfo(f).Length;
            var log = new StringBuilder("[FishPond] 다운로드 폴더 glb 가져오기\n");
            int n = 0;
            foreach (var f in files)
            {
                var name = Path.GetFileName(f);
                // "이름 (1).glb" 가 "이름.glb"와 같은 크기면 같은 파일을 또 받은 것
                var m = System.Text.RegularExpressions.Regex.Match(name, @"^(.*) \(\d+\)\.glb$");
                if (m.Success)
                {
                    long s0;
                    if (sizes.TryGetValue(m.Groups[1].Value + ".glb", out s0) && s0 == new FileInfo(f).Length) continue;
                    name = m.Groups[1].Value + "_" + System.Text.RegularExpressions.Regex.Match(name, @"\((\d+)\)").Groups[1].Value + ".glb";
                }
                name = name.Replace(' ', '_');
                if (existing.Contains(name) || existing.Contains(Path.GetFileName(f))) continue;
                File.Copy(f, Path.Combine(dest, name), true);
                existing.Add(name);
                log.AppendLine("  " + name);
                n++;
            }
            // 물결 빛(코스틱) 텍스처: Caustics.zip 의 frames/*.png
            foreach (var zipPath in Directory.GetFiles(downloads, "*.zip"))
            {
                if (Path.GetFileName(zipPath).IndexOf("caustic", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var cdir = Path.Combine(dest, "Caustics");
                Directory.CreateDirectory(cdir);
                using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
                {
                    foreach (var e in zip.Entries)
                    {
                        if (!e.FullName.StartsWith("frames/", StringComparison.OrdinalIgnoreCase) || !e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                        var target = Path.Combine(cdir, e.Name);
                        if (File.Exists(target)) continue;
                        using (var src = e.Open())
                        using (var dst = File.Create(target)) src.CopyTo(dst);
                        n++;
                    }
                }
                log.AppendLine("  물결 빛 프레임 ← " + Path.GetFileName(zipPath));
                break;
            }
            AssetDatabase.Refresh();
            log.AppendLine(n + "개를 " + dest + " 에 가져왔습니다. 이어서 \"가져온 실사 에셋 연결하기\"를 실행하세요.");
            Debug.Log(log.ToString());
        }

        [MenuItem("Fish Pond/가져온 실사 에셋 연결하기", priority = 19)]
        public static void AutoLink()
        {
            var cat = LoadOrCreateCatalog();
            var log = new StringBuilder("[FishPond] 실사 에셋 연결 결과\n");
            int linked = 0;
            foreach (var kv in Keywords)
            {
                var def = cat.species.Find(s => s.id == kv.Key);
                if (def == null) continue;
                GameObject model = null;
                string used = null;
                foreach (var kw in kv.Value)
                {
                    model = FindModel("t:Prefab", kw) ?? FindModel("t:GameObject", kw);
                    if (model != null) { used = kw; break; }
                }
                if (model == null) continue;
                if (def.prefabOverride != model)
                {
                    // 넓적한 몸(거북·가오리)은 위에서 본 모습, 나머지는 옆모습이 기본
                    def.prefabSideView = !(kv.Key == SpeciesId.SeaTurtle || kv.Key == SpeciesId.Stingray);
                    def.prefabRotation = Vector3.zero;
                }
                def.prefabOverride = model;
                if (EnsureLegacyAnimation(model)) log.AppendLine("  (애니메이션을 Legacy 방식으로 다시 가져옴: " + model.name + ")");
                ApplyKnownFix(model, ref def.prefabSideView, ref def.prefabRotation);
                // 바닥에 투사하므로 모든 생물은 위에서 내려다본 모습. 납작한 물고기는 옆구리가 살짝 보이게 기울임
                def.prefabSideView = false;
                bool flat = !SpeciesDefaults.IsFish(kv.Key);
                def.prefabTilt = flat ? 0f : 30f;
                var ctrl = FindController(used);
                if (ctrl != null) def.animatorController = ctrl;
                linked++;
                int fixedMats = RepairMaterials(model);
                log.AppendLine("  " + def.displayName + " ← " + AssetDatabase.GetAssetPath(model) + (ctrl != null ? "  (애니메이션: " + ctrl.name + ")" : "")
                    + (fixedMats > 0 ? "  (재질 " + fixedMats + "개를 기본 셰이더로 변환)" : ""));
            }
            // 상어 구조대의 상어
            GameObject shark = null;
            // 사용자가 고른 Tripo 상어(현실적인 상어 3d모델)를 먼저, 없으면 예전 백상아리
            foreach (var kw in new[] { "tripo_convert_7ff371d3", "Great_White_Shark", "GreatWhite", "White_Pointer", "Shark" })
            {
                shark = FindModel("t:Prefab", kw) ?? FindModel("t:GameObject", kw);
                if (shark != null) break;
            }
            if (shark != null)
            {
                if (cat.sharkPrefab != shark) { cat.sharkSideView = false; cat.sharkRotation = Vector3.zero; }
                cat.sharkPrefab = shark;
                ApplyKnownFix(shark, ref cat.sharkSideView, ref cat.sharkRotation);
                var sc = FindController("Shark");
                if (sc != null) cat.sharkController = sc;
                int fm = RepairMaterials(shark);
                linked++;
                log.AppendLine("  상어(상어 구조대) ← " + AssetDatabase.GetAssetPath(shark) + (fm > 0 ? "  (재질 " + fm + "개 변환)" : ""));
            }
            // 물: 바닥 모델 + 물결 빛 프레임
            GameObject bed = null;
            foreach (var kw in new[] { "sand_at_sunset_beach", "seabed", "sea_floor", "ocean_floor", "seafloor" })
            {
                bed = FindModel("t:GameObject", kw);
                if (bed != null) break;
            }
            if (bed != null) { cat.seabedPrefab = bed; RepairMaterials(bed); log.AppendLine("  물 바닥 ← " + AssetDatabase.GetAssetPath(bed)); linked++; }
            var frames = new List<Texture2D>();
            var framePaths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("caust_ t:Texture2D"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(p).StartsWith("caust_", StringComparison.OrdinalIgnoreCase)) framePaths.Add(p);
            }
            framePaths.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var p in framePaths)
            {
                // 반복 무늬로 쓰므로 Repeat, 밉맵 켬
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti != null && ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; ti.SaveAndReimport(); }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex != null) frames.Add(tex);
            }
            if (frames.Count > 0) { cat.causticFrames = frames; log.AppendLine("  물결 빛 프레임 " + frames.Count + "장"); linked++; }

            // 배경 장식 (산호·바위·해초 등): 이름으로 찾은 모델을 모두 목록에 추가
            linked += LinkDecor(cat, log);
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            if (linked == 0) log.AppendLine("  연결할 모델을 찾지 못했습니다. 에셋을 먼저 가져오세요 (Window > Package Management > My Assets).");
            // 진단: 가져온 에셋 폴더의 모델·프리팹 목록
            log.AppendLine("가져온 모델·프리팹 (FishPond 제외):");
            int shown = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/FishPond/", StringComparison.Ordinal) || !path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                bool r = go != null && go.GetComponentInChildren<Renderer>(true) != null;
                log.AppendLine("  " + path + (r ? "" : "  (렌더러 없음)"));
                if (++shown >= 40) { log.AppendLine("  ..."); break; }
            }
            Debug.Log(log.ToString());
            Selection.activeObject = cat;
        }

        /// <summary>
        /// URP/HDRP 전용 재질(분홍색)을 기본(Built-in) Standard 셰이더로 바꿉니다.
        /// 셰이더가 없으면 실행 중에는 텍스처 정보를 읽을 수 없으므로, 에디터에서 저장된 값을 직접 읽어 옮깁니다.
        /// </summary>
        static int RepairMaterials(GameObject model)
        {
            var standard = Shader.Find("Standard");
            if (standard == null) return 0;
            int count = 0;
            var done = new HashSet<Material>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !done.Add(m)) continue;
                    if (m.shader != null && m.shader.isSupported && m.shader.name != "Hidden/InternalErrorShader"
                        && !m.shader.name.StartsWith("Universal Render Pipeline", StringComparison.Ordinal)
                        && !m.shader.name.StartsWith("HDRP", StringComparison.Ordinal)) continue;
                    if (!AssetDatabase.GetAssetPath(m).EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;

                    Texture albedo = null, normal = null, mask = null;
                    Color color = Color.white;
                    bool hasColor = false;
                    float cutoff = 0.5f;
                    var so = new SerializedObject(m);
                    var texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
                    if (texEnvs != null)
                    {
                        for (int i = 0; i < texEnvs.arraySize; i++)
                        {
                            var e = texEnvs.GetArrayElementAtIndex(i);
                            var name = e.FindPropertyRelative("first").stringValue;
                            var tex = e.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                            if (tex == null) continue;
                            var n = name.ToLowerInvariant();
                            if (albedo == null && (n == "_basemap" || n == "_maintex" || n == "_basecolormap" || n.Contains("albedo") || n.Contains("diffuse"))) albedo = tex;
                            else if (normal == null && (n == "_bumpmap" || n.Contains("normal"))) normal = tex;
                            else if (mask == null && (n.Contains("metallic") || n.Contains("mask"))) mask = tex;
                        }
                    }
                    var colors = so.FindProperty("m_SavedProperties.m_Colors");
                    if (colors != null)
                        for (int i = 0; i < colors.arraySize; i++)
                        {
                            var e = colors.GetArrayElementAtIndex(i);
                            var name = e.FindPropertyRelative("first").stringValue;
                            if (name == "_BaseColor" || (name == "_Color" && !hasColor)) { color = e.FindPropertyRelative("second").colorValue; hasColor = true; }
                        }
                    var floats = so.FindProperty("m_SavedProperties.m_Floats");
                    if (floats != null)
                        for (int i = 0; i < floats.arraySize; i++)
                        {
                            var e = floats.GetArrayElementAtIndex(i);
                            if (e.FindPropertyRelative("first").stringValue == "_Cutoff") cutoff = e.FindPropertyRelative("second").floatValue;
                        }
                    // 텍스처 이름이 저장되어 있지 않으면 같은 에셋 폴더에서 이름으로 찾기
                    if (albedo == null) albedo = FindTextureNear(m, new[] { "albedo", "basecolor", "base_color", "diffuse", "color", "_d" });
                    if (normal == null) normal = FindTextureNear(m, new[] { "normal", "_n" });

                    int queue = m.renderQueue;
                    Undo.RecordObject(m, "FishPond 재질 변환");
                    m.shader = standard;
                    m.color = hasColor ? color : Color.white;
                    if (albedo != null) m.mainTexture = albedo;
                    if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
                    m.SetFloat("_Glossiness", 0.55f);
                    m.SetFloat("_Metallic", 0f);
                    if (queue >= 2400 && queue < 3000)
                    {
                        // 지느러미 등 알파 테스트 재질 → Standard Cutout
                        m.SetFloat("_Mode", 1f);
                        m.SetFloat("_Cutoff", cutoff);
                        m.SetOverrideTag("RenderType", "TransparentCutout");
                        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                        m.SetInt("_ZWrite", 1);
                        m.EnableKeyword("_ALPHATEST_ON");
                        m.DisableKeyword("_ALPHABLEND_ON");
                        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        m.renderQueue = 2450;
                    }
                    else if (queue >= 3000)
                    {
                        m.SetFloat("_Mode", 2f);
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        m.SetInt("_ZWrite", 0);
                        m.EnableKeyword("_ALPHABLEND_ON");
                        m.DisableKeyword("_ALPHATEST_ON");
                        m.renderQueue = 3000;
                    }
                    EditorUtility.SetDirty(m);
                    count++;
                }
            }
            if (count > 0) AssetDatabase.SaveAssets();
            return count;
        }

        static Texture FindTextureNear(Material m, string[] hints)
        {
            var dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(m)).Replace('\\', '/');
            // 재질 폴더의 상위(에셋 루트 쪽)까지 올라가며 찾기
            for (int up = 0; up < 3 && !string.IsNullOrEmpty(dir); up++)
            {
                var stem = m.name.Replace("M_", "").Replace("Mat_", "").ToLowerInvariant();
                Texture best = null;
                int bestScore = 0;
                foreach (var guid in AssetDatabase.FindAssets("t:Texture", new[] { dir }))
                {
                    var p = AssetDatabase.GUIDToAssetPath(guid);
                    var fn = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                    int score = 0;
                    for (int h = 0; h < hints.Length; h++) if (fn.Contains(hints[h])) { score += 10 - h; break; }
                    if (score == 0) continue;
                    foreach (var part in stem.Split('_', ' ')) if (part.Length > 2 && fn.Contains(part)) score += 5;
                    if (score > bestScore) { bestScore = score; best = AssetDatabase.LoadAssetAtPath<Texture>(p); }
                }
                if (best != null) return best;
                var parent = Path.GetDirectoryName(dir);
                dir = parent == null ? null : parent.Replace('\\', '/');
            }
            return null;
        }

        static readonly Dictionary<DecorKind, string[]> DecorKeywords = new Dictionary<DecorKind, string[]>
        {
            { DecorKind.Coral,    new[] { "coral", "sponge" } },
            { DecorKind.Rock,     new[] { "rock", "stone", "boulder", "pebble" } },
            { DecorKind.Anemone,  new[] { "anemone" } },
            { DecorKind.Seaweed,  new[] { "seaweed", "sea_weed", "kelp", "algae", "seagrass", "sea_grass" } },
            { DecorKind.Urchin,   new[] { "urchin" } },
            { DecorKind.Starfish, new[] { "starfish", "sea_star", "seastar" } },
            { DecorKind.Shell,    new[] { "shell", "scallop", "clam", "conch" } },
        };

        /// <summary>장식 회전 보정 (모델 파일 이름 → 회전). 위(+Y)가 카메라 쪽이 기준.</summary>
        static readonly Dictionary<string, Vector3> KnownDecorFixes = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase)
        {
            // 위가 +Y로 들어오는 모델
            { "purple_seashell", new Vector3(90f, 0f, 0f) },
            { "seashell",        new Vector3(90f, 0f, 0f) },
            { "sea_weed",        new Vector3(90f, 0f, 0f) },
            { "starfish_1",      new Vector3(90f, 0f, 0f) },
        };

        /// <summary>장식으로 쓰지 않는 모델 (여러 조각이 한 판에 늘어선 세트 등)</summary>
        static readonly HashSet<string> DecorExclude = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "soft_coral_set",
            "square_rock_cracked_updated_materials",   // 텍스처 없이 하얗게 보임
        };

        static int LinkDecor(SpeciesCatalog cat, StringBuilder log)
        {
            if (cat.decor == null) cat.decor = new List<DecorDef>();
            cat.decor.RemoveAll(d => d == null || d.prefab == null || DecorExclude.Contains(d.prefab.name));
            var used = new HashSet<GameObject>();
            foreach (var s in cat.species) if (s != null && s.prefabOverride != null) used.Add(s.prefabOverride);
            if (cat.sharkPrefab != null) used.Add(cat.sharkPrefab);
            int added = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Assets/FishPond/", StringComparison.Ordinal)) continue;
                var file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (file.Contains("fish") && !file.Contains("starfish")) continue;
                if (DecorExclude.Contains(file)) continue;   // "coral fish" 등 물고기 제외
                DecorKind? kind = null;
                foreach (var kv in DecorKeywords)
                {
                    foreach (var kw in kv.Value) if (file.Contains(kw)) { kind = kv.Key; break; }
                    if (kind != null) break;
                }
                if (kind == null) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null || used.Contains(go) || go.GetComponentInChildren<Renderer>(true) == null) continue;
                var def = cat.decor.Find(d => d.prefab == go);
                if (def == null) { def = new DecorDef { kind = kind.Value, prefab = go }; cat.decor.Add(def); added++; }
                Vector3 rot;
                if (KnownDecorFixes.TryGetValue(Path.GetFileNameWithoutExtension(path), out rot)) def.rotation = rot;
                RepairMaterials(go);
                log.AppendLine("  장식(" + def.kind + ") ← " + path);
            }
            return added;
        }

        /// <summary>
        /// Sketchfab 모델마다 앞·위 축이 제각각이라, 확인한 모델은 회전 보정값을 미리 넣어 둡니다.
        /// (기준: 머리 = 진행 방향, 옆모습은 등이 위 / 위모습은 등이 화면 쪽)
        /// </summary>
        struct Fix { public bool side; public Vector3 rot; public Fix(bool s, float x, float y, float z) { side = s; rot = new Vector3(x, y, z); } }
        static readonly Dictionary<string, Fix> KnownFixes = new Dictionary<string, Fix>(StringComparer.OrdinalIgnoreCase)
        {
            { "clownfish",                              new Fix(true, -90f, 0f, 0f) },
            { "blue_tang_low_res",                      new Fix(true, 90f, 0f, 180f) },
            { "minna_no_ennichi_pufferfish",            new Fix(true, -90f, 0f, 0f) },
            { "oxidane_-_yellow_tang",                  new Fix(true, -90f, 0f, 90f) },
            { "lined_butterflyfish",                    new Fix(true, -90f, 0f, -90f) },
            { "lion_fish",                              new Fix(true, -90f, 180f, 180f) },
            { "model_53a_-_flatback_sea_turtle",        new Fix(false, 0f, 0f, 0f) },
            { "bullnose_eagle_ray_-_myliobatis_freminvillii", new Fix(false, -90f, 0f, 90f) },
            { "great_white_shark",                      new Fix(false, 0f, 180f, 0f) },
            { "tripo_convert_7ff371d3-e4b0-4873-8ccb-6ebebf521724", new Fix(false, -90f, 0f, 0f) },   // Tripo 상어 (FBX, 서 있는 자세로 들어옴)
            { "octopus",                                new Fix(false, 0f, 0f, 0f) },
            { "fishing_net_rede_de_pesca",              new Fix(false, 90f, 0f, 0f) },
            { "dancing_crab_-_uca_mjoebergi",           new Fix(false, 0f, -90f, 0f) },   // 등이 위, 옆걸음 방향이 진행 방향
            { "seagull",                                new Fix(false, 0f, -90f, 0f) },   // 등이 위(날개 편 모습), 머리가 진행 방향
        };

        /// <summary>
        /// glTFast로 가져온 glb의 애니메이션을 Legacy 방식으로 바꿉니다 (게임이 Animation 컴포넌트로 재생).
        /// 기본값(Mecanim)은 컨트롤러가 없어 움직이지 않습니다. 바꿨으면 true.
        /// </summary>
        static bool EnsureLegacyAnimation(GameObject model)
        {
            var path = AssetDatabase.GetAssetPath(model);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) return false;
            var importer = AssetImporter.GetAtPath(path);
            if (importer == null) return false;
            var so = new SerializedObject(importer);
            var prop = so.FindProperty("importSettings.animationMethod");
            if (prop == null || prop.intValue == 1) return false;   // 1 = Legacy
            prop.intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();
            return true;
        }

        static void ApplyKnownFix(GameObject model, ref bool side, ref Vector3 rot)
        {
            Fix f;
            var stem = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(model));
            if (KnownFixes.TryGetValue(stem, out f)) { side = f.side; rot = f.rot; }
        }

        static GameObject FindModel(string filter, string keyword)
        {
            GameObject best = null;
            int bestScore = int.MinValue;
            foreach (var guid in AssetDatabase.FindAssets(filter))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/FishPond/", StringComparison.Ordinal)) continue;
                var file = Path.GetFileNameWithoutExtension(path);
                if (file.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null || go.GetComponentInChildren<Renderer>(true) == null) continue;
                int score = 0;
                string lower = file.ToLowerInvariant();
                if (lower.Contains("swim")) score += 20;                                        // 헤엄 동작 우선
                if (lower.Contains("withcontroller")) score += 8;
                foreach (var bad in new[] { "attack", "turn", "eat", "idle", "dead", "bone", "rig", "skeleton", "collider",
                                            "transparent", "demo", "boids", "pold", "old" })
                    if (lower.Contains(bad)) score -= 15;
                if (go.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) score += 10;   // 움직이는 모델 우선
                if (go.GetComponentInChildren<Animator>(true) != null) score += 5;
                if (path.IndexOf("demo", StringComparison.OrdinalIgnoreCase) >= 0) score -= 5;
                if (path.IndexOf("LOD", StringComparison.OrdinalIgnoreCase) >= 0) score -= 2;
                score -= file.Length / 8;                                                      // 짧은 이름 우선
                if (score > bestScore) { bestScore = score; best = go; }
            }
            return best;
        }

        static RuntimeAnimatorController FindController(string keyword)
        {
            RuntimeAnimatorController best = null;
            int bestScore = int.MinValue;
            foreach (var guid in AssetDatabase.FindAssets("t:AnimatorController"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/FishPond/", StringComparison.Ordinal)) continue;
                var file = Path.GetFileNameWithoutExtension(path);
                if (file.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0 && path.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int score = 0;
                if (file.IndexOf("swim", StringComparison.OrdinalIgnoreCase) >= 0) score += 10;
                if (file.IndexOf("long", StringComparison.OrdinalIgnoreCase) >= 0) score += 2;
                if (file.IndexOf("turn", StringComparison.OrdinalIgnoreCase) >= 0) score -= 5;
                if (score > bestScore)
                {
                    var c = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path);
                    if (c != null) { bestScore = score; best = c; }
                }
            }
            return best;
        }

        [MenuItem("Fish Pond/무료 물고기 에셋 (Asset Store) 열기", priority = 21)]
        static void OpenFreeAssets() { Application.OpenURL(FreeAssetsUrl); }

        [MenuItem("Fish Pond/설정 초기화 (PlayerPrefs)", priority = 40)]
        static void ResetSettings()
        {
            PlayerPrefs.DeleteKey("FishPond.Settings.v2");
            PlayerPrefs.DeleteKey("SharkRescue.Settings.v1");
            PlayerPrefs.DeleteKey("OceanCleanup.Settings.v1");
            PlayerPrefs.DeleteKey("TurtleNest.Settings.v1");
            Debug.Log("[FishPond] 저장된 운영 설정을 지웠습니다.");
        }
    }
}
