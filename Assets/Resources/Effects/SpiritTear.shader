// The tear a ghost leaves in a wall it boosts through (SpiritTears): blobs of the spirit world with a bright edge, the same
// shape as the boosting player's own change of view. Drawn on a flat sheet in front of the wall, unlit and see-through.
// _Open grows the blobs from nothing (0) to full (1) and back, _Age makes them crawl, _Seed makes each tear its own.
// Premultiplied (Blend One OneMinusSrcAlpha): the edge is an HDR glow for the bloom, with a faint glow around it.
// No depth write and a normal depth test, but its depth is pulled _DepthBias metres towards the camera (not its place on
// screen): windows, pipes and lamps on the wall can't poke through it, while a ghost or a cart in front still hides it.
// Nothing is drawn below _GroundY, which that pull would otherwise show through the road.
// Plain HLSL, nothing platform-specific (D3D11, Metal, Vulkan), and no depth texture needed.
Shader "DoA/Spirit Tear"
{
    Properties
    {
        _Inner ("Middle colour", Color) = (0.6, 0.25, 0.9, 1)
        _Deep ("Outer colour", Color) = (0.1, 0.04, 0.2, 1)
        _Edge ("Edge colour", Color) = (0.85, 0.7, 1, 1)
        _Open ("Open (0-1)", Range(0, 1)) = 1
        _Age ("Age (s)", Float) = 0
        _Seed ("Seed", Float) = 0
        _GroundY ("Ground's height (m)", Float) = -10000
        _DepthBias ("Depth pulled towards the camera (m)", Range(0, 2)) = 1
        _EdgeGlow ("Edge glow", Float) = 2.2
        _InnerGlow ("Middle glow", Float) = 2
        _Halo ("Glow around it", Range(0, 1)) = 0.25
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
                half4 _Inner;
                half4 _Deep;
                half4 _Edge;
                float _Open;
                float _Age;
                float _Seed;
                float _GroundY;
                float _DepthBias;
                float _EdgeGlow;
                float _InnerGlow;
                float _Halo;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float height : TEXCOORD1;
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
                output.uv = input.uv;
                output.height = positionWS.y;
                return output;
            }

            float Hash(float2 cell)
            {
                float3 p = frac(float3(cell.xyx) * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float2 at)
            {
                float2 cell = floor(at);
                float2 f = frac(at);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + float2(1, 1)), f.x), f.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                clip(input.height - _GroundY);

                float2 p = input.uv * 2.0 - 1.0;
                float d = length(p);
                float2 at = p * 5.0 + 40.0 + _Seed * 7.31;

                // Above 0 is torn open: a disc that grows, its rim pushed in and out by the noise. Nothing reaches the sheet's edge
                float tear = _Open * 1.02 - d * 1.05 - 0.06
                    + (Noise(at + float2(0, _Age * 1.6)) - 0.5) * 0.62
                    + (Noise(at * 2.1 - float2(0, _Age * 2.0)) - 0.5) * 0.16;
                tear -= smoothstep(0.62, 1.0, d) * 0.5;

                float aa = max(fwidth(tear), 1e-4);
                float open = smoothstep(0.0, 1.0, saturate(_Open * 20.0));
                float alpha = smoothstep(-aa, aa, tear) * open;
                float body = smoothstep(0.11 - aa, 0.11 + aa, tear);

                half3 inside = lerp(_Inner.rgb * _InnerGlow, _Deep.rgb, smoothstep(0.05, 0.75, d + (Noise(at * 0.8 + float2(_Age * 1.2, 0)) - 0.5) * 0.35));
                half3 rgb = lerp(_Edge.rgb * _EdgeGlow, inside, body) * alpha;
                rgb += _Inner.rgb * _Halo * _Open * pow(saturate(1.0 - d), 1.5) * (1.0 - alpha);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
