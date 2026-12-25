// 未来都市の夜明け前の空：縦のグラデーション＋星＋地平線の光。
Shader "PacketAdventure/Sky"
{
    Properties
    {
        _Top ("Top", Color) = (0.03,0.04,0.12,1)
        _Mid ("Mid", Color) = (0.16,0.14,0.38,1)
        _Horizon ("Horizon", Color) = (0.75,0.42,0.62,1)
        _Ground ("Ground", Color) = (0.03,0.05,0.12,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Top, _Mid, _Horizon, _Ground;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (float4 v : POSITION) { v2f o; o.pos = UnityObjectToClipPos(v); o.dir = v.xyz; return o; }
            float hash (float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            half4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float3 c = lerp(_Horizon.rgb, _Mid.rgb, smoothstep(0.0, 0.28, h));
                c = lerp(c, _Top.rgb, smoothstep(0.22, 0.8, h));
                c = lerp(c, _Ground.rgb, smoothstep(0.02, -0.18, h));
                float3 cell = floor(d * 140.0);
                float3 f = frac(d * 140.0) - 0.5;
                float s = step(0.9965, hash(cell)) * saturate(1.0 - dot(f, f) * 9.0) * smoothstep(0.08, 0.4, h);
                c += s * 1.3;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
