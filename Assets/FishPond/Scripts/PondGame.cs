using System.Collections.Generic;
using UnityEngine;

namespace FishPond
{
    /// <summary>
    /// 두 게임(뜰채 바다, 상어 구조대)이 함께 쓰는 바탕.
    /// 카메라·둥근 무대·보정, 뜰채 입력(키보드/마우스/터치/카메라 추적), 잡기 판정,
    /// 게임 흐름(준비→카운트다운→진행→결과), 타이머·제목 글자, 산호초 꾸미기, F1 패널을 맡습니다.
    /// 게임마다 다른 것(배치, 배경, 점수, 생물이 다닐 수 있는 구역)은 자식 클래스가 정합니다.
    ///
    /// 키: Space 시작 · Esc 일시정지 · R 처음 화면 · F1 설정 패널 · F2 추적 보정 마커 · F10 런처로 · F11 전체화면
    /// 씬이 열리면 스페이스바 없이 바로 카운트다운을 시작합니다.
    /// </summary>
    public abstract partial class PondGame : MonoBehaviour
    {
        // ---------------------------------------------------------------- 판정값 (속도는 R/초 기준)
        public const int CAP = 2;            // 뜰채 하나에 담기는 최대 마릿수
        public const float HOLD = 0.4f;      // 생물 위에 이만큼 머물면 잡힘 (초)
        public const float CATCH = 1.0f;     // 이보다 빠르게 움직이는 뜰채로는 못 잡음
        public const float FLEE = 1.5f;      // 이보다 빠른 뜰채가 다가오면 물고기가 도망
        public const float ESCAPE = 3.2f;    // 담은 채로 이보다 빠르게 휘두르면 놓침
        public const float KEYSPD = 0.85f;   // 키보드 조작 속도

        /// <summary>F1 패널(운영자용)에서만 쓰는 이름. 게임 화면에는 색 이름(ColorNames)을 씁니다.</summary>
        public static readonly string[] PlayerNames = { "P1", "P2", "P3", "P4" };
        /// <summary>게임 화면에 쓰는 자리 이름 = 통·뜰채 색</summary>
        public static readonly string[] ColorNames = { "빨강", "노랑", "초록", "파랑" };
        public static readonly Color[] PlayerColors =
        {
            new Color(1f, 0.42f, 0.35f), new Color(1f, 0.82f, 0.25f),
            new Color(0.24f, 0.86f, 0.59f), new Color(0.35f, 0.66f, 1f)
        };
        /// <summary>플레이어 자리 각도: P1 왼쪽 아래, P2 오른쪽 아래, P3 오른쪽 위, P4 왼쪽 위</summary>
        protected static readonly float[] PlayerDeg = { 225f, 315f, 45f, 135f };

        // 위, 아래, 왼쪽, 오른쪽
        static readonly KeyCode[][] MoveKeys =
        {
            new[] { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D },
            new[] { KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow },
            new[] { KeyCode.I, KeyCode.K, KeyCode.J, KeyCode.L },
            new[] { KeyCode.T, KeyCode.G, KeyCode.F, KeyCode.H },
        };

        public enum GameState { Ready, Countdown, Playing, Paused, Results }

        [Tooltip("켜면 F1 패널에 저장된 값을 무시하고 아래 기본 설정으로 시작합니다.")]
        public bool ignoreSavedSettings = false;
        public PondSettings settings = new PondSettings();

        public GameState state = GameState.Ready;
        GameState stateBeforePause;

        public float R { get; protected set; }
        public float NETR { get; protected set; }
        public bool IsPlaying { get { return state == GameState.Playing; } }

        public readonly Net[] nets = new Net[4];
        public Fx fx { get; private set; }
        public Sfx sfx { get; private set; }

        protected float halfW, halfH, circleR;
        protected Camera cam;
        protected Transform stage, env;
        protected readonly List<Creature> creatures = new List<Creature>();
        protected List<SpeciesDef> species;

        protected FloorText[] timerTexts, titleTexts, subTexts;
        protected FloorText bigText;
        FloorText[] nameTexts;
        FloorText[] hintTexts;
        Music music;
        protected float remaining, clock;
        float countT, resultT, startFlashT;
        int lastTick = 99, lastW, lastH;

        TrackingReceiver tracker;

        // ---------------------------------------------------------------- 버튼 방식
        /// <summary>
        /// 버튼 방식(런처 기본): 내 색 뜰채가 바다를 저절로 돌아다니고,
        /// 뜰채 안에 잡을 게 들어왔을 때 내 앞 버튼(통 또는 「잡기!」 원)을 누르면 잡아서 가져옵니다.
        /// 버튼 = 숫자키 1~4 · 마우스/터치 · 센서가 찾은 손/발이 버튼 위에 들어옴.
        /// </summary>
        public bool ButtonMode { get { return LauncherSession.Settings.controlMode == 0; } }
        public const float PatrolSpeed = 0.26f;   // R/초
        public const float CarrySpeed = 1.1f;     // R/초
        protected PressButton[] pressButtons;
        readonly Vector2[] patrolTarget = new Vector2[4];
        readonly float[] pressCool = new float[4];
        readonly bool[] sensorInButton = new bool[4];
        protected static readonly KeyCode[][] PressKeys =
        {
            new[] { KeyCode.Alpha1, KeyCode.Keypad1 }, new[] { KeyCode.Alpha2, KeyCode.Keypad2 },
            new[] { KeyCode.Alpha3, KeyCode.Keypad3 }, new[] { KeyCode.Alpha4, KeyCode.Keypad4 },
        };
        readonly Dictionary<int, int> grabs = new Dictionary<int, int>();
        readonly HashSet<int> knownPointers = new HashSet<int>();
        readonly HashSet<int> seenPointers = new HashSet<int>();
        readonly List<int> releaseList = new List<int>();
        readonly List<InputBridge.Pointer> pointers = new List<InputBridge.Pointer>();

        // ================================================================ 게임마다 정하는 것
        /// <summary>설정 저장 이름 (게임마다 따로 저장)</summary>
        protected abstract string SettingsKey { get; }
        /// <summary>패널·대기 화면에 쓰는 게임 이름</summary>
        public abstract string GameTitle { get; }
        /// <summary>circleR가 정해진 뒤 R, NETR, 게임 요소 배치</summary>
        protected abstract void LayoutGame();
        /// <summary>배경 만들기 (env 아래에)</summary>
        protected abstract void BuildEnvironment();
        protected abstract void OnStartGame();
        protected abstract void OnEnterReady();
        protected abstract void OnEndGame();
        /// <summary>매 프레임 게임 고유 처리 (생물 보충 등)</summary>
        protected abstract void UpdateGame(float dt);
        /// <summary>뜰채 i가 움직인 뒤 (진행 중일 때): 통에 넣기·구출 판정 등</summary>
        protected abstract void OnNetMoved(int i, float dt);
        /// <summary>뜰채 i의 시작 위치</summary>
        protected abstract Vector2 NetHome(int i);
        /// <summary>결과 화면 제목</summary>
        protected abstract void ResultTitle(out string title, out string sub, out Color color);
        /// <summary>게임 고유 그리기 (점수판 등)</summary>
        protected virtual void RenderGame() { }
        /// <summary>F1 패널의 게임 고유 설정</summary>
        protected virtual void DrawGameSettings() { }
        /// <summary>뜰채를 쓰는 게임인가 (거북이 알 지키기는 뜰채 대신 뿅망치)</summary>
        protected virtual bool UsesNets { get { return true; } }
        /// <summary>뜰채를 안 쓰는 게임의 입력 (매 프레임, 일시정지 중 제외)</summary>
        protected virtual void UpdateCustomInput(float dt) { }
        /// <summary>내 앞에 둥근 「잡기!」 버튼을 둘까 (통이 있는 게임은 통이 버튼)</summary>
        protected virtual bool HasPressButtons { get { return UsesNets; } }
        /// <summary>둥근 버튼에 쓰는 글자</summary>
        protected virtual string ButtonWord { get { return "잡기!"; } }
        /// <summary>뜰채를 안 쓰는 게임: 지금 버튼을 누를 만한가 (버튼이 반짝임)</summary>
        protected virtual bool CustomButtonReady(int i) { return false; }
        /// <summary>버튼을 눌렀을 때 반짝 (뜰채 안 쓰는 게임에서 직접 부름)</summary>
        protected void FlashPressButton(int i) { FlashButton(i); }

        /// <summary>센서가 찾은 점 j (0~3)를 스테이지 좌표로</summary>
        protected bool SensorPoint(int j, out Vector2 stagePos)
        {
            stagePos = Vector2.zero;
            Vector2 vp;
            if (tracker == null || !tracker.TryGet(j, 0.3, out vp)) return false;
            stagePos = ViewportToStage(vp);
            return true;
        }

        /// <summary>센서(카메라)가 새로 찾은 점(터치)마다 바닥에 작은 물결 → 인식된 걸 눈으로 확인</summary>
        readonly bool[] sensorSeen = new bool[TrackingReceiver.MaxPoints];
        readonly bool[] buttonSeen = new bool[4];
        void UpdateTouchFeedback()
        {
            for (int j = 0; j < TrackingReceiver.MaxPoints; j++)
            {
                Vector2 p;
                bool on = SensorPoint(j, out p);
                if (on && !sensorSeen[j]) fx.Ripple(p, circleR * 0.05f, new Color(1f, 1f, 1f, 0.8f));
                sensorSeen[j] = on;
            }
            for (int i = 0; i < 4; i++)
            {
                bool on = tracker != null && tracker.ButtonHeld(i, 0.3);
                Vector2 bp; float br;
                if (on && !buttonSeen[i] && ButtonAt(i, out bp, out br)) fx.Ripple(bp, br * 1.3f, new Color(1f, 1f, 1f, 0.8f));
                buttonSeen[i] = on;
            }
        }

        /// <summary>위치에서 가장 가까운 자리(각도 기준)의 플레이어</summary>
        protected int NearestPlayer(Vector2 p)
        {
            float a = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
            int best = 0;
            float bd = 999f;
            for (int i = 0; i < 4; i++)
            {
                float d = Mathf.Abs(Mathf.DeltaAngle(a, PlayerDeg[i]));
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>버튼 방식: 뜰채가 돌아다닐 다음 지점</summary>
        protected virtual Vector2 PatrolPoint(int i)
        {
            float a = Random.value * Mathf.PI * 2f, r = Mathf.Sqrt(Random.value) * R * 0.72f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        /// <summary>버튼 방식: 잡은 걸 가져갈 곳 (닿으면 OnNetMoved가 넣기·구출을 처리)</summary>
        protected virtual Vector2 DeliverPoint(int i) { return HandleAnchor(i); }
        /// <summary>버튼 방식: 일반 잡기 전에 게임 고유 처리 (갈매기 쫓기 등). 처리했으면 true</summary>
        protected virtual bool OnButtonPress(int i) { return false; }
        /// <summary>버튼 방식: 잡기 말고도 누를 거리(갈매기 등)가 뜰채 안에 있는가</summary>
        protected virtual bool ExtraTargetInNet(int i) { return false; }
        /// <summary>내 앞 버튼 자리. 통이 있는 게임은 통, 없으면 「잡기!」 원</summary>
        public bool ButtonAt(int i, out Vector2 pos, out float radius)
        {
            if (pressButtons != null && pressButtons[i] != null) { pos = pressButtons[i].pos; radius = pressButtons[i].radius; return true; }
            return BucketSlot(i, out pos, out radius);
        }
        /// <summary>버튼 반짝임 (통이 있는 게임은 통을 반짝이게 재정의)</summary>
        protected virtual void ShowButton(int i, bool ready, float dt)
        {
            if (pressButtons != null && pressButtons[i] != null) pressButtons[i].SetReady(ready, clock, dt);
        }
        protected virtual void FlashButton(int i)
        {
            if (pressButtons != null && pressButtons[i] != null) pressButtons[i].Flash();
        }

        /// <summary>버튼 방식일 때 원 안 좌우에 보여 줄 한 줄 안내</summary>
        protected virtual string ButtonHint { get { return "뜰채에 들어오면 내 앞 버튼을 눌러요!"; } }

        /// <summary>배경 음악 이름 (Resources/FishPond/Music/이름)</summary>
        protected abstract string MusicKey { get; }

        // ---------------------------------------------------------------- 생물이 다닐 수 있는 구역 (기본: 가운데 원)
        /// <summary>생물이 헤엄쳐 갈 다음 목표 지점</summary>
        public virtual Vector2 RandomTarget(Creature c)
        {
            float a = Random.value * Mathf.PI * 2f, r = Mathf.Sqrt(Random.value) * R * 0.75f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        /// <summary>구역 가장자리 근처인가 (f: 0.7~0.8, 클수록 바깥)</summary>
        public virtual bool NearEdge(Creature c, Vector2 p, float f) { return p.magnitude > R * f; }
        /// <summary>구역 안쪽으로 향하는 방향</summary>
        public virtual Vector2 Inward(Creature c, Vector2 p) { return -p; }
        /// <summary>구역 밖으로 나가지 않게 (f: 보통 0.85~0.9)</summary>
        public virtual Vector2 ClampToZone(Creature c, Vector2 p, float f)
        {
            float m = p.magnitude;
            return m > R * f ? p / m * R * f : p;
        }
        /// <summary>게임이 이 생물을 직접 움직이면 true (헤엄 상태일 때 매 프레임 불림)</summary>
        public virtual bool MoveCustom(Creature c, float dt) { return false; }
        /// <summary>근처의 천적 (상어 등). 있으면 도망칩니다.</summary>
        public virtual bool Threat(Creature c, out Vector2 from) { from = Vector2.zero; return false; }
        /// <summary>낚시통 안 위치 (통이 있는 게임만)</summary>
        public virtual bool BucketSlot(int b, out Vector2 pos, out float radius) { pos = Vector2.zero; radius = 1f; return false; }
        /// <summary>뜰채 손잡이가 향할 곳 = 플레이어가 서 있는 쪽</summary>
        public virtual Vector2 HandleAnchor(int i)
        {
            float a = PlayerDeg[i] * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * circleR;
        }
        /// <summary>플레이어 i가 읽기 좋은 글자 회전 (원 중심 쪽이 위)</summary>
        public float PlayerTextRot(int i)
        {
            float a = PlayerDeg[i] * Mathf.Deg2Rad;
            return Mathf.Atan2(-Mathf.Sin(a), -Mathf.Cos(a)) * Mathf.Rad2Deg - 90f;
        }

        // ================================================================ 시작
        protected virtual void Start()
        {
            if (!ignoreSavedSettings) settings = PondSettings.Load(SettingsKey);
            if (LauncherSession.Active) settings.durationSec = LauncherSession.RoundSeconds;   // 런처에서 정한 한 판 시간
            Creature.SizeScale = Mathf.Clamp(LauncherSession.Settings.itemScale, 0.3f, 3f);
            species = SpeciesCatalog.LoadOrDefault();
            baseRotations = new Dictionary<SpeciesId, Vector3>();
            foreach (var d in species) baseRotations[d.id] = d.prefabRotation;
            ApplyFlips();

            SetupCamera();
            stage = new GameObject("Stage").transform;
            fx = new Fx(stage);
            sfx = new Sfx(gameObject) { volume = settings.volume };
            for (int i = 0; i < 4; i++) nets[i] = new Net(i, PlayerColors[i], stage);
            if (!UsesNets) foreach (var n in nets) n.go.SetActive(false);

            var subColor = new Color(0.8f, 0.93f, 0.92f);
            timerTexts = new[] { new FloorText(stage, "timerA", 80, Color.white, 1f), new FloorText(stage, "timerB", 80, Color.white, 1f) };
            titleTexts = new[] { new FloorText(stage, "titleA", 80, Color.white, 1f), new FloorText(stage, "titleB", 80, Color.white, 1f) };
            subTexts = new[] { new FloorText(stage, "subA", 80, subColor, 1f), new FloorText(stage, "subB", 80, subColor, 1f) };
            bigText = new FloorText(stage, "big", 82, Color.white, 1f);
            nameTexts = new[] { new FloorText(stage, "nameA", 80, new Color(1f, 0.9f, 0.55f), 1f), new FloorText(stage, "nameB", 80, new Color(1f, 0.9f, 0.55f), 1f) };
            var hintColor = new Color(1f, 0.9f, 0.55f);
            hintTexts = new[] { new FloorText(stage, "hintA", 80, hintColor, 1f), new FloorText(stage, "hintB", 80, hintColor, 1f) };
            music = new Music(gameObject, MusicKey);

            CreateGameObjects();
            Vector2 bp; float br;
            if (HasPressButtons && !BucketSlot(0, out bp, out br))
            {
                pressButtons = new PressButton[4];
                for (int i = 0; i < 4; i++) { pressButtons[i] = new PressButton(i, PlayerColors[i], stage); pressButtons[i].Word = ButtonWord; }
            }
            Relayout();
            ApplyCalibration();
            ResetNets();
            if (settings.trackingEnabled) StartTracking();
            EnterReady();
            StartGame();   // 스페이스바 없이 바로 시작
        }

        /// <summary>Relayout 전에 게임 고유 오브젝트를 만들 기회</summary>
        protected virtual void CreateGameObjects() { }

        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var g = new GameObject("Main Camera");
                g.tag = "MainCamera";
                cam = g.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.transform.rotation = Quaternion.identity;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;

            // Asset Store 3D 모델을 쓸 때 필요한 조명 (위에서 아래로)
            var lg = new GameObject("Light");
            var light = lg.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lg.transform.rotation = Quaternion.identity;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.62f);
        }

        // ================================================================ 화면 배치 (모든 것이 둥근 화면 안)
        void Relayout()
        {
            lastW = Screen.width; lastH = Screen.height;
            float oldR = R;
            halfH = cam.orthographicSize;
            halfW = halfH * cam.aspect;
            circleR = Mathf.Min(halfW, halfH) * 0.98f;
            LayoutGame();
            NETR *= Mathf.Clamp(LauncherSession.Settings.netScale, 0.3f, 3f);   // 런처의 「뜰채 크기」
            if (pressButtons != null)
                for (int i = 0; i < 4; i++) pressButtons[i].Layout(Dir(PlayerDeg[i]) * circleR * 0.84f, circleR * 0.1f, PlayerTextRot(i));

            if (oldR > 0f && Mathf.Abs(oldR - R) > 1e-4f)
            {
                float k = R / oldR;
                foreach (var c in creatures) c.Rescale(k);
                foreach (var n in nets) { n.pos *= k; n.target *= k; }
                OnRescale(k);
            }

            if (env != null) Destroy(env.gameObject);
            env = new GameObject("Environment").transform;
            env.SetParent(stage, false);
            swayers.Clear();
            livingDecor.Clear();
            BuildEnvironment();
            LayoutTexts();
            LayoutHint();
        }

        protected virtual void OnRescale(float k) { }

        void ApplyCalibration()
        {
            stage.localPosition = new Vector3(settings.calibOffsetX, settings.calibOffsetY, 0f);
            stage.localScale = new Vector3(settings.calibScale * settings.calibAspect, settings.calibScale, 1f);
        }

        /// <summary>원 밖으로 나가지 않게 (여유 margin만큼 안쪽)</summary>
        public Vector2 KeepInside(Vector2 p, float margin)
        {
            float lim = circleR - margin;
            return p.magnitude > lim ? p.normalized * lim : p;
        }

        protected static Vector2 Dir(float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        protected static Vector2 Up(float rotDeg)
        {
            float r = rotDeg * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Sin(r), Mathf.Cos(r));
        }

        protected static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        protected SpriteRenderer Spr(Transform parent, string name, Sprite sp, Color c, int order, Vector2 pos, Vector2 scale, float rotDeg, float z)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(pos.x, pos.y, z);
            g.transform.localRotation = Quaternion.Euler(0, 0, rotDeg);
            g.transform.localScale = new Vector3(scale.x, scale.y, 1f);
            var sr = g.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = c;
            sr.sortingOrder = order;
            return sr;
        }

        /// <summary>둥근 바닷물 + 모래 바닥 (셰이더)</summary>
        Dictionary<SpeciesId, Vector3> baseRotations;

        /// <summary>운영 설정의 "앞뒤 반대" 목록을 생물 모델 회전에 반영 (새로 나오는 생물부터)</summary>
        protected void ApplyFlips()
        {
            if (baseRotations == null) return;
            foreach (var d in species)
            {
                Vector3 r;
                if (!baseRotations.TryGetValue(d.id, out r)) continue;
                d.prefabRotation = IsFlipped(d.id) ? new Vector3(r.x, r.y + 180f, r.z) : r;
            }
        }

        public bool IsFlipped(SpeciesId id) { return IsFlipped(id.ToString()); }

        public bool IsFlipped(string key)
        {
            foreach (var t in (settings.flippedSpecies ?? "").Split(','))
                if (t.Trim() == key) return true;
            return false;
        }

        public void SetFlipped(SpeciesId id, bool on) { SetFlipped(id.ToString(), on); }

        public void SetFlipped(string key, bool on)
        {
            var list = new List<string>();
            foreach (var t in (settings.flippedSpecies ?? "").Split(','))
                if (t.Trim().Length > 0 && t.Trim() != key) list.Add(t.Trim());
            if (on) list.Add(key);
            settings.flippedSpecies = string.Join(",", list.ToArray());
            ApplyFlips();
        }

        Material causticMat;
        List<Texture2D> causticFrames;

        /// <summary>
        /// 물: 바닥 모델(에셋) + 물색·물결 빛(코스틱 텍스처 에셋). 에셋이 없으면 예전 셰이더 물로 대신함.
        /// </summary>
        protected void AddWater(Material fallback, float radius, int order)
        {
            var cat = SpeciesCatalog.Load();
            var sh = Shader.Find("FishPond/Caustics");
            bool hasFrames = cat != null && cat.causticFrames != null && cat.causticFrames.Exists(t => t != null);
            if (cat == null || cat.seabedPrefab == null || sh == null || !hasFrames)
            {
                AddShaderWater(fallback, radius, order);
                return;
            }
            // 바닥: 모델을 원 전체를 덮게 펴서 맨 뒤(z≈1)에 납작하게
            var bed = new DecorDef { kind = DecorKind.Rock, prefab = cat.seabedPrefab, rotation = cat.seabedRotation, scale = 1f };
            var bedT = Decor.Place(bed, env, Vector2.zero, radius * 2.7f, 0f, 0.97f, 0.02f, true);
            if (bedT != null) bedT.name = "Seabed";

            // 물 층: 바닥 바로 앞(z=0.95). 생물·장식이 앞에 있으면 깊이 테스트로 가려짐
            causticFrames = cat.causticFrames.FindAll(t => t != null);
            causticMat = new Material(sh) { name = "FishPond Caustics" };
            causticMat.SetTexture("_Tex0", causticFrames[0]);
            causticMat.SetTexture("_Tex1", causticFrames[causticFrames.Count > 1 ? 1 : 0]);
            var layer = new GameObject("WaterLayer");
            layer.transform.SetParent(env, false);
            layer.transform.localPosition = new Vector3(0f, 0f, 0.95f);
            // 바닥 모델이 원 밖으로 삐져나오므로 물 층을 크게 깔고, 원 밖은 셰이더에서 검게 덮음
            layer.transform.localScale = new Vector3(radius * 2.04f * 3f, radius * 2.04f * 3f, 1f);
            causticMat.SetFloat("_Radius", 1f / 3f);
            layer.AddComponent<MeshFilter>().sharedMesh = Art.Quad;
            var mr = layer.AddComponent<MeshRenderer>();
            mr.sharedMaterial = causticMat;
            mr.sortingOrder = order;
        }

        /// <summary>물결 빛 애니메이션: 프레임 두 장을 부드럽게 넘김 (초당 약 10장)</summary>
        void UpdateCaustics()
        {
            if (causticMat == null || causticFrames == null || causticFrames.Count == 0) return;
            float f = clock * 10f;
            int i = Mathf.FloorToInt(f);
            int n = causticFrames.Count;
            causticMat.SetTexture("_Tex0", causticFrames[((i % n) + n) % n]);
            causticMat.SetTexture("_Tex1", causticFrames[(((i + 1) % n) + n) % n]);
            causticMat.SetFloat("_Blend", f - i);
            causticMat.SetFloat("_Flat", settings.floorFlat);
        }

        protected MeshRenderer AddShaderWater(Material mat, float radius, int order)
        {
            var water = new GameObject("Water");
            water.transform.SetParent(env, false);
            water.transform.localPosition = new Vector3(0f, 0f, 1f);
            water.transform.localScale = new Vector3(radius * 2.04f, radius * 2.04f, 1f);
            water.AddComponent<MeshFilter>().sharedMesh = Art.Quad;
            var wr = water.AddComponent<MeshRenderer>();
            wr.sharedMaterial = mat;
            wr.sortingOrder = order;
            return wr;
        }

        protected void AddEdgeShade()
        {
            Spr(env, "edgeShade", Art.EdgeShade, Color.white, 37, Vector2.zero, Vector2.one * circleR * 2f, 0f, 0.1f);
        }

        protected virtual void LayoutTexts()
        {
            float C = circleR;
            float fs = C * 0.075f;
            float rr = C * 0.845f;
            timerTexts[0].SetHeight(fs); timerTexts[0].Place(new Vector2(-rr, 0f), -90f, -3f);
            timerTexts[1].SetHeight(fs); timerTexts[1].Place(new Vector2(rr, 0f), 90f, -3f);
            foreach (var t in timerTexts) t.Backdrop(new Vector2(fs * 3.4f, fs * 1.5f), new Color(0.01f, 0.06f, 0.1f, 0.6f));

            for (int i = 0; i < 2; i++)
            {
                float sgn = i == 0 ? -1f : 1f, rot = i == 0 ? 0f : 180f;
                titleTexts[i].SetHeight(R * 0.27f);
                titleTexts[i].Place(new Vector2(0f, sgn * R * 0.17f), rot, -3f);
                subTexts[i].SetHeight(R * 0.065f);
                subTexts[i].Place(new Vector2(0f, sgn * R * 0.4f), rot, -3f);
                // 카운트다운 동안 보이는 게임 이름 (가운데 숫자 위아래)
                nameTexts[i].SetHeight(R * 0.2f);
                nameTexts[i].Place(new Vector2(0f, sgn * R * 0.4f), rot, -3f);
            }
            bigText.SetHeight(R * 0.42f);
            bigText.Place(Vector2.zero, 0f, -3.2f);
        }

        /// <summary>
        /// 처음 하는 사람을 위한 한 줄 설명 (런처의 게임 설명과 같은 글).
        /// 둥근 화면 안 좌우, 타이머 바로 안쪽에 세로로 놓아 양쪽에 선 사람이 읽기 좋게.
        /// </summary>
        void LayoutHint()
        {
            var info = LauncherSession.Find(MusicKey);
            string text = (ButtonMode || !UsesNets) ? ButtonHint : (info != null ? info.desc : null);
            bool show = !string.IsNullOrEmpty(text);
            foreach (var t in hintTexts) t.Visible = show;
            if (!show) return;
            float C = circleR;
            float h = Mathf.Min(C * 0.055f, C * 0.95f / Mathf.Max(8, text.Length));
            for (int i = 0; i < 2; i++)
            {
                hintTexts[i].Text = text;
                hintTexts[i].SetHeight(h);
                hintTexts[i].Place(new Vector2((i == 0 ? -1f : 1f) * C * 0.73f, 0f), i == 0 ? -90f : 90f, -3f);
                hintTexts[i].Backdrop(new Vector2(h * text.Length * 1.05f, h * 2.1f), new Color(0.01f, 0.06f, 0.1f, 0.7f));
            }
        }

        // ================================================================ 산호초 꾸미기 (두 게임 공통)
        protected class Swayer { public Transform t; public Vector3 baseScale; public float phase, baseRot; }
        protected readonly List<Swayer> swayers = new List<Swayer>();
        float bubbleT;

        /// <summary>
        /// 산호초 고리 채우기. spot()이 산호 놓을 자리를 고르고, density로 양을 조절합니다.
        /// </summary>
        protected void BuildReef(System.Random rnd, System.Func<float, float, Vector2> spot, float rMin, float rMax, float density)
        {
            System.Func<float> rf = () => (float)rnd.NextDouble();
            float C = circleR;
            System.Func<int, int> Count = n => Mathf.Max(1, Mathf.RoundToInt(n * density));

            // 모든 장식은 3D 에셋 (없는 종류는 건너뜀)
            for (int i = 0; i < Count(22); i++)
                PlaceDecor(rnd, DecorKind.Rock, spot(rMin * 0.98f, rMax), C * (0.06f + rf() * 0.07f), 0.3f, 0.5f, false);
            for (int i = 0; i < Count(10); i++)
                PlaceDecor(rnd, i % 2 == 0 ? DecorKind.Starfish : DecorKind.Shell, spot(rMin, rMax * 0.98f), C * 0.05f, 0.28f, 0.15f, false);
            for (int i = 0; i < Count(115); i++)
            {
                var p = spot(rMin, rMax);
                float outer = Mathf.InverseLerp(rMin, C, p.magnitude);
                PlaceDecor(rnd, DecorKind.Coral, p, C * (0.09f + rf() * 0.08f + outer * 0.08f), 0.22f, 0.6f, false);
            }
            for (int i = 0; i < Count(8); i++)
                PlaceDecor(rnd, DecorKind.Anemone, spot(rMin * 1.03f, rMax * 0.96f), C * 0.1f, 0.18f, 0.4f, true);
            for (int i = 0; i < Count(7); i++)
                PlaceDecor(rnd, DecorKind.Urchin, spot(rMin, rMax * 0.98f), C * (0.035f + rf() * 0.02f), 0.17f, 0.2f, false);
            for (int i = 0; i < Count(26); i++)
            {
                var root = spot(rMin * 1.01f, rMax * 0.99f);
                AddKelp(root, Mathf.Atan2(-root.y, -root.x) + (rf() - 0.5f) * 1.6f, C * (0.09f + rf() * 0.1f), 0f, false, rf() * 10f);
            }
        }

        /// <summary>
        /// 물 가운데 바닥의 작은 산호·바위·수초 무더기 (생물 아래에 깔림).
        /// spot()이 무더기 중심을 고르고, 중심 둘레에 몇 개를 모아 놓음.
        /// </summary>
        protected void BuildFloorClusters(System.Random rnd, System.Func<Vector2> spot, int clusters, float unit, bool corals)
        {
            System.Func<float> rf = () => (float)rnd.NextDouble();
            clusters = Mathf.Max(1, Mathf.CeilToInt(clusters * 0.5f));   // 물 가운데는 생물이 잘 보이게 덜 어수선하게
            for (int c = 0; c < clusters; c++)
            {
                var center = spot();
                PlaceDecor(rnd, DecorKind.Rock, center, unit * (1.1f + rf() * 0.6f), 0.5f, 0.35f, false);
                int n = 2 + rnd.Next(3);
                for (int k = 0; k < n; k++)
                {
                    float a = rf() * Mathf.PI * 2f;
                    var p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * unit * (0.6f + rf() * 0.7f);
                    float pick = rf();
                    if (corals && pick < 0.45f) PlaceDecor(rnd, DecorKind.Coral, p, unit * (0.7f + rf() * 0.5f), 0.48f, 0.35f, false);
                    else if (pick < 0.8f) PlaceDecor(rnd, DecorKind.Seaweed, p, unit * (0.8f + rf() * 0.5f), 0.47f, 0.35f, true);
                    else PlaceDecor(rnd, rf() < 0.5f ? DecorKind.Starfish : DecorKind.Shell, p, unit * 0.45f, 0.52f, 0.1f, false);
                }
            }
        }

        /// <summary>놓인 산호·말미잘 (바다 청소대에서 산호 건강 표시에 씀)</summary>
        protected readonly List<Transform> livingDecor = new List<Transform>();

        /// <summary>3D 장식 하나 놓기. sway = 물결에 살랑임</summary>
        protected Transform PlaceDecor(System.Random rnd, DecorKind kind, Vector2 p, float size, float zFront, float maxDepth, bool sway)
        {
            var d = Decor.Pick(rnd, kind);
            if (d == null) return null;
            float yaw = (float)rnd.NextDouble() * 360f;
            var t = Decor.Place(d, env, p, size, yaw, zFront, maxDepth);
            if (t != null && (kind == DecorKind.Coral || kind == DecorKind.Anemone || kind == DecorKind.Seaweed)) livingDecor.Add(t);
            if (t != null && sway)
                swayers.Add(new Swayer { t = t, baseScale = t.localScale, phase = (float)rnd.NextDouble() * 10f, baseRot = yaw });
            return t;
        }

        /// <summary>해초 (3D 에셋). 뿌리에서 바깥쪽으로 length만큼 덮도록 놓음</summary>
        protected void AddKelp(Vector2 root, float angle, float length, float width, bool brown, float phase)
        {
            var rnd = new System.Random(Mathf.RoundToInt(phase * 1000f) + Mathf.RoundToInt(root.x * 7919f));
            var p = root + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length * 0.35f;
            PlaceDecor(rnd, DecorKind.Seaweed, p, length, 0.14f, 0.5f, true);
        }

        /// <summary>해초·말미잘 흔들림, 거품</summary>
        void UpdateAmbient(float dt)
        {
            UpdateCaustics();
            foreach (var sw in swayers)
            {
                if (sw.t == null) continue;
                float k = 1f + 0.05f * Mathf.Sin(clock * 1.7f + sw.phase);
                sw.t.localScale = new Vector3(sw.baseScale.x * k, sw.baseScale.y * k, sw.baseScale.z);
                sw.t.localRotation = Quaternion.Euler(0, 0, sw.baseRot + Mathf.Sin(clock * 0.9f + sw.phase) * 8f);
            }
            bubbleT -= dt;
            if (bubbleT <= 0f)
            {
                bubbleT = Random.Range(0.15f, 0.4f);
                float a = Random.value * Mathf.PI * 2f;
                float r = Random.Range(R * 0.3f, circleR * 0.9f);
                fx.Bubble(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, circleR * Random.Range(0.01f, 0.022f));
            }
        }

        // ================================================================ 매 프레임
        protected virtual void Update()
        {
            float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, 0.05f);
            clock += dt;
            if (Screen.width != lastW || Screen.height != lastH) Relayout();
            ApplyCalibration();
            HandleKeys();
            sfx.volume = settings.volume;
            music.Update(dt, state == GameState.Paused ? 0.35f : state == GameState.Results ? 0.7f : 1f);

            fx.Update(dt);
            UpdateAmbient(dt);
            if (state != GameState.Paused)
            {
                UpdateTouchFeedback();
                if (!UsesNets) UpdateCustomInput(dt);
                else if (ButtonMode) UpdateButtonInput(dt);
                else UpdateInput(dt);
                UpdateNets(dt);
                UpdateCreatures(dt);
                UpdateGame(dt);
                UpdateState(dt);
            }
            UpdateButtonHighlights(dt);
            Render();
        }

        void HandleKeys()
        {
            if (GUIUtility.keyboardControl != 0) return; // 설정 패널 글자 입력 중
            if (InputBridge.Down(KeyCode.F1)) showPanel = !showPanel;
            if (InputBridge.Down(KeyCode.F2)) ToggleCalibrationMarkers();
            if (InputBridge.Down(KeyCode.F11)) Screen.fullScreen = !Screen.fullScreen;
            if (InputBridge.Down(KeyCode.F10) || InputBridge.Down(KeyCode.Home)) { LauncherSession.BackToLauncher(); return; }
            if (InputBridge.Down(KeyCode.Space) || InputBridge.Down(KeyCode.Return))
            {
                if (state == GameState.Ready || state == GameState.Results) StartGame();
                else if (state == GameState.Paused) Resume();
            }
            if (InputBridge.Down(KeyCode.Escape))
            {
                if (state == GameState.Playing || state == GameState.Countdown) Pause();
                else if (state == GameState.Paused) Resume();
            }
            if (InputBridge.Down(KeyCode.R) || InputBridge.Down(KeyCode.Backspace)) EnterReady();
        }

        // ---------------------------------------------------------------- 입력 → 뜰채 목표 위치
        protected Vector2 ScreenToStage(Vector2 screen)
        {
            var w = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 10f));
            return stage.InverseTransformPoint(w);
        }

        protected Vector2 ViewportToStage(Vector2 vpTopLeft)
        {
            var w = cam.ViewportToWorldPoint(new Vector3(vpTopLeft.x, 1f - vpTopLeft.y, 10f));
            return stage.InverseTransformPoint(w);
        }

        void UpdateInput(float dt)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 vp;
                if (tracker != null && tracker.TryGet(i, 0.3, out vp))
                {
                    nets[i].external = true;
                    nets[i].target = ViewportToStage(vp);
                }
                else nets[i].external = false;
            }

            InputBridge.GetPointers(pointers);
            seenPointers.Clear();
            foreach (var p in pointers)
            {
                seenPointers.Add(p.id);
                if (!knownPointers.Contains(p.id))
                {
                    knownPointers.Add(p.id);
                    if (!PointerOverPanel(p.screen))
                    {
                        var sp = ScreenToStage(p.screen);
                        int best = -1;
                        float bd = NETR * 3f;
                        for (int i = 0; i < 4; i++)
                        {
                            if (grabs.ContainsValue(i)) continue;
                            float d = Vector2.Distance(nets[i].pos, sp);
                            if (d < bd) { bd = d; best = i; }
                        }
                        if (best >= 0) { grabs[p.id] = best; nets[best].pointer = true; }
                    }
                }
                int ni;
                if (grabs.TryGetValue(p.id, out ni)) nets[ni].target = ScreenToStage(p.screen);
            }
            releaseList.Clear();
            foreach (var id in knownPointers) if (!seenPointers.Contains(id)) releaseList.Add(id);
            foreach (var id in releaseList)
            {
                knownPointers.Remove(id);
                int ni;
                if (grabs.TryGetValue(id, out ni)) { nets[ni].pointer = false; grabs.Remove(id); }
            }

            for (int i = 0; i < 4; i++)
            {
                var n = nets[i];
                if (n.pointer || n.external) continue;
                var k = MoveKeys[i];
                float dx = (InputBridge.Held(k[3]) ? 1f : 0f) - (InputBridge.Held(k[2]) ? 1f : 0f);
                float dy = (InputBridge.Held(k[0]) ? 1f : 0f) - (InputBridge.Held(k[1]) ? 1f : 0f);
                n.target = (dx != 0f || dy != 0f) ? n.pos + new Vector2(dx, dy).normalized * KEYSPD * R * dt : n.pos;
            }
        }

        // ---------------------------------------------------------------- 버튼 방식: 입력 · 저절로 다니는 뜰채 · 잡기
        void UpdateButtonInput(float dt)
        {
            for (int i = 0; i < 4; i++) pressCool[i] = Mathf.Max(0f, pressCool[i] - dt);
            PollButtons(Press);
            for (int i = 0; i < 4; i++) AutoMoveNet(i, dt);
        }

        /// <summary>버튼을 누르는 것으로 치는 범위 (버튼 반지름의 배수, 둥근 빛 테두리까지)</summary>
        protected const float ButtonTouchScale = 1.45f;
        readonly Dictionary<int, int> pointerButton = new Dictionary<int, int>();

        int ButtonUnder(Vector2 stagePos)
        {
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vector2 bp; float br;
                if (!ButtonAt(i, out bp, out br)) continue;
                float d = Vector2.Distance(stagePos, bp);
                if (d < br * ButtonTouchScale && d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// 내 앞 둥근 버튼 4개 입력: 숫자 키 1~4, 마우스·터치(여러 손가락 동시에), 센서.
        /// 손가락·점이 버튼 안에 새로 들어온 순간 한 번 누름 (밖에서 누르고 미끄러져 들어와도 됨).
        /// </summary>
        protected void PollButtons(System.Action<int> onPress)
        {
            for (int i = 0; i < 4; i++)
                foreach (var k in PressKeys[i]) if (InputBridge.Down(k)) { onPress(i); break; }

            InputBridge.GetPointers(pointers);
            seenPointers.Clear();
            foreach (var p in pointers)
            {
                seenPointers.Add(p.id);
                int b = PointerOverPanel(p.screen) ? -1 : ButtonUnder(ScreenToStage(p.screen));
                int prev;
                if (!pointerButton.TryGetValue(p.id, out prev)) prev = -1;
                pointerButton[p.id] = b;
                if (b >= 0 && b != prev) onPress(b);
            }
            releaseList.Clear();
            foreach (var id in pointerButton.Keys) if (!seenPointers.Contains(id)) releaseList.Add(id);
            foreach (var id in releaseList) pointerButton.Remove(id);

            // 센서: 찾은 점(손·발)이 버튼 안에 새로 들어오면 누름
            for (int i = 0; i < 4; i++)
            {
                Vector2 bp; float br;
                bool inside = false;
                if (tracker != null && tracker.ButtonHeld(i, 0.3)) inside = true;   // RealSense 터치: 버튼 번호로 바로 옴
                if (tracker != null && ButtonAt(i, out bp, out br))
                    for (int j = 0; j < TrackingReceiver.MaxPoints && !inside; j++)
                    {
                        Vector2 vp;
                        if (tracker.TryGet(j, 0.3, out vp) && Vector2.Distance(ViewportToStage(vp), bp) < br * ButtonTouchScale) inside = true;
                    }
                if (inside && !sensorInButton[i]) onPress(i);
                sensorInButton[i] = inside;
            }
        }

        void AutoMoveNet(int i, float dt)
        {
            var n = nets[i];
            n.pointer = false; n.external = false;
            if (n.stunT > 0f) { n.target = n.pos; return; }
            Vector2 goal;
            float spd;
            if (n.load.Count > 0 && IsPlaying) { goal = DeliverPoint(i); spd = CarrySpeed * R; }
            else
            {
                if (patrolTarget[i] == Vector2.zero || Vector2.Distance(patrolTarget[i], n.pos) < NETR * 0.4f) patrolTarget[i] = PatrolPoint(i);
                goal = patrolTarget[i];
                spd = PatrolSpeed * R;
            }
            var d = goal - n.pos;
            float m = d.magnitude;
            n.target = m <= spd * dt ? goal : n.pos + d / m * spd * dt;
        }

        /// <summary>뜰채 i 안에 들어온 생물 (잡을 수 있는 것만, 가까운 순)</summary>
        protected List<Creature> CreaturesInNet(int i, bool jellies)
        {
            var n = nets[i];
            var list = new List<Creature>();
            foreach (var c in creatures)
            {
                if (c.state != Creature.State.Swim || c.alpha < 1f || c.fadingOut) continue;
                if (jellies ? !c.IsJelly : (c.IsJelly || !CanBeCaught(c))) continue;
                if (Vector2.Distance(c.pos, n.pos) < NETR * 0.9f + c.Radius(R) * 0.25f) list.Add(c);
            }
            list.Sort((a, b) => Vector2.Distance(a.pos, n.pos).CompareTo(Vector2.Distance(b.pos, n.pos)));
            return list;
        }

        public void Press(int i)
        {
            if (!IsPlaying || pressCool[i] > 0f) return;
            var n = nets[i];
            if (n.stunT > 0f || n.load.Count > 0) return;
            pressCool[i] = 0.35f;
            FlashButton(i);
            if (OnButtonPress(i)) return;
            var jelly = CreaturesInNet(i, true);
            if (jelly.Count > 0) { Sting(i, jelly[0]); return; }
            var got = CreaturesInNet(i, false);
            if (got.Count == 0)
            {
                pressCool[i] = 0.8f;   // 아무 데서나 마구 누르지 않게 잠깐 쉼
                NetPop(i, "비었어요", new Color(0.8f, 0.9f, 0.95f));
                sfx.Play("tick");
                return;
            }
            for (int k = 0; k < got.Count && k < CAP; k++) Catch(got[k], i);
        }

        void UpdateButtonHighlights(float dt)
        {
            if (!UsesNets)
            {
                for (int i = 0; i < 4; i++) ShowButton(i, IsPlaying && CustomButtonReady(i), dt);
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                var n = nets[i];
                bool ready = ButtonMode && IsPlaying && n.load.Count == 0 && n.stunT <= 0f
                             && (CreaturesInNet(i, false).Count > 0 || ExtraTargetInNet(i));
                n.ready = ready;
                ShowButton(i, ready, dt);
            }
        }

        void UpdateNets(float dt)
        {
            for (int i = 0; i < 4; i++)
            {
                var n = nets[i];
                var old = n.pos;
                if (n.pointer || n.external) n.pos += (n.target - n.pos) * (1f - Mathf.Exp(-dt * 28f));
                else n.pos = n.target;
                n.pos = KeepInside(n.pos, NETR * 0.6f);

                n.vel = (n.pos - old) / dt;
                n.speed += (n.vel.magnitude - n.speed) * (1f - Mathf.Exp(-dt * 10f));
                n.stunT = Mathf.Max(0f, n.stunT - dt);

                if (n.pos.magnitude < circleR * 0.8f && n.speed > 0.25f * R)
                {
                    n.rippleT -= dt;
                    if (n.rippleT <= 0f) { fx.Ripple(n.pos, NETR * 0.7f, new Color(0.85f, 0.98f, 0.96f)); n.rippleT = 0.15f; }
                }

                if (state != GameState.Playing || n.load.Count == 0) { n.fastT = 0f; continue; }
                if (ButtonMode) { OnNetMoved(i, dt); continue; }
                if (n.speed > ESCAPE * R)
                {
                    n.fastT += dt;
                    if (n.fastT > 0.1f) { DropLoad(i, "놓쳤다!"); continue; }
                }
                else n.fastT = 0f;
                OnNetMoved(i, dt);
            }
        }

        // ---------------------------------------------------------------- 생물 · 잡기 판정
        /// <summary>이 생물을 지금 뜰채로 잡을 수 있는가 (게임별 추가 조건)</summary>
        protected virtual bool CanBeCaught(Creature c) { return c.def.catchable; }

        void UpdateCreatures(float dt)
        {
            foreach (var n in nets) n.prog = 0f;
            for (int i = creatures.Count - 1; i >= 0; i--)
            {
                var c = creatures[i];
                c.Update(dt, this);
                if (c.fadingOut && c.alpha <= 0f) { OnCreatureRemoved(c); c.Destroy(); creatures.RemoveAt(i); }
            }
            if (!IsPlaying || ButtonMode || !UsesNets) return;

            for (int ci = 0; ci < creatures.Count; ci++)
            {
                var c = creatures[ci];
                if (c.state != Creature.State.Swim || c.alpha < 1f || c.fadingOut) continue;

                if (c.IsJelly)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        var n = nets[j];
                        if (n.stunT <= 0f && Vector2.Distance(c.pos, n.pos) < NETR * 0.85f + c.Radius(R) * 0.4f) { Sting(j, c); break; }
                    }
                    continue;
                }
                if (!CanBeCaught(c)) continue;

                int hit = -1;
                for (int j = 0; j < 4; j++)
                {
                    var n = nets[j];
                    if (n.load.Count >= CAP || n.stunT > 0f || n.speed > CATCH * R) continue;
                    if (Vector2.Distance(c.pos, n.pos) < NETR * 0.72f) { hit = j; break; }
                }
                if (hit >= 0)
                {
                    if (c.holdNet != hit) { c.holdNet = hit; c.hold = 0f; }
                    c.hold += dt;
                    float req = c.HoldRequired;
                    nets[hit].prog = Mathf.Max(nets[hit].prog, c.hold / req);
                    if (c.hold >= req) Catch(c, hit);
                }
                else
                {
                    c.hold = Mathf.Max(0f, c.hold - dt * 2f);
                    if (c.hold <= 0f) c.holdNet = -1;
                }
            }
        }

        protected virtual void OnCreatureRemoved(Creature c) { }

        protected SpeciesDef PickSpecies(System.Predicate<SpeciesDef> allow)
        {
            float total = 0f;
            foreach (var s in species) if (s.catchable && s.spawnWeight > 0f && s.prefabOverride != null && allow(s)) total += s.spawnWeight;
            if (total <= 0f) return null;
            float r = Random.value * total;
            foreach (var s in species)
            {
                if (!s.catchable || s.spawnWeight <= 0f || s.prefabOverride == null || !allow(s)) continue;
                r -= s.spawnWeight;
                if (r <= 0f) return s;
            }
            return null;
        }

        protected Creature SpawnAt(SpeciesDef def, Vector2 p, int zone)
        {
            if (def == null || def.prefabOverride == null) return null;
            var c = new Creature(def, stage, p) { zone = zone };
            creatures.Add(c);
            fx.Ripple(p, R * 0.08f, new Color(0.8f, 0.97f, 0.95f));
            return c;
        }

        protected void Catch(Creature c, int i)
        {
            c.Catch(i);
            nets[i].load.Add(c);
            fx.Ripple(c.pos, NETR * 1.2f, Color.white);
            sfx.Play("catch");
        }

        protected void NetPop(int i, string text, Color color)
        {
            float rot = PlayerTextRot(i);
            fx.Pop(KeepInside(nets[i].pos + Up(rot) * NETR * 1.4f, NETR * 0.8f), text, color, rot, NETR * 0.55f);
        }

        protected void DropLoad(int i, string text)
        {
            var n = nets[i];
            foreach (var c in n.load) c.StartFly(n.vel, this);
            n.load.Clear();
            n.fastT = 0f;
            NetPop(i, text, Color.white);
            sfx.Play("drop");
        }

        void Sting(int i, Creature jelly)
        {
            var n = nets[i];
            if (n.load.Count > 0) DropLoad(i, "찌릿!");
            else NetPop(i, "찌릿!", new Color(0.85f, 0.7f, 1f));
            n.stunT = 1.6f;
            jelly.Bounce(n.pos, R);
            fx.Ripple(n.pos, NETR * 1.5f, new Color(0.8f, 0.6f, 1f));
            sfx.Play("sting");
        }

        protected void ReleaseAllLoads()
        {
            foreach (var n in nets)
            {
                foreach (var c in n.load) c.Release();
                n.load.Clear();
                n.fastT = 0f;
            }
        }

        void ResetNets()
        {
            for (int i = 0; i < 4; i++)
            {
                var n = nets[i];
                n.pos = n.target = NetHome(i);
                n.vel = Vector2.zero;
                n.speed = 0f; n.stunT = 0f; n.prog = 0f;
            }
        }

        protected void ClearCreatures()
        {
            foreach (var c in creatures) c.Destroy();
            creatures.Clear();
        }

        // ================================================================ 게임 흐름
        public void StartGame()
        {
            ReleaseAllLoads();
            fx.Clear();
            OnStartGame();
            ResetNets();
            remaining = settings.durationSec;
            countT = 3f;
            lastTick = 99;
            startFlashT = 0f;
            state = GameState.Countdown;
        }

        public void EnterReady()
        {
            ReleaseAllLoads();
            OnEnterReady();
            state = GameState.Ready;
        }

        void Pause() { stateBeforePause = state; state = GameState.Paused; }

        void Resume() { if (state == GameState.Paused) state = stateBeforePause; }

        void EndGame()
        {
            state = GameState.Results;
            resultT = 0f;
            ReleaseAllLoads();
            sfx.Play("end");
            OnEndGame();
        }

        void UpdateState(float dt)
        {
            switch (state)
            {
                case GameState.Countdown:
                {
                    countT -= dt;
                    int c = Mathf.CeilToInt(countT);
                    if (c != lastTick && c > 0) { lastTick = c; sfx.Play("count"); }
                    if (countT <= 0f) { state = GameState.Playing; startFlashT = 0.8f; lastTick = 99; sfx.Play("start"); }
                    break;
                }
                case GameState.Playing:
                {
                    remaining -= dt;
                    startFlashT -= dt;
                    int c = Mathf.CeilToInt(remaining);
                    if (c <= 5 && c > 0 && c != lastTick) { lastTick = c; sfx.Play("tick"); }
                    if (remaining <= 0f) { remaining = 0f; EndGame(); }
                    break;
                }
                case GameState.Results:
                    resultT += dt;
                    if (LauncherSession.Sequence)
                    {
                        // 게임당 시간(판 수)만큼 이 게임을 반복하고 다음 게임으로
                        if (resultT >= LauncherSession.GapSeconds && LauncherSession.FinishRound()) StartGame();
                    }
                    else if (resultT > 60f) EnterReady();
                    break;
            }
        }

        // ================================================================ 그리기
        void Render()
        {
            foreach (var n in nets) n.Render(this, clock);

            bool showTimer = state == GameState.Countdown || state == GameState.Playing || state == GameState.Paused;
            int t = Mathf.Max(0, Mathf.CeilToInt(remaining));
            string timer = (t / 60) + ":" + (t % 60).ToString("00");
            bool warn = state == GameState.Playing && remaining <= 10f;
            foreach (var tt in timerTexts)
            {
                tt.Visible = showTimer;
                if (!showTimer) continue;
                tt.Text = timer;
                tt.Color = warn ? new Color(1f, 0.42f, 0.35f) : Color.white;
            }

            string big = null;
            if (state == GameState.Countdown) big = Mathf.Max(1, Mathf.CeilToInt(countT)).ToString();
            else if (state == GameState.Playing && startFlashT > 0f) big = "시작!";
            else if (state == GameState.Paused) big = "일시정지";
            bigText.Visible = big != null;
            if (big != null) bigText.Text = big;

            string title = null, sub = null;
            Color titleColor = Color.white;
            if (state == GameState.Ready)
            {
                title = GameTitle;
                sub = null;
            }
            else if (state == GameState.Results)
            {
                ResultTitle(out title, out sub, out titleColor);
                if (LauncherSession.Sequence)
                {
                    var next = LauncherSession.NextGame;
                    int left = Mathf.Max(0, Mathf.CeilToInt(LauncherSession.GapSeconds - resultT));
                    string what = LauncherSession.LastRoundHere
                        ? "다음 게임: " + (next != null ? next.title : "")
                        : "한 판 더! (" + (LauncherSession.RoundsDone + 2) + "/" + LauncherSession.RoundsPerGame + "판)";
                    sub = (string.IsNullOrEmpty(sub) ? "" : sub + "   ") + what + " (" + left + "초)";
                }
            }
            bool showName = state == GameState.Countdown || (state == GameState.Playing && remaining > settings.durationSec - 2.5f);
            foreach (var nt in nameTexts) { nt.Visible = showName; if (showName) nt.Text = GameTitle; }
            for (int i = 0; i < 2; i++)
            {
                titleTexts[i].Visible = title != null;
                subTexts[i].Visible = sub != null;
                if (title != null) { titleTexts[i].Text = title; titleTexts[i].Color = titleColor; }
                if (sub != null) subTexts[i].Text = sub;
            }
            // 한 줄 설명: 결과 화면에서는 숨기고, 카운트다운 동안은 살짝 깜빡여 눈에 띄게
            foreach (var ht in hintTexts)
            {
                if (state == GameState.Results) { ht.Visible = false; continue; }
                ht.Visible = ButtonMode || !UsesNets || LauncherSession.Find(MusicKey) != null;
                ht.Alpha = state == GameState.Countdown ? 0.65f + 0.35f * Mathf.Sin(clock * 6f) : 1f;
            }
            RenderGame();
        }

        // ================================================================ 추적
        void StartTracking()
        {
            if (tracker == null) tracker = new TrackingReceiver();
            tracker.Start(settings.trackingPort);
        }

        void StopTracking()
        {
            if (tracker != null) { tracker.Dispose(); tracker = null; }
        }

        protected virtual void OnDestroy() { StopTracking(); }

        void OnApplicationQuit() { StopTracking(); }
    }
}
