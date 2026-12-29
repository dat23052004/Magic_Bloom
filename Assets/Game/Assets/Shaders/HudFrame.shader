Shader "MagicBloom/UI/HudFrame"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Radius ("Corner radius / height", Range(0, 0.4)) = 0.13
        _Stroke ("Border / height", Range(0.01, 0.1)) = 0.044
        _GoldTop ("Top rim", Color) = (1, 0.9, 0.54, 1)
        _GoldBottom ("Bottom rim", Color) = (0.88, 0.46, 0.08, 1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            float _Radius, _Stroke;
            half4 _GoldTop, _GoldBottom;

            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                // A plain Image spans UV 0..1. Measure both axes in units of its height.
                float2 pixel = fwidth(i.uv);
                float aspect = pixel.y / max(pixel.x, 1e-6);
                float2 halfSize = 0.5 * float2(aspect, 1.0);
                float2 p = (i.uv - 0.5) * 2.0 * halfSize;
                float2 q = abs(p) - halfSize + (0.035 + _Radius);
                float distanceToEdge = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - _Radius;
                float aa = max(0.0001, 0.65 * fwidth(distanceToEdge));

                half y = i.uv.y;
                half3 rim = lerp(_GoldBottom.rgb, _GoldTop.rgb, y);
                half3 face = i.color.rgb * lerp(0.45, 1.1, y);
                face += half3(0.025, 0.04, 0.07) * smoothstep(0.52, 0.9, y);
                float inset = -distanceToEdge - _Stroke;
                face *= lerp(0.46, 1.0, smoothstep(0.0, 0.07, inset));
                half3 rgb = lerp(rim, face, smoothstep(-aa, aa, inset));
                half alpha = 1.0 - smoothstep(-aa, aa, distanceToEdge);
                return half4(rgb, i.color.a * alpha);
            }
            ENDCG
        }
    }
}
