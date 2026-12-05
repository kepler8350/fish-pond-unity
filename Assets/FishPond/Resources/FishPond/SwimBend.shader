// 헤엄 동작이 없는 모델(Tripo 상어 등)을 헤엄치게 하는 셰이더.
// 모델 뿌리(root) 좌표: +X = 머리 쪽, Y = 옆(좌우), Z = 등/배 방향 (_ToRoot/_FromRoot는 C# SwimBend가 넣어 줌).
//  · 몸통: 머리에서 꼬리로 갈수록 크게 휘는 파도 (머리는 살짝, 꼬리는 크게)
//  · 꼬리지느러미: 끝부분이 한 번 더 튕기듯 흔들림
//  · 가슴지느러미: 몸통 폭 바깥 부분이 앞뒤로 천천히 저음
//  · 방향을 틀 때 몸이 활처럼 휨
Shader "FishPond/SwimBend"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _Metallic ("Metallic", Range(0,1)) = 0
        _HalfLen ("Half length (root units)", Float) = 0.5
        _Phase ("Swim phase", Float) = 0
        _Amp ("Tail swing (x length)", Float) = 0.1
        _Turn ("Turn bend", Float) = 0
        _FinW ("Body half width (x length)", Float) = 0.07
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow fullforwardshadows
        #pragma shader_feature_local _NORMALMAP
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        fixed4 _Color;
        half _Glossiness, _Metallic;
        float _HalfLen, _Phase, _Amp, _Turn, _FinW;
        float4x4 _ToRoot, _FromRoot;

        struct Input { float2 uv_MainTex; };

        void vert (inout appdata_full v)
        {
            float3 p0 = mul(_ToRoot, float4(v.vertex.xyz, 1.0)).xyz;
            float3 p = p0;
            float L = max(_HalfLen * 2.0, 1e-4);
            float t = saturate((_HalfLen - p0.x) / L);          // 0 = 머리 끝, 1 = 꼬리 끝

            // 몸통 파도: 꼬리 쪽으로 갈수록 크게
            float env = 0.05 + 0.95 * t * t;
            p.y += _Amp * L * env * sin(_Phase - t * 5.2);
            // 꼬리지느러미 끝: 한 박자 늦게 한 번 더
            float tip = saturate((t - 0.8) / 0.2);
            p.y += _Amp * L * 0.55 * tip * tip * sin(_Phase - 6.0);
            // 돌 때 활처럼 휨 (꼬리가 도는 쪽 안으로)
            p.y += _Turn * L * 0.2 * t * t;

            // 가슴지느러미: 앞쪽 20~55% 구간에서 몸통 폭 바깥 부분만 앞뒤로 저음
            float side = abs(p0.y);
            float finMask = smoothstep(0.15, 0.25, t) * (1.0 - smoothstep(0.45, 0.6, t));
            float outw = max(0.0, side - _FinW * L);
            p.x += finMask * outw * 0.45 * sin(_Phase * 0.5 + 1.2);
            p.z += finMask * outw * 0.25 * sin(_Phase * 0.5);

            v.vertex.xyz = mul(_FromRoot, float4(p, 1.0)).xyz;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            #if _NORMALMAP
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            #endif
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
