// The ghost fountain's water, all three kinds of it: the see-through pool with the canals' slow ripples, the streams
// running from the spouts, and the foam where water meets stone. Unlit like the canals' water, fogged like the town.
// The mesh says where each point is: a pool point's place is its position; a stream's uv is (round it, down it);
// foam's is (how far out or along, across its line). Plain HLSL (D3D11, Metal, Vulkan), no depth texture.
Shader "DoA/Fountain Water"
{
    Properties
    {
        [Enum(Pool, 0, Stream, 1, Foam, 2)] _Kind ("What it is", Float) = 0
        _BaseColor ("Water", Color) = (0.176, 0.396, 0.318, 0.8)
        _Bright ("Ripples, streaks", Color) = (0.24, 0.54, 0.40, 1)
        _Speed ("Speed", Float) = 1
        _Scale ("Ripples across the pool", Float) = 12
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _Bright;
                float _Kind, _Speed, _Scale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 place : TEXCOORD0; // uv, then the pool's own flat position in model units
                float fog : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                VertexPositionInputs at = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = at.positionCS;
                output.place = float4(input.uv, input.positionOS.xy * 100.0);
                output.fog = ComputeFogFactor(at.positionCS.z);
                return output;
            }

            float2 hash2(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            // Distance to the nearest of a grid of points, each circling in its own cell
            float cells(float2 p, float turn)
            {
                float2 cell = floor(p), at = frac(p);
                float nearest = 8.0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 to = float2(x, y);
                        float2 point_ = 0.5 + 0.5 * sin(turn + 6.2831 * hash2(cell + to));
                        float2 way = to + point_ - at;
                        nearest = min(nearest, dot(way, way));
                    }
                return sqrt(nearest);
            }

            // Smooth noise that meets itself after `round` cells across
            float ribbons(float2 p, float round_)
            {
                float2 cell = floor(p), at = frac(p);
                at = at * at * (3.0 - 2.0 * at);
                float2 next = float2(fmod(cell.x + 1.0, round_), cell.y + 1.0);
                cell.x = fmod(cell.x, round_);
                float a = hash2(cell).x, b = hash2(float2(next.x, cell.y)).x;
                float c = hash2(float2(cell.x, next.y)).x, d = hash2(next).x;
                return lerp(lerp(a, b, at.x), lerp(c, d, at.x), at.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float t = fmod(_Time.y * _Speed, 1000.0);
                half4 colour = _BaseColor;
                if (_Kind < 0.5) // the pool
                {
                    float ripple = pow(saturate(cells(input.place.zw * _Scale * 0.5, t)), 1.72);
                    colour.rgb = lerp(colour.rgb, _Bright.rgb, ripple);
                }
                else if (_Kind < 1.5) // a stream: long streaks running down it
                {
                    float streak = ribbons(float2(input.place.x * 7.0, input.place.y * 2.2 - t), 7.0);
                    float soft = max(fwidth(streak), 0.02);
                    colour = lerp(colour, _Bright, smoothstep(0.52 - soft, 0.52 + soft, streak));
                }
                else // foam: swells run outwards through the rings, and along the lines
                {
                    colour.a *= 0.68 + 0.32 * sin(t - input.place.x * 5.0);
                    colour.a *= 1.0 - 0.45 * input.place.y;
                }
                colour.rgb = MixFog(colour.rgb, input.fog);
                return colour;
            }
            ENDHLSL
        }
    }
}
