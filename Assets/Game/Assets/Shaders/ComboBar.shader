Shader "MagicBloom/UI/ComboBar"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _EndWidth ("Width of each end", Range(0.05, 0.23)) = 0.105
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
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _EndWidth;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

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
                // The rounded ends of btn_green occupy 106 of its 461 pixels each.
                // Filled Images retain the original UVs as their visible width shrinks.
                const float endUV = 106.0 / 461.0;
                float x = min(i.uv.x, 1.0 - i.uv.x);
                float u = x < _EndWidth
                    ? endUV * x / _EndWidth
                    : lerp(endUV, 0.5, (x - _EndWidth) / (0.5 - _EndWidth));
                float2 uv = float2(i.uv.x < 0.5 ? u : 1.0 - u, i.uv.y);
                return tex2D(_MainTex, uv) * i.color;
            }
            ENDCG
        }
    }
}
