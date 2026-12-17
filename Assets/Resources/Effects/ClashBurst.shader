// The flash and the streaks where two boosting players hit each other (ClashRings). The mesh only says which way each quad
// flies: everything is placed here from _Age, so nothing moves on the CPU. Streaks take _ColourA on _Axis's side and _ColourB
// on the other. _Flash 0 leaves the white flash out (Reduce motion). Premultiplied, no depth write; the flash only adds light,
// so it fades to nothing and not to grey.
// Plain HLSL (D3D11, Metal, Vulkan), no depth texture.
Shader "DoA/Clash Burst"
{
    Properties
    {
        _ColourA ("One ghost's colour", Color) = (0.6, 0.25, 0.9, 1)
        _ColourB ("The other's", Color) = (0.1, 0.8, 0.2, 1)
        _Axis ("The way the first one's half faces", Vector) = (0, 0, 1, 0)
        _Radius ("Radius (ClashRing's)", Float) = 6
        _Fade ("Strength (ClashRing's)", Range(0, 1)) = 1
        _Age ("Age (s)", Float) = 0
        _Flash ("Flash (0-1)", Float) = 1
        _Seed ("Seed", Float) = 0
        _DepthBias ("Depth pulled towards the camera (m)", Range(0, 2)) = 0.5
        _Reach ("How far streaks fly (m)", Float) = 15
        _Width ("Streak width (m)", Float) = 0.4
        _FlashSize ("Flash size (m)", Float) = 4.5
        _Glow ("Colour glow", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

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
                float _Reach;
                float _Width;
                float _FlashSize;
                float _Glow;
            CBUFFER_END

            #define STREAK_SECONDS 0.8
            #define FLASH_SECONDS 0.3

            struct Attributes
            {
                float4 positionOS : POSITION; // the way it flies
                float2 uv : TEXCOORD0;        // across and along, -1 to 1
                float2 kind : TEXCOORD1;      // how far it flies, and 1 for the flash
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float flash : TEXCOORD1;
                half4 colour : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 middle = TransformObjectToWorld(float3(0, 0, 0));
                float3 positionWS;
                half4 colour;
                float bias = _DepthBias;

                if (input.kind.y > 0.5)
                {
                    float left = saturate(1.0 - _Age / FLASH_SECONDS);
                    float size = _FlashSize * (0.6 + 0.4 * saturate(_Age / 0.1)) * step(0.001, left * _Flash);
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    positionWS = middle + (right * input.uv.x + up * input.uv.y) * size;
                    bias += _FlashSize; // or the road cuts its lower half off in a straight line
                    colour = half4(1.2, 1.2, 1.2, left * left * _Flash);
                }
                else
                {
                    float left = saturate(1.0 - _Age / STREAK_SECONDS);
                    float gone = 1.0 - left * left * left;
                    // Turned by the seed, so no two clashes throw the same streaks
                    float s = sin(_Seed), c = cos(_Seed);
                    float3 way = float3(input.positionOS.x * c - input.positionOS.z * s, input.positionOS.y, input.positionOS.x * s + input.positionOS.z * c);
                    float3 fly = float3(way.x, way.y * 0.7, way.z);
                    float flown = _Reach * input.kind.x * gone;
                    float along = flown + (input.uv.y * 0.5 + 0.5) * (4.0 * (1.0 - gone) + 0.3);
                    float3 at = middle + fly * along - float3(0, gone * gone * 1.2, 0);
                    float3 across = normalize(cross(fly, GetCameraPositionWS() - at) + float3(0, 1e-5, 0));
                    positionWS = at + across * input.uv.x * _Width * 0.5 * step(0.001, left);
                    colour = half4((dot(way.xz, _Axis.xz) >= 0.0 ? _ColourA.rgb : _ColourB.rgb) * _Glow + 0.2, 1.0 - gone);
                }

                float4 positionCS = TransformWorldToHClip(positionWS);
                // The same point moved towards the camera, kept past the near plane: only its depth is used (BoostRing.shader)
                float3 positionVS = TransformWorldToView(positionWS);
                positionVS.z = min(positionVS.z + bias, -_ProjectionParams.y * 1.05);
                float4 nearerCS = TransformWViewToHClip(positionVS);
                positionCS.z = nearerCS.z / nearerCS.w * positionCS.w;

                output.positionCS = positionCS;
                output.uv = input.uv;
                output.flash = input.kind.y;
                output.colour = colour;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float disc = saturate(1.0 - length(input.uv));
                float streak = saturate((1.0 - input.uv.y * input.uv.y - abs(input.uv.x)) * 3.0); // pointed at both ends
                float alpha = input.colour.a * lerp(streak, smoothstep(0.0, 0.75, disc), input.flash);
                return half4(input.colour.rgb * alpha, alpha * (1.0 - input.flash));
            }
            ENDHLSL
        }
    }
}
