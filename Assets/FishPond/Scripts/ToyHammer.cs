using UnityEngine;

namespace FishPond
{
    /// <summary>
    /// 뿅망치 한 번 내려치기 연출 (위에서 내려다본 모습).
    /// 손잡이 끝(플레이어 쪽)을 축으로 위에서 휙 내려와(크게→원래 크기) 콩 찍고, 납작해졌다 돌아온 뒤 들어 올리며 사라짐.
    /// 망치 머리 가운데가 누른 자리에 옵니다.
    /// </summary>
    public class ToyHammer
    {
        public const float DownTime = 0.09f, RestTime = 0.2f, LiftTime = 0.25f;

        readonly GameObject go;
        readonly Transform swing, head;
        readonly SpriteRenderer[] parts;
        readonly float[] baseAlpha;
        readonly SpriteRenderer shadow;
        readonly Vector2 at;
        readonly float size, handleDeg;
        float t;
        bool hit;

        public bool Done { get { return t >= DownTime + RestTime + LiftTime; } }
        /// <summary>이번 프레임에 망치가 바닥에 닿았으면 true (한 번만)</summary>
        public bool JustHit { get; private set; }
        public Vector2 At { get { return at; } }

        /// <param name="toPlayer">망치 머리에서 손잡이 쪽(플레이어 쪽) 방향</param>
        public ToyHammer(Transform parent, Vector2 at, Vector2 toPlayer, float size)
        {
            this.at = at;
            this.size = size;
            if (toPlayer.sqrMagnitude < 1e-6f) toPlayer = Vector2.down;
            toPlayer.Normalize();
            handleDeg = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;

            go = new GameObject("ToyHammer");
            go.transform.SetParent(parent, false);
            // 그림자는 땅에 그대로
            shadow = Sprite(go.transform, "shadow", Art.SoftCircle, new Color(0f, 0.02f, 0.05f, 0f), 58, at, new Vector2(size * 1.9f, size * 1.2f), handleDeg + 90f);

            // 손잡이 끝을 축으로 도는 틀: 축 = 머리에서 플레이어 쪽으로 2.2배
            var grip = at + toPlayer * size * 2.2f;
            swing = new GameObject("swing").transform;
            swing.SetParent(go.transform, false);
            swing.localPosition = new Vector3(grip.x, grip.y, -3.2f);
            swing.localRotation = Quaternion.Euler(0f, 0f, handleDeg);   // 로컬 +X = 플레이어 쪽, 머리는 -X 쪽

            var red = new Color(0.95f, 0.22f, 0.3f);
            var yellow = new Color(1f, 0.84f, 0.22f);
            var blue = new Color(0.25f, 0.55f, 1f);
            // 손잡이 (머리에서 손잡이 끝까지) + 손잡이 끝 파란 손잡이
            var handle = Sprite(swing, "handle", Art.Square, yellow, 61, new Vector2(-size * 1.05f, 0f), new Vector2(size * 2.1f, size * 0.26f), 0f);
            var grip2 = Sprite(swing, "grip", Art.Circle, blue, 62, new Vector2(-size * 0.12f, 0f), new Vector2(size * 0.45f, size * 0.36f), 0f);
            // 머리: 몸통 빨강, 양 끝 노란 뚜껑, 주름 3줄
            head = new GameObject("head").transform;
            head.SetParent(swing, false);
            head.localPosition = new Vector3(-size * 2.2f, 0f, 0f);
            var body = Sprite(head, "body", Art.Square, red, 63, Vector2.zero, new Vector2(size * 0.95f, size * 1.5f), 0f);
            var capA = Sprite(head, "capA", Art.Circle, yellow, 64, new Vector2(0f, size * 0.78f), new Vector2(size * 1.0f, size * 0.42f), 0f);
            var capB = Sprite(head, "capB", Art.Circle, yellow, 64, new Vector2(0f, -size * 0.78f), new Vector2(size * 1.0f, size * 0.42f), 0f);
            var lineA = Sprite(head, "lineA", Art.Square, new Color(1f, 0.55f, 0.6f), 65, new Vector2(0f, size * 0.35f), new Vector2(size * 0.95f, size * 0.07f), 0f);
            var lineB = Sprite(head, "lineB", Art.Square, new Color(1f, 0.55f, 0.6f), 65, Vector2.zero, new Vector2(size * 0.95f, size * 0.07f), 0f);
            var lineC = Sprite(head, "lineC", Art.Square, new Color(1f, 0.55f, 0.6f), 65, new Vector2(0f, -size * 0.35f), new Vector2(size * 0.95f, size * 0.07f), 0f);
            var shine = Sprite(head, "shine", Art.SoftCircle, new Color(1f, 1f, 1f, 0.45f), 66, new Vector2(size * 0.18f, size * 0.25f), new Vector2(size * 0.35f, size * 0.7f), 0f);
            parts = new[] { handle, grip2, body, capA, capB, lineA, lineB, lineC, shine };
            baseAlpha = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++) baseAlpha[i] = parts[i].color.a;
            Apply();
        }

        static SpriteRenderer Sprite(Transform parent, string name, Sprite sp, Color c, int order, Vector2 pos, Vector2 scale, float rot)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            g.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
            g.transform.localScale = new Vector3(scale.x, scale.y, 1f);
            var sr = g.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = c;
            sr.sortingOrder = order;
            return sr;
        }

        public void Update(float dt)
        {
            JustHit = false;
            t += dt;
            if (!hit && t >= DownTime) { hit = true; JustHit = true; }
            Apply();
        }

        void Apply()
        {
            float swingDeg, lift, alpha = 1f, squash = 0f;
            if (t < DownTime)
            {
                float k = t / DownTime;
                k = k * k;                                     // 점점 빨라지며 내려옴
                swingDeg = Mathf.Lerp(-55f, 0f, k);
                lift = Mathf.Lerp(0.4f, 0f, k);
            }
            else if (t < DownTime + RestTime)
            {
                float k = (t - DownTime) / RestTime;
                swingDeg = 0f;
                lift = 0f;
                squash = Mathf.Sin(Mathf.Min(1f, k * 2.2f) * Mathf.PI) * (1f - k);   // 콩! 하고 납작
            }
            else
            {
                float k = Mathf.Clamp01((t - DownTime - RestTime) / LiftTime);
                swingDeg = Mathf.Lerp(0f, -35f, k);
                lift = Mathf.Lerp(0f, 0.3f, k);
                alpha = 1f - k;
            }
            // 위로 들수록 크게 보이고(가까움), 손잡이 끝을 축으로 돌아감
            swing.localRotation = Quaternion.Euler(0f, 0f, handleDeg + swingDeg);
            swing.localScale = Vector3.one * (1f + lift);
            head.localScale = new Vector3(1f + squash * 0.25f, 1f + squash * 0.18f, 1f);
            for (int i = 0; i < parts.Length; i++)
            {
                var c = parts[i].color;
                c.a = baseAlpha[i] * alpha;
                parts[i].color = c;
            }
            // 그림자: 내려올수록 진해지고 작아짐
            float sh = Mathf.Clamp01(1f - lift * 2.2f) * alpha;
            shadow.color = new Color(0f, 0.02f, 0.05f, 0.45f * sh);
            shadow.transform.localScale = new Vector3(size * 1.9f * (1f + lift), size * 1.2f * (1f + lift), 1f);
        }

        public void Destroy() { Object.Destroy(go); }
    }
}
