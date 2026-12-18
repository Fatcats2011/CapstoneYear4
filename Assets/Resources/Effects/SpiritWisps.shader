// The wisps round a boosting ghost (SpiritWisps). The mesh only numbers the parts: a strip for each wisp's ribbon, and a
// square that faces the camera for its light. The ribbons wind round _Path, the way the scooter came, so they bend with it
// round a corner. It's all really round the ghost: half of it passes behind. Far away it grows (_FarSize times at 60 m), or
// nobody could read it there, its ribbons most. _Strength is how far open it is, _Clock its own time.
// Premultiplied, no depth write. Plain HLSL (D3D11, Metal, Vulkan), no depth texture.
Shader "DoA/Spirit Wisps"
{
    Properties
    {
        _Colour ("The ghost's colour", Color) = (0.1, 0.8, 0.2, 1)
        _Strength ("How open (0-1)", Float) = 1
        _Clock ("Time (s)", Float) = 0
        _Middle ("Height of its middle (m)", Float) = 1.25
        _Wide ("From its middle to a side (m)", Float) = 1.35
        _Tall ("From its middle to the top (m)", Float) = 1.15
        _Opens ("Wider at the end (m)", Float) = 0.35
        _Ahead ("Lights ahead of the middle (m)", Float) = 0.5
        _Spin ("Turning (radians a second)", Float) = 15
        _Twist ("Twist along the ribbon (radians a metre)", Float) = 1.05
        _Thick ("Half a ribbon's width (m)", Float) = 0.2
        _Light ("A light's size (m)", Float) = 0.5
        _FarSize ("Size from 60 m", Float) = 1.6
        _Glow ("Colour glow", Float) = 1.2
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
                half4 _Colour;
                float _Strength;
                float _Clock;
                float _Middle;
                float _Wide;
                float _Tall;
                float _Opens;
                float _Ahead;
                float _Spin;
                float _Twist;
                float _Thick;
                float _Light;
                float _FarSize;
                float _Glow;
            CBUFFER_END

            #define KNOTS 8 // SpiritWisps.cs's, too
            float4 _Path[KNOTS];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;   // across (-1 to 1), and along (0-1; the square: up, -1 to 1)
                float2 kind : TEXCOORD1; // which wisp, and 1 for the square
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float square : TEXCOORD1;
            };

            float3 knot(int i) { return _Path[clamp(i, 0, KNOTS - 1)].xyz; }

            // A smooth curve through the knots
            float3 onPath(float along)
            {
                float s = along * (KNOTS - 1);
                int i = min((int)s, KNOTS - 2);
                float t = s - i;
                float3 a = knot(i), b = knot(i + 1);
                float3 p = i > 0 ? knot(i - 1) : 2.0 * a - b;
                float3 q = i < KNOTS - 2 ? knot(i + 2) : 2.0 * b - a;
                return 0.5 * (2.0 * a + (b - p) * t + (2.0 * p - 5.0 * a + 4.0 * b - q) * t * t + (3.0 * a - p - 3.0 * b + q) * t * t * t);
            }

            // Where a wisp's ribbon is, so far along it
            float3 onRibbon(float along, float wisp, float size)
            {
                float3 back = normalize(onPath(min(1.0, along + 0.04)) - onPath(max(0.0, along - 0.04)) + float3(0, 0, 1e-5));
                float3 side = normalize(cross(float3(0, 1, 0), back) + float3(1e-5, 0, 0));
                float3 up = cross(back, side);
                float turn = _Clock * _Spin + wisp * 2.0944 - along * (KNOTS - 1) * _Twist;
                float2 away = float2(cos(turn) * (_Wide + _Opens * along), sin(turn) * _Tall) * size * _Strength;
                return onPath(along) + float3(0, _Middle * size, 0) - back * _Ahead + side * away.x + up * away.y;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 eye = GetCameraPositionWS();
                float size = lerp(1.0, _FarSize, saturate((distance(eye, _Path[0].xyz) - 25.0) / 35.0));
                float shown = saturate(_Strength);
                float3 positionWS;

                if (input.kind.y > 0.5)
                {
                    float3 middle = onRibbon(0.0, input.kind.x, size);
                    float3 right = normalize(cross(float3(0, 1, 0), middle - eye) + float3(1e-5, 0, 0));
                    float3 up = normalize(cross(middle - eye, right));
                    positionWS = middle + (right * input.uv.x + up * input.uv.y) * _Light * size * lerp(1.0, size, 0.5) * shown;
                }
                else
                {
                    float along = input.uv.y;
                    float3 at = onRibbon(along, input.kind.x, size);
                    float3 way = along < 0.98 ? onRibbon(along + 0.015, input.kind.x, size) - at : at - onRibbon(along - 0.015, input.kind.x, size);
                    float3 across = normalize(cross(way, eye - at) + float3(0, 1e-6, 0));
                    // A point at the far end, and nothing yet where the path hasn't unrolled behind a boost that just began
                    float unrolled = length(onPath(min(1.0, along + 0.04)) - onPath(max(0.0, along - 0.04))) / (0.08 * (KNOTS - 1));
                    shown *= smoothstep(0.4, 0.9, along < 0.04 || along > 0.96 ? unrolled * 2.0 : unrolled);
                    positionWS = at + across * input.uv.x * _Thick * size * size * shown * pow(saturate(1.0 - along), 0.7);
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.square = input.kind.y;
                return output;
            }

            float tone(float value, float edge)
            {
                float aa = max(fwidth(value), 1e-4);
                return smoothstep(edge - aa, edge + aa, value);
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 dark = _Colour.rgb * _Glow;
                half3 light = lerp(_Colour.rgb, half3(1, 1, 1), 0.4) * _Glow;

                if (input.square < 0.5)
                {
                    // A light middle that runs out towards the end
                    float middle = 1.0 - abs(input.uv.x);
                    half3 rgb = lerp(dark, light, tone(middle, 0.52 + 0.6 * input.uv.y));
                    float alpha = 1.0 - smoothstep(0.7, 1.0, input.uv.y);
                    return half4(rgb * alpha, alpha);
                }

                float inner = 1.0 - length(input.uv);
                half3 rgb = lerp(dark, light, tone(inner, 0.5));
                rgb = lerp(rgb, half3(1.25, 1.25, 1.25), tone(inner, 0.7));
                float shown = tone(inner, 0.4);
                float halo = saturate(inner / 0.4);
                halo *= halo * 0.55;
                return half4(lerp(dark * halo, rgb, shown), max(shown, halo * 0.5));
            }
            ENDHLSL
        }
    }
}
