using System.Collections.Generic;
using UnityEngine;

namespace FishPond
{
    /// <summary>
    /// 게임 4 · 거북이 알 지키기 — 4명이 함께 하는 협동 방어 게임.
    /// 원 가운데 모래섬, 섬 한가운데 둥지에 거북이 알. 둘레는 바다.
    ///  뜰채 대신 뿅망치. 모래섬은 플레이어 색깔로 4구역.
    ///   · 버튼 방식(기본): 내 색 구역에 게·갈매기가 들어오면 내 앞 둥근 「콩!」 버튼(또는 숫자 키 1~4)을
    ///     누르면 뿅망치가 그 녀석을 내려침. 구역이 비었는데 누르면 헛방(잠깐 쉼).
    ///   · 직접 방식: 바닥 아무 데나 누르면 그 자리를 내려침.
    ///  1단계 (알 지키기): 게가 바다에서 기어 올라오고 갈매기가 날아와 알을 노림.
    ///     · 게·갈매기를 뿅망치로 맞히면 놀라서 바다로 도망감 → 퇴치
    ///  2단계 (부화): 남은 시간이 얼마 안 남으면 알이 깨고 아기 거북이 바다로 기어감.
    ///     · 천적은 이제 아기 거북을 노림. 아기 거북을 살짝 콩 하면 깜짝 놀라 바다로 빨리 기어감 → 구출
    ///  결과: 바다에 무사히 들어간 아기 거북 수 (별 3개까지)
    /// </summary>
    [DisallowMultipleComponent]
    public class TurtleNestGame : PondGame
    {
        enum Kind { Crab, Gull, Baby, Egg }

        class Agent
        {
            public Kind kind;
            public Creature target;
            public bool leaving;
            public float t, phase, dir;
            public SpriteRenderer shadow;
            public int helper = -1;     // 아기 거북: 마지막으로 콩 해 준 플레이어
            public float boostT;        // 아기 거북: 깜짝 놀라 빨리 기어가는 남은 시간
        }

        class Swing { public ToyHammer hammer; public int player; }
        readonly List<Swing> swings = new List<Swing>();
        readonly HashSet<int> downPointers = new HashSet<int>(), nowPointers = new HashSet<int>();
        readonly List<InputBridge.Pointer> ptrs = new List<InputBridge.Pointer>();
        readonly bool[] sensorDown = new bool[TrackingReceiver.MaxPoints];

        const int MaxCrabs = 6;

        float islandR, nestR;
        SpeciesDef crabDef, gullDef, babyDef, eggDef;
        readonly Dictionary<Creature, Agent> agents = new Dictionary<Creature, Agent>();
        readonly List<Creature> eggs = new List<Creature>();
        readonly List<Creature> babies = new List<Creature>();
        readonly List<KeyValuePair<Creature, float>> hatchQueue = new List<KeyValuePair<Creature, float>>();
        readonly int[] shooed = new int[4], carried = new int[4];
        int saved, eatenEggs, eatenBabies, startEggs;
        bool hatchPhase;
        float crabT, gullT, fishT;
        Material eggMat;

        FloorText[] badges, statusTexts;

        protected override string SettingsKey { get { return "TurtleNest.Settings.v1"; } }
        public override string GameTitle { get { return "거북이 알 지키기"; } }
        protected override string MusicKey { get { return "TurtleNest"; } }
        protected override string ButtonHint { get { return ButtonMode ? "내 색 모래에 게·갈매기가 오면 콩!" : "게와 갈매기를 뿅망치로 콩!"; } }
        protected override bool UsesNets { get { return false; } }
        protected override bool HasPressButtons { get { return ButtonMode; } }
        protected override string ButtonWord { get { return "콩!"; } }
        readonly float[] hammerCool = new float[4];

        /// <summary>섬 위 i번 플레이어 색 구역 안인가 (내 자리 방향 ±45°)</summary>
        bool InZone(Vector2 p, int i)
        {
            if (p.magnitude > islandR * 1.03f) return false;
            float a = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(a, PlayerDeg[i])) <= 45f;
        }

        /// <summary>구역 안의 천적 (둥지에 가장 가까운 녀석부터)</summary>
        Creature ThreatInZone(int i)
        {
            Creature best = null;
            float bd = float.MaxValue;
            foreach (var kv in agents)
            {
                var a = kv.Value;
                if (a.leaving || kv.Key.fadingOut || (a.kind != Kind.Crab && a.kind != Kind.Gull)) continue;
                if (!InZone(kv.Key.pos, i)) continue;
                float d = kv.Key.pos.sqrMagnitude;
                if (d < bd) { bd = d; best = kv.Key; }
            }
            return best;
        }

        Creature BabyInZone(int i)
        {
            foreach (var b in babies)
                if (!b.fadingOut && InZone(b.pos, i) && agents.ContainsKey(b) && agents[b].boostT <= 0f) return b;
            return null;
        }

        protected override bool CustomButtonReady(int i) { return hammerCool[i] <= 0f && ThreatInZone(i) != null; }

        void ZoneStrike(int i)
        {
            if (!IsPlaying || hammerCool[i] > 0f) return;
            FlashPressButton(i);
            var t = ThreatInZone(i);
            if (t == null) t = BabyInZone(i);
            if (t != null)
            {
                hammerCool[i] = 0.3f;
                // 망치가 내려오는 동안 움직일 만큼 살짝 앞을 노림
                var ahead = new Vector2(Mathf.Cos(t.heading), Mathf.Sin(t.heading));
                Strike(t.pos + ahead * HR * 0.25f, i);
            }
            else
            {
                hammerCool[i] = 0.8f;   // 빈 구역을 마구 두드리지 않게 잠깐 쉼
                Strike(Dir(PlayerDeg[i]) * islandR * 0.62f, i);
            }
        }

        /// <summary>뿅망치 머리 크기 (런처의 「뜰채 크기」 설정을 그대로 씀)</summary>
        float HR { get { return circleR * 0.07f * Mathf.Clamp(LauncherSession.Settings.netScale, 0.5f, 2f); } }

        float HatchAt { get { return Mathf.Min(35f, settings.durationSec * 0.4f); } }

        // ================================================================ 준비
        protected override void CreateGameObjects()
        {
            crabDef = species.Find(s => s.id == SpeciesId.Crab);
            gullDef = species.Find(s => s.id == SpeciesId.Seagull);
            eggDef = species.Find(s => s.id == SpeciesId.TurtleEgg);
            babyDef = species.Find(s => s.id == SpeciesId.Hatchling);
            // 아기 거북 모델이 따로 없으면 바다거북 모델을 작게 씀
            var turtle = species.Find(s => s.id == SpeciesId.SeaTurtle);
            if (babyDef != null && babyDef.prefabOverride == null && turtle != null)
            {
                babyDef.prefabOverride = turtle.prefabOverride;
                babyDef.prefabSideView = turtle.prefabSideView;
                babyDef.prefabRotation = turtle.prefabRotation;
                babyDef.prefabTilt = turtle.prefabTilt;
                babyDef.prefabScale = turtle.prefabScale;
                babyDef.animatorController = turtle.animatorController;
            }
            var sh = Shader.Find("Standard");
            if (sh != null)
            {
                eggMat = new Material(sh) { name = "TurtleEgg" };
                eggMat.color = new Color(0.97f, 0.95f, 0.88f);
                if (eggMat.HasProperty("_Glossiness")) eggMat.SetFloat("_Glossiness", 0.35f);
            }

            var light = new Color(0.9f, 0.97f, 0.95f);
            badges = new FloorText[4];
            for (int i = 0; i < 4; i++) badges[i] = new FloorText(stage, "badge" + i, 80, PlayerColors[i], 1f);
            statusTexts = new[] { new FloorText(stage, "statusA", 80, light, 1f), new FloorText(stage, "statusB", 80, light, 1f) };
        }

        protected override void LayoutGame()
        {
            R = circleR * 0.66f;
            islandR = circleR * 0.56f;
            nestR = islandR * 0.2f;
            NETR = Mathf.Max(circleR * 0.07f, R * 0.16f);
        }

        protected override void OnRescale(float k)
        {
            foreach (var kv in agents) if (kv.Value.shadow != null) kv.Value.shadow.transform.localScale *= k;
        }

        protected override Vector2 NetHome(int i) { return Dir(PlayerDeg[i]) * circleR * 0.72f; }

        // 버튼 방식: 뜰채는 섬과 그 둘레를 돌아다니고, 잡은 게·아기 거북은 가까운 바다로 가져감
        protected override Vector2 PatrolPoint(int i)
        {
            float a = Random.value * Mathf.PI * 2f, r = Mathf.Sqrt(Random.value) * islandR * 1.15f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        protected override Vector2 DeliverPoint(int i)
        {
            var p = nets[i].pos;
            var dir = p.magnitude > 1e-3f ? p.normalized : Dir(PlayerDeg[i]);
            return dir * islandR * 1.3f;
        }

        Creature GullInNet(int i)
        {
            var n = nets[i];
            if (gullDef == null) return null;
            foreach (var kv in agents)
            {
                if (kv.Value.kind != Kind.Gull || kv.Value.leaving || kv.Key.fadingOut) continue;
                if (Vector2.Distance(n.pos, kv.Key.pos) < NETR * 1.15f + R * gullDef.length * 0.3f) return kv.Key;
            }
            return null;
        }

        void ShooGull(Creature c, Agent a, int i) { ShooGull(c, a, i, nets[i].pos, true); }

        void ShooGull(Creature c, Agent a, int i, Vector2 from, bool pop)
        {
            a.leaving = true;
            a.target = null;
            var away = c.pos - from;
            if (away.sqrMagnitude < 1e-6f) away = c.pos;
            c.heading = Mathf.Atan2(away.y, away.x);
            if (IsPlaying)
            {
                shooed[i]++;
                if (pop) NetPop(i, "훠이!", new Color(0.85f, 0.95f, 1f));
                sfx.Play("shoo");
            }
        }

        // 버튼 방식: 갈매기가 뜰채 안에 있을 때 누르면 쫓아냄
        protected override bool OnButtonPress(int i)
        {
            var g = GullInNet(i);
            if (g == null) return false;
            ShooGull(g, agents[g], i);
            return true;
        }

        protected override bool ExtraTargetInNet(int i) { return GullInNet(i) != null; }

        // ================================================================ 구역: 0 = 바다 물고기(섬 둘레 바다), 1 = 섬 위의 생물
        float SeaIn { get { return islandR * 1.1f; } }
        float SeaOut { get { return circleR * 0.9f; } }

        public override Vector2 RandomTarget(Creature c)
        {
            if (c.zone != 0) return base.RandomTarget(c);
            float a = Random.value * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(SeaIn * 1.05f, SeaOut * 0.95f);
        }

        public override bool NearEdge(Creature c, Vector2 p, float f)
        {
            if (c.zone != 0) return p.magnitude > circleR * 0.88f;
            float r = p.magnitude;
            return r < SeaIn * 1.05f || r > SeaOut * 0.95f;
        }

        public override Vector2 Inward(Creature c, Vector2 p)
        {
            if (c.zone != 0) return -p;
            return p.normalized * (SeaIn + SeaOut) * 0.5f - p;
        }

        public override Vector2 ClampToZone(Creature c, Vector2 p, float f)
        {
            float r = p.magnitude;
            if (r < 1e-5f) return p;
            if (c.zone == 0) return p / r * Mathf.Clamp(r, SeaIn, SeaOut);
            float lim = circleR * 0.92f;
            return r > lim ? p / r * lim : p;
        }

        protected override bool CanBeCaught(Creature c)
        {
            Agent a;
            if (!agents.TryGetValue(c, out a)) return false;   // 바다 물고기는 잡지 않음
            // 게는 섬(모래) 위에 올라온 뒤에만 잡힘 (바다에 가만히 둔 뜰채에 저절로 걸리지 않게)
            if (a.kind == Kind.Crab) return !a.leaving && c.pos.magnitude < islandR * 1.02f;
            return a.kind == Kind.Baby;
        }

        // ================================================================ 배경: 바다 + 가운데 모래섬
        bool AngleFree(float deg)
        {
            foreach (var b in PlayerDeg) if (Mathf.Abs(Mathf.DeltaAngle(deg, b)) < 13f) return false;
            foreach (var t in new[] { 0f, 90f, 180f, 270f })
                if (Mathf.Abs(Mathf.DeltaAngle(deg, t)) < 11f) return false;   // 타이머·현황 글자 자리
            return true;
        }

        protected override void BuildEnvironment()
        {
            var rnd = new System.Random(23);
            System.Func<float> rf = () => (float)rnd.NextDouble();
            float C = circleR;
            AddWater(Art.Water, C, 1);
            AddIsland();
            AddZones();

            // 바깥 고리: 산호초 (플레이어 자리·글자 자리는 비움)
            BuildReef(rnd, (rMin, rMax) =>
            {
                for (int k = 0; k < 40; k++)
                {
                    float deg = rf() * 360f;
                    if (!AngleFree(deg)) continue;
                    return Dir(deg) * Mathf.Lerp(rMin, rMax, Mathf.Sqrt(rf()));
                }
                return new Vector2(rMax, 0f);
            }, C * 0.8f, C * 0.96f, 0.75f);

            // 얕은 바다: 해안선 따라 바위 몇 개
            for (int i = 0; i < 9; i++)
            {
                float deg = rf() * 360f;
                if (!AngleFree(deg)) continue;
                PlaceDecor(rnd, DecorKind.Rock, Dir(deg) * islandR * (1.0f + rf() * 0.08f), C * (0.04f + rf() * 0.04f), 0.35f, 0.3f, false);
            }
            // 섬 위: 조개껍데기·불가사리 (둥지 근처는 비움)
            for (int i = 0; i < 12; i++)
            {
                var p = Dir(rf() * 360f) * islandR * (0.35f + rf() * 0.55f);
                var kind = i % 2 == 0 ? DecorKind.Shell : DecorKind.Starfish;
                PlaceDecor(rnd, kind, p, C * (0.025f + rf() * 0.015f), 0.6f, 0.08f, false);
            }
            // 바다 바닥 무더기 (섬과 산호초 사이)
            BuildFloorClusters(rnd, () =>
            {
                float a = rf() * 360f;
                return Dir(a) * C * (0.66f + rf() * 0.1f);
            }, 5, C * 0.07f, true);
            AddEdgeShade();
        }

        /// <summary>
        /// 모래섬: 물 바닥과 같은 모래 모델을 물 층(z 0.95)보다 앞에 한 번 더 깔고,
        /// 재질을 SandIsland 셰이더로 바꿔 둥글게 오려 냄 (물빛이 덮이지 않은 마른 모래).
        /// </summary>
        void AddIsland()
        {
            var sh = Shader.Find("FishPond/SandIsland");
            var cat = SpeciesCatalog.Load();
            if (sh == null || cat == null || cat.seabedPrefab == null) return;
            var bed = new DecorDef { kind = DecorKind.Rock, prefab = cat.seabedPrefab, rotation = cat.seabedRotation, scale = 1f };
            var t = Decor.Place(bed, env, Vector2.zero, islandR * 2.4f, 0f, 0.9f, 0.02f, true);
            if (t == null) return;
            t.name = "SandIsland";
            if (sandMats == null) sandMats = new Dictionary<Material, Material>();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    var src = mats[m];
                    if (src == null) continue;
                    Material dst;
                    if (!sandMats.TryGetValue(src, out dst))
                    {
                        dst = new Material(sh) { name = "SandIsland" };
                        var tex = MainTexture(src);
                        if (tex != null) dst.SetTexture("_MainTex", tex);
                        sandMats[src] = dst;
                    }
                    mats[m] = dst;
                }
                r.sharedMaterials = mats;
                r.sortingOrder = 2;
            }
            UpdateIslandShape();
        }

        Dictionary<Material, Material> sandMats;

        /// <summary>모래섬을 플레이어 색깔 4구역으로: 옅은 색 부채꼴 + 바깥 테두리 띠 + 경계 점선</summary>
        void AddZones()
        {
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) return;
            var mat = new Material(sh) { name = "TurtleZones" };
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            float rIn = nestR * 1.45f, rOut = islandR * 0.985f, rBand = islandR * 0.9f;
            for (int i = 0; i < 4; i++)
            {
                var pc = PlayerColors[i];
                float a0 = PlayerDeg[i] - 44f, a1 = PlayerDeg[i] + 44f;
                Fan(verts, cols, tris, a0, a1, rIn, rBand, new Color(pc.r, pc.g, pc.b, 0.05f), new Color(pc.r, pc.g, pc.b, 0.24f));
                Fan(verts, cols, tris, a0, a1, rBand, rOut, new Color(pc.r, pc.g, pc.b, 0.6f), new Color(pc.r, pc.g, pc.b, 0.6f));
            }
            var mesh = new Mesh { name = "TurtleZones" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            var go = new GameObject("PlayerZones");
            go.transform.SetParent(env, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.5f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.sortingOrder = 3;
            // 구역 경계: 흰 점선
            foreach (var d in PlayerDeg)
            {
                float deg = d + 45f;
                for (float r = rIn; r < rOut; r += islandR * 0.07f)
                    Spr(env, "zoneDash", Art.Circle, new Color(1f, 1f, 1f, 0.55f), 4, Dir(deg) * r,
                        Vector2.one * islandR * 0.022f, 0f, 0.45f);
            }
        }

        static void Fan(List<Vector3> v, List<Color> c, List<int> t, float a0, float a1, float r0, float r1, Color in0, Color in1)
        {
            int steps = 24;
            int b = v.Count;
            for (int k = 0; k <= steps; k++)
            {
                float a = Mathf.Lerp(a0, a1, k / (float)steps) * Mathf.Deg2Rad;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v.Add(d * r0); c.Add(in0);
                v.Add(d * r1); c.Add(in1);
            }
            for (int k = 0; k < steps; k++)
            {
                int i0 = b + k * 2;
                t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 1);
                t.Add(i0 + 1); t.Add(i0 + 2); t.Add(i0 + 3);
            }
        }

        static Texture MainTexture(Material m)
        {
            foreach (var name in m.GetTexturePropertyNames())
            {
                string n = name.ToLowerInvariant();
                if (!(n.Contains("basecolor") || n.Contains("maintex") || n.Contains("albedo") || n.Contains("diffuse"))) continue;
                var t = m.GetTexture(name);
                if (t != null) return t;
            }
            return m.mainTexture;
        }

        /// <summary>섬 모양(중심·반지름)을 화면 좌표로 셰이더에 알려 줌 (투사 보정으로 무대가 움직여도 맞게)</summary>
        void UpdateIslandShape()
        {
            if (sandMats == null) return;
            var c = stage.TransformPoint(Vector3.zero);
            var sc = stage.lossyScale;
            var size = new Vector4(islandR * Mathf.Abs(sc.x), islandR * Mathf.Abs(sc.y), 0f, 0f);
            foreach (var m in sandMats.Values)
            {
                m.SetVector("_Center", new Vector4(c.x, c.y, 0f, 0f));
                m.SetVector("_Size", size);
            }
        }

        protected override void LayoutTexts()
        {
            base.LayoutTexts();
            float C = circleR, fs = C * 0.075f;
            statusTexts[0].SetHeight(fs * 0.55f); statusTexts[0].Place(new Vector2(0f, -C * 0.86f), 0f, -3f);
            statusTexts[1].SetHeight(fs * 0.55f); statusTexts[1].Place(new Vector2(0f, C * 0.86f), 180f, -3f);
            foreach (var t in statusTexts) t.Backdrop(new Vector2(fs * 6.5f, fs * 1.0f), new Color(0.01f, 0.06f, 0.1f, 0.6f));
            for (int i = 0; i < 4; i++)
            {
                if (pressButtons != null)
                {
                    // 개수는 내 앞 「콩!」 버튼 안쪽 아래에
                    badges[i].SetHeight(C * 0.026f);
                    badges[i].Place(Dir(PlayerDeg[i]) * C * 0.84f - Up(PlayerTextRot(i)) * C * 0.04f, PlayerTextRot(i), -3f);
                    badges[i].Backdrop(new Vector2(C * 0.16f, C * 0.08f), new Color(0.01f, 0.06f, 0.1f, 0f));
                }
                else
                {
                    // 개수는 내 앞 바다 위에
                    badges[i].SetHeight(C * 0.03f);
                    badges[i].Place(Dir(PlayerDeg[i]) * C * 0.84f, PlayerTextRot(i), -3f);
                    badges[i].Backdrop(new Vector2(C * 0.17f, C * 0.09f), new Color(0.01f, 0.06f, 0.1f, 0.55f));
                }
            }
        }

        // ================================================================ 생물 만들기
        Agent AddAgent(Creature c, Kind kind)
        {
            var a = new Agent { kind = kind, phase = Random.value * 10f, t = Random.Range(0.6f, 1.4f) };
            agents[c] = a;
            return a;
        }

        void SpawnEggs()
        {
            int n = Mathf.Clamp(settings.eggCount, 4, 20);
            startEggs = n;
            if (eggDef == null || eggDef.prefabOverride == null) return;
            for (int i = 0; i < n; i++)
            {
                // 해바라기 씨 배열로 둥지에 촘촘히
                float r = nestR * Mathf.Sqrt((i + 0.5f) / n);
                float a = i * 2.39996f;
                var c = SpawnAt(eggDef, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, 1);
                if (c == null) continue;
                c.heading = Random.value * Mathf.PI * 2f;
                if (eggMat != null)
                    foreach (var rr in c.go.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = rr.sharedMaterials;
                        for (int m = 0; m < mats.Length; m++) mats[m] = eggMat;
                        rr.sharedMaterials = mats;
                    }
                eggs.Add(c);
                AddAgent(c, Kind.Egg).dir = c.heading;
            }
        }

        void SpawnSeaFish()
        {
            var def = PickSpecies(s => SpeciesDefaults.IsSeaLife(s.id) && s.id != SpeciesId.SeaTurtle);
            float a = Random.value * Mathf.PI * 2f;
            SpawnAt(def, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(SeaIn * 1.05f, SeaOut * 0.95f), 0);
        }

        int CountKind(Kind k)
        {
            int n = 0;
            foreach (var kv in agents) if (kv.Value.kind == k && !kv.Key.fadingOut) n++;
            return n;
        }

        void SpawnCrab()
        {
            if (crabDef == null || crabDef.prefabOverride == null) return;
            float deg = Random.value * 360f;
            var c = SpawnAt(crabDef, Dir(deg) * circleR * 0.84f, 1);
            if (c == null) return;
            c.heading = (deg + 180f) * Mathf.Deg2Rad;
            AddAgent(c, Kind.Crab);
        }

        void SpawnGull()
        {
            if (gullDef == null || gullDef.prefabOverride == null) return;
            float deg = Random.value * 360f;
            var c = SpawnAt(gullDef, Dir(deg) * circleR * 0.95f, 1);
            if (c == null) return;
            c.heading = (deg + 180f + Random.Range(-40f, 40f)) * Mathf.Deg2Rad;
            c.lift = 2.2f;
            c.scaleMul = 0.7f;   // 날개를 편 폭이 몸길이의 두 배쯤이라 작게
            var a = AddAgent(c, Kind.Gull);
            // 날고 있는 높이를 보여 주는 그림자
            a.shadow = Spr(stage, "gullShadow", Art.SoftCircle, new Color(0f, 0.02f, 0.05f, 0.35f), 9,
                           c.pos, new Vector2(R * gullDef.length * 0.7f, R * gullDef.length * 1.1f), 0f, 0.2f);
        }

        void Hatch(Creature egg)
        {
            if (!eggs.Remove(egg)) return;
            var p = egg.pos;
            RemoveCreature(egg);
            fx.Ripple(p, NETR * 0.8f, new Color(1f, 0.95f, 0.75f));
            if (babyDef == null || babyDef.prefabOverride == null) return;
            var b = SpawnAt(babyDef, p, 1);
            if (b == null) return;
            b.scaleMul = 1.4f;   // 바닥 투사에서 잘 보이게 조금 크게
            var a = AddAgent(b, Kind.Baby);
            // 둥지 바깥쪽으로, 조금씩 다른 방향
            a.dir = Mathf.Atan2(p.y, p.x) + Random.Range(-0.45f, 0.45f);
            if (p.magnitude < 1e-3f) a.dir = Random.value * Mathf.PI * 2f;
            b.heading = a.dir;
            babies.Add(b);
        }

        void RemoveCreature(Creature c)
        {
            Agent a;
            if (agents.TryGetValue(c, out a) && a.shadow != null) Destroy(a.shadow.gameObject);
            agents.Remove(c);
            eggs.Remove(c);
            babies.Remove(c);
            creatures.Remove(c);
            c.Destroy();
        }

        protected override void OnCreatureRemoved(Creature c)
        {
            Agent a;
            if (agents.TryGetValue(c, out a) && a.shadow != null) Destroy(a.shadow.gameObject);
            agents.Remove(c);
            eggs.Remove(c);
            babies.Remove(c);
        }

        void ResetAll()
        {
            foreach (var kv in agents) if (kv.Value.shadow != null) Destroy(kv.Value.shadow.gameObject);
            agents.Clear();
            eggs.Clear();
            babies.Clear();
            hatchQueue.Clear();
            ClearCreatures();
            for (int i = 0; i < 4; i++) { shooed[i] = 0; carried[i] = 0; }
            ClearSwings();
            saved = eatenEggs = eatenBabies = 0;
            hatchPhase = false;
            crabT = 3f; gullT = 8f; fishT = 0f;
            SpawnEggs();
            for (int i = 0; i < settings.creatureCount / 2; i++) SpawnSeaFish();
        }

        // ================================================================ 움직임 (게·갈매기·아기 거북·알)
        Creature NearestPrey(Vector2 from)
        {
            var list = hatchPhase && babies.Count > 0 ? babies : eggs;
            Creature best = null;
            float bd = float.MaxValue;
            foreach (var c in list)
            {
                if (c.state != Creature.State.Swim || c.fadingOut) continue;
                float d = (c.pos - from).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        bool Alive(Creature c) { return c != null && agents.ContainsKey(c) && !c.fadingOut && c.state == Creature.State.Swim; }

        public override bool MoveCustom(Creature c, float dt)
        {
            Agent a;
            if (!agents.TryGetValue(c, out a)) return false;
            switch (a.kind)
            {
                case Kind.Egg: MoveEgg(c, a, dt); break;
                case Kind.Crab: MoveCrab(c, a, dt); break;
                case Kind.Gull: MoveGull(c, a, dt); break;
                case Kind.Baby: MoveBaby(c, a, dt); break;
            }
            return true;
        }

        void MoveEgg(Creature c, Agent a, float dt)
        {
            c.Anim = 0f;
            // 부화 직전에는 달그락달그락 흔들림
            bool soon = IsPlaying && !hatchPhase && remaining < HatchAt + 6f;
            c.heading = a.dir + (soon ? Mathf.Sin(clock * 22f + a.phase) * 0.18f : 0f);
        }

        void MoveCrab(Creature c, Agent a, float dt)
        {
            float R0 = R;
            Vector2 goal;
            if (a.leaving)
            {
                goal = c.pos.normalized * circleR;
                if (c.pos.magnitude > circleR * 0.86f) c.fadingOut = true;
            }
            else
            {
                if (!Alive(a.target)) a.target = NearestPrey(c.pos);
                goal = a.target != null ? a.target.pos : Vector2.zero;
            }
            // 게걸음: 잠깐 가다 멈췄다를 반복
            a.t -= dt;
            if (a.t <= -0.45f) a.t = Random.Range(0.8f, 1.6f);
            bool moving = a.t > 0f || a.leaving;
            var to = goal - c.pos;
            float dist = to.magnitude;
            if (moving && dist > 1e-4f)
            {
                var dir = to / dist;
                var side = new Vector2(-dir.y, dir.x) * Mathf.Sin(clock * 3f + a.phase) * 0.35f;
                float spd = crabDef.speed * R0 * (a.leaving ? 1.8f : 1f) * (c.hold > 0f ? 0.25f : 1f);
                c.pos += (dir + side).normalized * spd * dt;
                float want = Mathf.Atan2(dir.y, dir.x);
                c.heading = Mathf.LerpAngle(c.heading * Mathf.Rad2Deg, want * Mathf.Rad2Deg, 1f - Mathf.Exp(-dt * 4f)) * Mathf.Deg2Rad;
            }
            c.Anim = moving ? 1f : 0.2f;
            c.pos = ClampToZone(c, c.pos, 1f);

            if (!a.leaving && a.target != null && IsPlaying && dist < R0 * (crabDef.length * 0.45f + 0.03f))
            {
                Eat(c, a, a.target);
            }
        }

        void MoveGull(Creature c, Agent a, float dt)
        {
            float speed = gullDef.speed * R * (a.leaving ? 2.4f : 1f);
            float want;
            if (a.leaving)
            {
                want = Mathf.Atan2(c.pos.y, c.pos.x);
                if (c.pos.magnitude > circleR * 0.9f) c.fadingOut = true;
            }
            else
            {
                if (!Alive(a.target)) a.target = NearestPrey(c.pos);
                var goal = a.target != null ? a.target.pos : Vector2.zero;
                var to = goal - c.pos;
                // 먹이 위를 빙 돌다가 내려꽂음
                float dist = to.magnitude;
                want = Mathf.Atan2(to.y, to.x);
                if (dist > R * 0.25f) want += Mathf.Sin(clock * 0.8f + a.phase) * 0.6f;
                if (a.target != null && IsPlaying && dist < R * 0.06f) Eat(c, a, a.target);

                // 뜰채를 휘두르면 놀라서 날아감 (버튼 방식은 버튼을 눌러야 쫓음)
                for (int i = 0; i < 4 && !ButtonMode && UsesNets; i++)
                {
                    var n = nets[i];
                    if (n.stunT > 0f || n.speed < 0.3f * R) continue;
                    if (Vector2.Distance(n.pos, c.pos) < NETR * 1.15f + R * gullDef.length * 0.3f)
                    {
                        ShooGull(c, a, i);
                        break;
                    }
                }
            }
            c.heading = Mathf.LerpAngle(c.heading * Mathf.Rad2Deg, want * Mathf.Rad2Deg, 1f - Mathf.Exp(-dt * (a.leaving ? 3f : 1.6f))) * Mathf.Deg2Rad;
            c.pos += new Vector2(Mathf.Cos(c.heading), Mathf.Sin(c.heading)) * speed * dt;
            c.Anim = 1f;
            if (a.shadow != null)
            {
                a.shadow.transform.localPosition = new Vector3(c.pos.x + R * 0.06f, c.pos.y - R * 0.09f, 0.2f);
                a.shadow.transform.localRotation = Quaternion.Euler(0f, 0f, c.heading * Mathf.Rad2Deg);
                a.shadow.color = new Color(0f, 0.02f, 0.05f, 0.35f * c.alpha);
            }
        }

        void MoveBaby(Creature c, Agent a, float dt)
        {
            // 아기 거북: 바다 쪽으로 엉금엉금 (멈칫멈칫)
            a.t -= dt;
            if (a.t <= -0.3f) a.t = Random.Range(0.6f, 1.2f);
            a.boostT = Mathf.Max(0f, a.boostT - dt);
            bool boost = a.boostT > 0f;
            bool moving = a.t > 0f || boost;
            float wiggle = Mathf.Sin(clock * 5f + a.phase) * 0.25f;
            c.heading = Mathf.LerpAngle(c.heading * Mathf.Rad2Deg, (a.dir + wiggle) * Mathf.Rad2Deg, 1f - Mathf.Exp(-dt * 3f)) * Mathf.Deg2Rad;
            if (moving)
            {
                float spd = babyDef.speed * R * (c.hold > 0f ? 0.3f : 1f) * (boost ? 3f : 1f);
                c.pos += new Vector2(Mathf.Cos(c.heading), Mathf.Sin(c.heading)) * spd * dt;
            }
            c.Anim = moving ? 1f : 0.2f;
            if (c.pos.magnitude >= islandR * 1.03f) ReachSea(c, a.helper);
        }

        void Eat(Creature predator, Agent a, Creature prey)
        {
            if (!Alive(prey)) return;
            bool isEgg = eggs.Contains(prey);
            if (isEgg) eatenEggs++; else eatenBabies++;
            fx.Ripple(prey.pos, NETR * 1.1f, new Color(1f, 0.45f, 0.4f));
            fx.Pop(prey.pos, isEgg ? "앗, 알이!" : "앗!", new Color(1f, 0.6f, 0.55f), 0f, NETR * 0.45f);
            sfx.Play("chomp");
            RemoveCreature(prey);
            a.leaving = true;
            a.target = null;
        }

        /// <summary>아기 거북이 바다에 들어감 (by = 옮겨 준 플레이어, -1이면 스스로)</summary>
        void ReachSea(Creature c, int by)
        {
            if (c.fadingOut) return;
            c.fadingOut = true;
            babies.Remove(c);
            saved++;
            if (by >= 0) carried[by]++;
            fx.Ripple(c.pos, NETR * 1.3f, new Color(0.55f, 1f, 0.8f));
            fx.Pop(c.pos, "바다로!", new Color(0.6f, 1f, 0.8f), 0f, NETR * 0.4f);
            sfx.Play("deposit");
        }

        // ================================================================ 뿅망치
        protected override void UpdateCustomInput(float dt)
        {
            for (int i = 0; i < 4; i++) hammerCool[i] = Mathf.Max(0f, hammerCool[i] - dt);
            if (ButtonMode) PollButtons(ZoneStrike);
            else FreeInput();
            UpdateSwings(dt);
        }

        void FreeInput()
        {
            // 마우스·터치: 새로 누른 자리마다 한 번씩 콩
            InputBridge.GetPointers(ptrs);
            nowPointers.Clear();
            foreach (var p in ptrs)
            {
                nowPointers.Add(p.id);
                if (downPointers.Contains(p.id)) continue;
                downPointers.Add(p.id);
                if (PointerOverPanel(p.screen)) continue;
                Strike(ScreenToStage(p.screen));
            }
            downPointers.RemoveWhere(id => !nowPointers.Contains(id));

            // 센서: 점(손·발)이 새로 나타나면 그 자리를 콩
            for (int j = 0; j < TrackingReceiver.MaxPoints; j++)
            {
                Vector2 sp;
                bool on = SensorPoint(j, out sp);
                if (on && !sensorDown[j]) Strike(sp);
                sensorDown[j] = on;
            }

            // 숫자 키 1~4: 그 자리에서 가장 가까운 천적을 콩 (없으면 내 앞 섬 가장자리)
            for (int i = 0; i < 4; i++)
                foreach (var k in PressKeys[i])
                    if (InputBridge.Down(k)) { Strike(KeyTarget(i), i); break; }
        }

        void UpdateSwings(float dt)
        {
            // 망치 움직임 + 내려친 순간 판정
            for (int s = swings.Count - 1; s >= 0; s--)
            {
                var w = swings[s];
                w.hammer.Update(dt);
                if (w.hammer.JustHit) Impact(w.hammer.At, w.player);
                if (w.hammer.Done) { w.hammer.Destroy(); swings.RemoveAt(s); }
            }
        }

        Vector2 KeyTarget(int i)
        {
            var me = Dir(PlayerDeg[i]) * circleR * 0.8f;
            Creature best = null;
            float bd = float.MaxValue;
            foreach (var kv in agents)
            {
                var a = kv.Value;
                if (a.leaving || kv.Key.fadingOut || (a.kind != Kind.Crab && a.kind != Kind.Gull)) continue;
                float d = (kv.Key.pos - me).sqrMagnitude;
                if (d < bd) { bd = d; best = kv.Key; }
            }
            return best != null ? best.pos : Dir(PlayerDeg[i]) * islandR * 0.85f;
        }

        void Strike(Vector2 pos) { Strike(pos, NearestPlayer(pos)); }

        void Strike(Vector2 pos, int player)
        {
            if (swings.Count >= 12) return;
            // 손잡이는 친 사람 쪽으로 (가운데를 칠 때도 그 사람 쪽)
            var toPlayer = Dir(PlayerDeg[player]) * circleR - pos;
            var h = new ToyHammer(stage, pos, toPlayer, HR);
            swings.Add(new Swing { hammer = h, player = player });
        }

        void Impact(Vector2 at, int player)
        {
            float rot = PlayerTextRot(player);
            int hits = 0;
            bool baby = false;
            if (IsPlaying)
            {
                var hitList = new List<KeyValuePair<Creature, Agent>>();
                foreach (var kv in agents)
                {
                    var c = kv.Key; var a = kv.Value;
                    if (c.fadingOut || a.kind == Kind.Egg) continue;
                    var def = a.kind == Kind.Crab ? crabDef : a.kind == Kind.Gull ? gullDef : babyDef;
                    float reach = HR * 1.1f + (def != null ? R * def.length * 0.3f : 0f);
                    if (Vector2.Distance(c.pos, at) < reach) hitList.Add(kv);
                }
                foreach (var kv in hitList)
                {
                    var c = kv.Key; var a = kv.Value;
                    switch (a.kind)
                    {
                        case Kind.Crab:
                            if (a.leaving) break;
                            a.leaving = true;
                            a.target = null;
                            shooed[player]++;
                            hits++;
                            break;
                        case Kind.Gull:
                            if (a.leaving) break;
                            ShooGull(c, a, player, at, false);
                            hits++;
                            break;
                        case Kind.Baby:
                            a.boostT = 1.2f;
                            a.helper = player;
                            a.t = 1f;
                            baby = true;
                            break;
                    }
                }
            }
            sfx.Play("bonk");
            if (hits > 0)
            {
                fx.Ripple(at, HR * 2.2f, new Color(1f, 0.95f, 0.6f));
                fx.Pop(at + Up(rot) * HR * 0.9f, "콩!", new Color(1f, 0.92f, 0.45f), rot, HR * 0.75f);
                if (hits > 1) fx.Pop(at - Up(rot) * HR * 0.9f, hits + "마리!", new Color(1f, 0.95f, 0.7f), rot, HR * 0.5f);
            }
            else if (baby)
            {
                fx.Ripple(at, HR * 1.6f, new Color(0.6f, 1f, 0.8f));
                fx.Pop(at + Up(rot) * HR * 0.9f, "어서 바다로!", new Color(0.6f, 1f, 0.8f), rot, HR * 0.45f);
            }
            else
            {
                fx.Ripple(at, HR * 1.2f, new Color(1f, 1f, 1f, 0.6f));
                fx.Pop(at + Up(rot) * HR * 0.9f, "뿅!", new Color(1f, 0.8f, 0.85f), rot, HR * 0.45f);
            }
        }

        void ClearSwings()
        {
            foreach (var w in swings) w.hammer.Destroy();
            swings.Clear();
        }

        // ================================================================ 진행
        protected override void UpdateGame(float dt)
        {
            UpdateIslandShape();
            // 바다 물고기 유지
            fishT -= dt;
            int fish = 0;
            foreach (var c in creatures) if (c.zone == 0 && !c.fadingOut) fish++;
            if (fishT <= 0f && fish < settings.creatureCount / 2) { SpawnSeaFish(); fishT = 1f; }

            if (!IsPlaying) return;
            float frac = settings.durationSec > 0 ? 1f - remaining / settings.durationSec : 0f;

            // 부화
            if (!hatchPhase && remaining <= HatchAt)
            {
                hatchPhase = true;
                if (eggs.Count > 0)
                {
                    foreach (var e in eggs) hatchQueue.Add(new KeyValuePair<Creature, float>(e, Random.Range(0f, 2.5f)));
                    fx.Pop(Vector2.zero, "부화!", new Color(1f, 0.95f, 0.7f), 0f, R * 0.18f);
                    fx.Pop(Vector2.zero, "부화!", new Color(1f, 0.95f, 0.7f), 180f, R * 0.18f);
                    sfx.Play("hatch");
                }
            }
            for (int i = hatchQueue.Count - 1; i >= 0; i--)
            {
                float t = hatchQueue[i].Value - dt;
                if (t <= 0f) { var e = hatchQueue[i].Key; hatchQueue.RemoveAt(i); Hatch(e); }
                else hatchQueue[i] = new KeyValuePair<Creature, float>(hatchQueue[i].Key, t);
            }

            // 천적: 점점 자주
            crabT -= dt;
            if (crabT <= 0f)
            {
                if (CountKind(Kind.Crab) < MaxCrabs) SpawnCrab();
                crabT = Mathf.Lerp(4.5f, 2.0f, frac) * Random.Range(0.8f, 1.2f);
            }
            gullT -= dt;
            if (gullT <= 0f)
            {
                if (CountKind(Kind.Gull) < (hatchPhase ? 3 : 2)) SpawnGull();
                gullT = Mathf.Lerp(10f, 5f, frac) * Random.Range(0.8f, 1.2f);
            }

            // 지킬 것이 하나도 없으면 일찍 끝
            if (eggs.Count == 0 && babies.Count == 0 && hatchQueue.Count == 0 && remaining > 0.5f)
                remaining = 0.01f;
        }

        protected override void OnNetMoved(int i, float dt)
        {
            var n = nets[i];
            if (n.load.Count == 0 || n.pos.magnitude < islandR * 1.06f) return;
            // 바다 위로 옮김 → 게는 바다로 쫓아내고, 아기 거북은 바다에 넣어 줌
            int crabs = 0, babs = 0;
            foreach (var c in n.load)
            {
                Agent a;
                if (!agents.TryGetValue(c, out a)) continue;
                c.Release();
                if (a.kind == Kind.Crab)
                {
                    a.leaving = true;
                    c.fadingOut = true;
                    crabs++;
                }
                else if (a.kind == Kind.Baby) { ReachSea(c, i); babs++; }
            }
            n.load.Clear();
            shooed[i] += crabs;
            fx.Ripple(n.pos, NETR * 1.5f, new Color(0.6f, 0.95f, 1f));
            if (babs > 0) NetPop(i, "+" + babs + " 바다로!", new Color(0.6f, 1f, 0.8f));
            else if (crabs > 0) { NetPop(i, "게 퇴치!", new Color(0.85f, 0.95f, 1f)); sfx.Play("deposit"); }
        }

        protected override void OnStartGame() { ResetAll(); }

        protected override void OnEnterReady()
        {
            if (eggs.Count == 0 || state == GameState.Results) ResetAll();
        }

        protected override void OnEndGame() { }

        int Stars
        {
            get
            {
                if (startEggs <= 0 || saved <= 0) return 0;
                float r = saved / (float)startEggs;
                return r >= 0.75f ? 3 : r >= 0.4f ? 2 : 1;
            }
        }

        protected override void ResultTitle(out string title, out string sub, out Color color)
        {
            int stars = Stars;
            color = stars >= 3 ? new Color(0.6f, 1f, 0.8f) : stars >= 1 ? new Color(1f, 0.95f, 0.7f) : new Color(1f, 0.7f, 0.6f);
            title = saved > 0 ? "아기 거북 " + saved + "마리 바다로!" : "아기 거북을 지키지 못했어요";
            string starText = new string('★', stars) + new string('☆', 3 - stars);
            int best = -1, bestN = 0;
            for (int i = 0; i < 4; i++) { int s = shooed[i] + carried[i]; if (s > bestN) { bestN = s; best = i; } }
            sub = starText + "  알 " + startEggs + "개 중 " + saved + "마리" + (best >= 0 ? " · 지킴이왕 " + ColorNames[best] : "");
        }

        protected override void RenderGame()
        {
            bool play = state == GameState.Playing || state == GameState.Countdown || state == GameState.Paused;
            bool results = state == GameState.Results;
            int best = -1, bestN = 0;
            for (int i = 0; i < 4; i++) { int s = shooed[i] + carried[i]; if (s > bestN) { bestN = s; best = i; } }
            for (int i = 0; i < 4; i++)
                badges[i].Text = (results && i == best ? "지킴이왕!\n" : "") + "퇴치 " + shooed[i] + "\n구출 " + carried[i];
            string status;
            if (!hatchPhase)
            {
                int toHatch = Mathf.Max(0, Mathf.CeilToInt(remaining - HatchAt));
                status = "남은 알 " + eggs.Count + "개" + (play ? " · 부화까지 " + toHatch + "초" : "");
            }
            else status = "바다로 " + saved + "마리 · 해변에 " + (babies.Count + hatchQueue.Count) + "마리";
            foreach (var t in statusTexts)
            {
                t.Visible = play || results;
                t.Text = status;
            }
        }

        protected override void DrawGameSettings()
        {
            GUILayout.Label("거북이 알: " + settings.eggCount + "개 (다음 판부터)");
            settings.eggCount = Mathf.RoundToInt(GUILayout.HorizontalSlider(settings.eggCount, 6, 16));
            GUILayout.Label("남은 시간이 " + Mathf.RoundToInt(HatchAt) + "초가 되면 알이 부화합니다.");
            foreach (var id in new[] { SpeciesId.Crab, SpeciesId.Seagull })
            {
                bool f = IsFlipped(id);
                var def = species.Find(s => s.id == id);
                bool nf = GUILayout.Toggle(f, " " + (def != null ? def.displayName : id.ToString()) + " 앞뒤 반대 (다음 판부터)");
                if (nf != f) SetFlipped(id, nf);
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            ClearSwings();
            foreach (var kv in agents) if (kv.Value.shadow != null) Destroy(kv.Value.shadow.gameObject);
        }
    }
}
