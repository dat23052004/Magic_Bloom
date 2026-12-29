Shader "Magic Bloom/Pour Stream"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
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

            float4 _Jet;  // horizontal offset, fall distance, drop to rim, radius
            float4 _Ends; // time since start and stop in units of flight time, impact strength

            half4 frag(v2f i) : SV_Target
            {
                float radius = _Jet.w;
                float y = (1.0-i.texcoord.y) * (_Jet.y + 4.0*radius) - 2.0*radius;
                float x = (i.texcoord.x-0.5) * (abs(_Jet.x) + 6.0*radius) + 0.5*_Jet.x;
                float2 ends = saturate(_Ends.xy);
                ends = ends * ends * _Jet.y;
                float d = clamp(y, ends.y, ends.x);

                // Bend out from the lip, then fall vertically inside the receiving tube.
                float bend = saturate(1.0 - d / _Jet.z);
                float phase = d * 5.0 - _Time.y * 23.0;
                float center = _Jet.x * bend*bend*bend + radius*0.035*sin(phase)*saturate(d);
                // Propagate the thinning tail down the jet with the same acceleration as the head.
                float travel = sqrt(d / _Jet.y);
                float flow = smoothstep(-0.16, 0.35, _Ends.x - travel)
                           * smoothstep(0.0, 0.88, travel - _Ends.y);
                float spread = _Ends.z * exp2(-8.0*abs(_Jet.y - 0.7*radius - d));
                float width = radius * (0.67 + 0.33*exp2(-d) + 0.055*sin(phase) + 1.48*spread);
                width *= lerp(0.14, 1.0, flow);
                float2 delta = float2(x-center, y-d);
                float distanceToEdge = length(delta) - width;
                float aa = max(fwidth(distanceToEdge)*0.7, 0.006);
                float alpha = 1.0 - smoothstep(-aa, aa, distanceToEdge);

                float u = delta.x / width;
                float shine = exp2(-24.0*(u+0.34)*(u+0.34)) * (0.52 + 0.12*sin(phase));
                float rim = smoothstep(0.54, 1.0, abs(u));
                half3 transmitted = i.color.rgb * (1.0 - 0.39*saturate(u*u));
                half3 c = lerp(transmitted, half3(0.94, 0.99, 1.0), shine + rim*0.25 + spread*0.13);
                alpha *= i.color.a * (0.97 - 0.16*rim);
                alpha *= 1.0 - smoothstep(_Jet.y - radius, _Jet.y + radius, y);
                return half4(c * alpha, alpha);
            }
            ENDCG
        }
    }
}
