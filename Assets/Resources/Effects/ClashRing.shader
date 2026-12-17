// The shockwave where two boosting players hit each other (ClashRings), on a sheet that follows the ground around the spot
// (ClashGround). _Radius is how far out the front is, _Fade how strong it is. The half on _Axis's side is _ColourA, the other
// _ColourB. A thin white front, a solid band behind it and a trail that thins out, and a fainter ring further in.
// uv.x is 0 where the sheet can't be (past a dock's edge, a wall), and nothing is drawn there.
// Premultiplied, no depth write. Its depth is pulled _DepthBias metres towards the camera, past cobbles and the sheet's own
// coarse corners: low, so scooters and crates still stand in front of it. Plain HLSL (D3D11, Metal, Vulkan), no depth texture.
Shader "DoA/Clash Ring"
{
    Properties
    {
        _ColourA ("One ghost's colour", Color) = (0.6, 0.25, 0.9, 1)
        _ColourB ("The other's", Color) = (0.1, 0.8, 0.2, 1)
        _Axis ("The way the first one's half faces", Vector) = (0, 0, 1, 0)
        _Radius ("Radius (m)", Float) = 6
        _Fade ("Strength (0-1)", Range(0, 1)) = 1
        _Age ("Age (s)", Float) = 0
        _Flash ("Flash (ClashBurst's)", Float) = 1
        _Seed ("Seed", Float) = 0
        _DepthBias ("Depth pulled towards the camera (m)", Range(0, 2)) = 0.25
        _Glow ("Colour glow", Float) = 1.7
        _EdgeGlow ("White edge glow", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Blend One OneMinusSrcAlpha, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ColourA;
                half4 _ColourB;
                float4 _Axis;
                float _Radius;
                float _Fade;
                float _Age;
                float _Flash;
                float _Seed;
                float _DepthBias;
                float _Glow;
                float _EdgeGlow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 at : TEXCOORD0; // xy: metres from the middle, z: open
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float4 positionCS = TransformWorldToHClip(positionWS);

                // The same point moved towards the camera, kept past the near plane: only its depth is used (BoostRing.shader)
                float3 positionVS = TransformWorldToView(positionWS);
                positionVS.z = min(positionVS.z + _DepthBias, -_ProjectionParams.y * 1.05);
                float4 nearerCS = TransformWViewToHClip(positionVS);
                positionCS.z = nearerCS.z / nearerCS.w * positionCS.w;

                output.positionCS = positionCS;
                output.at = float3(input.positionOS.xz, input.uv.x);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.at.xy;
                float r = length(p);
                float turn = atan2(p.y, p.x);

                // A wobbly front: whole waves around, so there's no seam
                float wobble = sin(turn * 9.0 + _Seed * 5.0) * 0.4 + sin(turn * 17.0 - _Seed * 9.0) * 0.35 + sin(turn * 31.0 + _Seed * 3.0) * 0.25;
                float behind = _Radius * (1.0 + wobble * 0.025) - r; // metres behind the front
                float aa = max(fwidth(r), 1e-4);

                float on = smoothstep(-aa, aa, behind);
                float edge = on * (1.0 - smoothstep(0.45 - aa, 0.45 + aa, behind));
                float band = 1.0 - smoothstep(2.2 - aa, 2.2 + aa, behind);
                float trail = 0.7 * pow(saturate(1.0 - behind / 8.0), 1.3);
                float inner = 0.75 * (1.0 - smoothstep(0.35, 0.35 + aa * 2.0, abs(r - _Radius * 0.55)));
                float alpha = max(on * max(band * 0.95, trail), inner);

                float side = smoothstep(-0.08, 0.08, dot(p, _Axis.xz));
                // A little white in it: a blue or purple ghost's is lost on the purple a boosting player sees everything in
                half3 rgb = lerp(lerp(_ColourB.rgb, _ColourA.rgb, side), half3(1, 1, 1), 0.08 + 0.07 * band * on) * _Glow;
                rgb = lerp(rgb, half3(1, 1, 1) * _EdgeGlow, edge);

                alpha *= _Fade * smoothstep(0.35, 0.65, input.at.z);
                return half4(rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
