using System.Collections.Generic;
using UnityEngine;

namespace FishPond
{
    /// <summary>
    /// 헤엄 동작이 없는 모델에 셰이더(FishPond/SwimBend)로 몸통 파도·꼬리·가슴지느러미 움직임을 넣습니다.
    /// root = ModelFit.Spawn에 넘긴 부모(로컬 +X가 머리, -Z가 등).
    /// </summary>
    public class SwimBend
    {
        static Shader shader;
        static readonly Dictionary<Material, Material> converted = new Dictionary<Material, Material>();

        readonly Renderer[] renderers;
        readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        float phase;
        float turn;

        SwimBend(Renderer[] rs) { renderers = rs; phase = Random.value * 10f; }

        /// <summary>모델의 모든 렌더러를 헤엄 셰이더로 바꿈. 셰이더가 없으면 null.</summary>
        public static SwimBend Apply(Transform root, Renderer[] rs, float halfLen)
        {
            if (shader == null) shader = Shader.Find("FishPond/SwimBend");
            if (shader == null || !shader.isSupported) return null;
            var list = new List<Renderer>();
            foreach (var r in rs)
            {
                if (r == null || r is ParticleSystemRenderer || r is SpriteRenderer) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = Convert(mats[i]);
                r.sharedMaterials = mats;
                var toRoot = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetMatrix("_ToRoot", toRoot);
                block.SetMatrix("_FromRoot", toRoot.inverse);
                block.SetFloat("_HalfLen", halfLen);
                r.SetPropertyBlock(block);
                list.Add(r);
            }
            return list.Count > 0 ? new SwimBend(list.ToArray()) : null;
        }

        static Material Convert(Material src)
        {
            Material m;
            if (src != null && converted.TryGetValue(src, out m) && m != null) return m;
            m = new Material(shader) { name = (src != null ? src.name : "Swim") + " (Swim)" };
            if (src != null)
            {
                foreach (var prop in new[] { "_MainTex", "_BaseMap", "_BaseColorMap", "_Albedo" })
                    if (src.HasProperty(prop) && src.GetTexture(prop) != null)
                    {
                        m.SetTexture("_MainTex", src.GetTexture(prop));
                        m.SetTextureScale("_MainTex", src.GetTextureScale(prop));
                        m.SetTextureOffset("_MainTex", src.GetTextureOffset(prop));
                        break;
                    }
                foreach (var prop in new[] { "_Color", "_BaseColor" })
                    if (src.HasProperty(prop)) { m.SetColor("_Color", src.GetColor(prop)); break; }
                if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
                {
                    m.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
                    m.EnableKeyword("_NORMALMAP");
                }
                if (src.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", src.GetFloat("_Glossiness"));
                if (src.HasProperty("_Metallic")) m.SetFloat("_Metallic", src.GetFloat("_Metallic"));
                converted[src] = m;
            }
            return m;
        }

        /// <summary>매 프레임. speed01 = 0(천천히)~1(전속력), turnRate = 초당 도는 각(라디안, +는 왼쪽)</summary>
        public void Update(float dt, float speed01, float turnRate)
        {
            speed01 = Mathf.Clamp01(speed01);
            phase += dt * Mathf.Lerp(4.5f, 11f, speed01);           // 빨리 헤엄칠수록 꼬리를 빨리 침
            turn = Mathf.Lerp(turn, Mathf.Clamp(turnRate * 0.45f, -1f, 1f), 1f - Mathf.Exp(-dt * 4f));
            float amp = Mathf.Lerp(0.07f, 0.12f, speed01);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat("_Phase", phase);
                mpb.SetFloat("_Turn", turn);
                mpb.SetFloat("_Amp", amp);
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
