Shader "Magic Bloom/Tube Liquid"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        _WaveHeight ("Impact ripple", Range(0,0.1)) = 0.022
        _Softness ("Layer softness", Range(0,0.08)) = 0.016
        _Gloss ("Water gloss", Range(0,1)) = 0.78
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex SpriteVert
            #pragma fragment frag
            #include "UnitySprites.cginc"

            float4 _Tank; // width, height, world up in the tube's local axes
            float4 _Layers[16]; // linear RGB and projected height, bottom to top
            float _LayerCount;
            float _Impact, _Outflow, _WaveHeight, _Softness, _Gloss, _Slosh;

            float highlight(float distance, float width)
            {
                float u = distance / width;
                return exp2(-u*u);
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 p = (i.texcoord - 0.5) * _Tank.xy;
                float2 up = _Tank.zw;
                float x = dot(p, float2(up.y, -up.x));
                float h = dot(p, up);
                float u = 2.0 * i.texcoord.x - 1.0;
                float side = abs(u);
                float aa = max(fwidth(h) * 0.65, 0.003);

                // Project the circular surface as a shallow ellipse that flattens on tilt.
                float upright = up.y*up.y;
                float center = saturate(1.0 - u*u);
                float halfFace = 0.112 * upright * sqrt(center);
                float meniscus = 0.024 * pow(side, 8.0) * upright;
                float ripple = _Impact * _WaveHeight * (sin(10.0*abs(x) - 15.0*_Time.y)
                             * saturate(1.0 - x*x) - 1.6*highlight(x, 0.17));
                // Zero mean across the tube. Fade out before tilting into a pour.
                float liftProfile = 1.5*u*u - 0.5 + 0.22*u*center;
                ripple += _Slosh * liftProfile * smoothstep(0.94, 1.0, up.y);
                int count = max(1, (int)_LayerCount);
                float neck = _Outflow * smoothstep(0.94, 1.0, i.texcoord.y);
                float depth = _Layers[count - 1].w - h + meniscus + ripple + 0.04*neck;
                float back = depth + halfFace;
                float front = depth - halfFace;
                float alpha = smoothstep(-aa, aa, back);
                clip(alpha - 0.001);

                // Keep all internal boundaries level in world space, including at the lip.
                half3 c = _Layers[0].rgb;
                float edge = max(aa, _Softness);
                for (int k = 1; k < count; k++)
                {
                    float d = h - _Layers[k - 1].w;
                    c = lerp(c, _Layers[k].rgb, smoothstep(-edge, edge, d));
                }

                // Modulate the transmitted colour across the curved body of the tube.
                float body = 0.45 + 0.53*center + 0.19*highlight(u - 0.38, 0.42);
                c *= body * (0.79 + 0.21*exp2(-1.7*max(depth, 0.0)));

                // A tinted reflection between the rims, with short glints towards the light.
                float along = 2.0*x / dot(abs(up.yx), _Tank.xy);
                float key = highlight(along + 0.44, 0.19);
                float fill = highlight(along - 0.65, 0.12);
                float face = upright * (1.0 - smoothstep(-aa, aa, front));
                float across = saturate(back / max(2.0*halfFace, aa));
                c *= 1.0 - face * lerp(0.38, 0.04, across);
                float rearRim = highlight(back - 0.012, aa + 0.009);
                float nearRim = highlight(front + 0.008, aa + 0.013);
                float surface = face * (0.036 + 0.12*across + 0.10*key)
                              + rearRim * (0.07 + 0.26*fill)
                              + nearRim * (0.09 + 0.87*key + 0.21*fill);

                // Refract the side reflection around the rounded bottom of the glass.
                float bowl = saturate(1.0 - i.texcoord.y*_Tank.y / (0.64*_Tank.x));
                float radiusSq = u*u + bowl*bowl;
                float streak = highlight(u - 0.75, 0.038) * (0.055 + 0.48*exp2(-2.4*depth));
                float bounce = highlight(radiusSq - 0.82, 0.078) * (0.055 + 0.27*bowl);
                float specular = saturate(_Gloss * (surface + streak*(1.0 - bowl) + bounce));
                c = lerp(c, half3(0.91, 0.98, 1.0), specular);
                alpha *= (0.94 + 0.06*specular) * i.color.a;
                return half4(c * alpha, alpha);
            }
            ENDCG
        }
    }
}
