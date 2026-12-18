// The light of a pickup, and the hearts and smoke of a drop-off (Handovers). The mesh only numbers its parts; this places
// and shapes each from _Age: the trail of the flying package (Handovers.Arc, the same here), the beam shooting up and the ring along the ground from _Foot, three rings and sparks rising
// round _Rider (the scooter; on a drop-off, the customer), the star of the catch, the hearts, and the smoke with one ink
// outline round all of it. Each goes by shrinking or fading, so nothing is left at its end.
// Premultiplied, no depth write. Plain HLSL (D3D11, Metal, Vulkan), no depth texture.
Shader "DoA/Handover"
{
    Properties
    {
        _Colour ("The package's colour", Color) = (0.2, 0.85, 0.27, 1)
        _Age ("Seconds since it began", Float) = 0
        _Foot ("Where the beam stood", Vector) = (0, 0, 0, 0)
        _Rider ("The scooter, or the customer", Vector) = (0, 0, 0, 0)
        _Size ("Size", Float) = 1
        _Calm ("Reduce motion", Float) = 0
        _Catches ("The catch (s)", Float) = 0.36
        _Poofs ("The smoke (s)", Float) = 0.7
        _From ("The package's way: from, and its arc's height", Vector) = (0, 0, 0, 0)
        _To ("The package's way: to", Vector) = (0, 0, 0, 0)
        _Along ("How far along it is", Float) = 0
        _Seed ("Its own turn", Float) = 0
        _Beam ("Half the beam's width (m)", Float) = 1.4
        _Reach ("The ground ring's way (m)", Float) = 4.5
        _Round ("Rings from the scooter's middle (m)", Float) = 1.45
        _Rise ("Rings rise (m)", Float) = 3
        _Puff ("The smoke's way out (m)", Float) = 1.15
        _Smoke ("Smoke", Color) = (0.93, 0.89, 1, 1)
        _Shade ("Smoke in shade", Color) = (0.74, 0.65, 0.93, 1)
        _Ink ("Ink", Color) = (0.08, 0.04, 0.11, 1)
        _Heart ("Hearts", Color) = (1, 0.3, 0.6, 1)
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
                half4 _Colour, _Smoke, _Shade, _Ink, _Heart;
                float4 _Foot, _Rider, _From, _To;
                float _Age, _Size, _Calm, _Catches, _Poofs, _Along, _Seed;
                float _Beam, _Reach, _Round, _Rise, _Puff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; // three random numbers of the part's own
                float2 uv : TEXCOORD0;        // its corner; a ring: round it (0-1), and across its band (-1 to 1)
                float2 kind : TEXCOORD1;      // what it is, and which one
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float kind : TEXCOORD1;
                float shown : TEXCOORD2;
            };

            float easeOut(float t) { t = 1.0 - saturate(t); return 1.0 - t * t * t; }
            float springOut(float t) { t = saturate(t) - 1.0; return 1.0 + 2.7 * t * t * t + 1.7 * t * t; }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 own = input.positionOS.xyz;
                float2 uv = input.uv;
                int kind = (int)(input.kind.x + 0.5);
                float number = input.kind.y;

                float3 eye = GetCameraPositionWS();
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float3 positionWS = _Rider.xyz;
                float shown = 0.0, nearer = 0.0;

                if (kind == 0) // the beam: its foot leaves the ground after its head
                {
                    float t = _Age / 0.4;
                    float3 level = normalize(cross(float3(0, 1, 0), _Foot.xyz - eye) + float3(1e-5, 0, 0));
                    float foot = t * t * 14.0, head = 16.0 + t * 8.0;
                    positionWS = _Foot.xyz + level * uv.x * _Beam * _Size * saturate(1.0 - t) + float3(0, lerp(foot, head, uv.y * 0.5 + 0.5), 0);
                    shown = t < 1.0 ? (1.0 - t * 0.4) * lerp(1.0, 0.4, _Calm) : 0.0;
                }
                else if (kind == 1) // the ring along the ground
                {
                    float t = _Age / 0.5;
                    float wide = 0.4 * (1.0 - t) + 0.05, turn = uv.x * TWO_PI;
                    float radius = (1.8 + _Reach * easeOut(t)) * _Size - wide + uv.y * wide;
                    positionWS = _Foot.xyz + float3(cos(turn) * radius, 0.06, sin(turn) * radius);
                    shown = t < 1.0 ? (1.0 - t * t) * (1.0 - _Calm) : 0.0;
                    nearer = 0.35;
                }
                else if (kind == 2) // the rings rising round the scooter
                {
                    float t = (_Age - 0.12 - number * 0.13) / 0.45, turn = uv.x * TWO_PI;
                    float radius = (_Round - 0.25 * t) * lerp(1.0, _Size, 0.6);
                    positionWS = _Rider.xyz + float3(cos(turn) * radius, 0.1 + easeOut(t) * _Rise * lerp(1.0, _Size, 0.5) + uv.y * 0.13, sin(turn) * radius);
                    shown = t > 0.0 && t < 1.0 ? smoothstep(0.0, 0.15, t) * (1.0 - smoothstep(0.6, 1.0, t)) : 0.0;
                }
                else if (kind == 3) // the sparks with them
                {
                    float t = (_Age - 0.1 - own.x * 0.35) / 0.5, turn = own.y * TWO_PI + _Seed;
                    float3 at = _Rider.xyz + float3(cos(turn) * 1.25, t * 3.4, sin(turn) * 1.25) * lerp(1.0, _Size, 0.6);
                    positionWS = at + (right * uv.x + up * uv.y) * 0.13 * _Size * (1.0 - saturate(t));
                    shown = t > 0.0 && t < 1.0 ? 1.0 - _Calm : 0.0;
                }
                else if (kind == 4) // the star of the catch
                {
                    float t = (_Age - _Catches) / 0.25;
                    positionWS = _Rider.xyz + float3(0, 0.9, 0) + (right * uv.x + up * uv.y) * 1.5 * _Size * max(0.0, springOut(t * 2.0));
                    shown = t > 0.0 && t < 1.0 ? 1.0 - t * t : 0.0;
                    nearer = -0.6; // behind the customer and the package
                }
                else if (kind == 5) // the hearts
                {
                    float t = (_Age - _Catches - 0.04 - number * 0.07) / 0.7;
                    float3 at = _Rider.xyz + float3((own.x - 0.5) * 2.2, 1.0 + t * 2.4, (own.z - 0.5) * 2.2) * lerp(1.0, _Size, 0.6);
                    at += right * sin(t * 6.0 + number * 2.0) * 0.15 * (1.0 - _Calm);
                    positionWS = at + (right * uv.x + up * uv.y) * 0.42 * _Size * max(0.0, springOut(t * 4.0)) * saturate((1.0 - t) / 0.25);
                    shown = t > 0.0 && t < 1.0 ? 1.0 : 0.0;
                    nearer = 1.6;
                }
                else if (kind == 8) // the package's trail: soft round dabs, smaller the further back
                {
                    float t = _Along - 0.05 - number * 0.45;
                    float3 at = lerp(_From.xyz, _To.xyz, saturate(t)) + float3(0, _From.w * sin(PI * saturate(t)), 0);
                    positionWS = at + (right * uv.x + up * uv.y) * 0.62 * (1.0 - number) * _Size;
                    nearer = -0.5; // behind the package
                    shown = t > 0.0 && t < 1.0 ? 0.5 * (1.0 - number * 0.6) * lerp(1.0, 0.5, _Calm) : 0.0;
                }
                else // the smoke, and the ink round it
                {
                    float t = (_Age - _Poofs) / 0.67;
                    float turn = number * TWO_PI + own.x + _Seed;
                    float reach = (0.35 + _Puff * easeOut(t)) * (0.6 + 0.5 * own.y);
                    float3 at = _Rider.xyz + float3(cos(turn) * reach, 0.15 + sin(turn * 2.0 + own.z * 6.0) * 0.6 * reach + t * 0.6, sin(turn) * reach) * _Size;
                    float left = saturate((t - 0.25) / 0.75);
                    float size = (0.75 + 0.35 * own.z) * (t < 0.25 ? springOut(t * 4.0) : 1.0 - left * left);
                    size = max(0.0, size) * _Size;
                    size += kind == 6 ? 0.09 * saturate(size * 4.0) : 0.0;
                    positionWS = at + (right * uv.x + up * uv.y) * size;
                    shown = t > 0.0 && t < 1.0 ? 1.0 : 0.0;
                    nearer = 0.9; // over the customer it hides
                }

                // Smoke, star and hearts shrink away for a driver going right through them (a ghost is 7 m from its camera):
                // they never hide the driver, or the road
                if (kind >= 4 && kind <= 7)
                    positionWS = lerp(_Rider.xyz, positionWS, smoothstep(5.0, 5.0 + 4.5 * _Size, distance(eye, _Rider.xyz)));

                // Not showing: every corner in one spot, so there's nothing to draw
                output.positionCS = TransformWorldToHClip(shown > 0.0 ? positionWS : _Rider.xyz);
                if (nearer != 0.0 && shown > 0.0)
                {
                    // The same point nearer to the camera, or further: only its depth is used
                    float3 positionVS = TransformWorldToView(positionWS);
                    positionVS.z = min(positionVS.z + nearer, -_ProjectionParams.y * 1.01);
                    float4 nearerCS = TransformWViewToHClip(positionVS);
                    output.positionCS.z = nearerCS.z / nearerCS.w * output.positionCS.w;
                }
                output.uv = uv;
                output.kind = kind;
                output.shown = shown;
                return output;
            }

            float tone(float value, float edge)
            {
                float aa = max(fwidth(value), 1e-4);
                return smoothstep(edge - aa, edge + aa, value);
            }

            // Inside a heart: more than 0
            float heart(float2 p)
            {
                p.y += 0.12;
                float a = dot(p, p) - 1.0;
                return p.x * p.x * p.y * p.y * p.y - a * a * a;
            }

            half4 frag(Varyings input) : SV_Target
            {
                int kind = (int)(input.kind + 0.5);
                float2 uv = input.uv;
                half3 light = lerp(_Colour.rgb, half3(1, 1, 1), 0.55);
                float away = length(uv);
                half3 rgb = _Colour.rgb;
                float alpha = input.shown;

                if (kind == 0)
                {
                    float height = uv.y * 0.5 + 0.5;
                    rgb = lerp(lerp(light, _Colour.rgb, height), half3(1, 1, 1), 1.0 - tone(abs(uv.x), 0.4 * (1.0 - height)));
                    alpha *= (1.0 - height) * 0.95;
                }
                else if (kind == 1 || kind == 2)
                    rgb = lerp(light, _Colour.rgb, tone(abs(uv.y), 0.45));
                else if (kind == 3)
                {
                    rgb = light;
                    alpha *= 1.0 - tone(away, 0.9);
                }
                else if (kind == 4)
                {
                    // Ten straight-edged points: how far out this is, 1 on the edge
                    float slice = PI / 10.0;
                    float turn = abs(frac(atan2(uv.y, uv.x) / (2.0 * slice) + 100.0) - 0.5) * 2.0 * slice;
                    float2 p = away * float2(cos(turn), sin(turn)), notch = 0.58 * float2(cos(slice), sin(slice));
                    float2 edge = float2(notch.y, 1.0 - notch.x);
                    float to = dot(p, edge) / (edge.x * 0.97);
                    rgb = lerp(half3(1, 1, 1), light, tone(to, 0.5));
                    rgb = lerp(rgb, _Ink.rgb, tone(to, 0.85));
                    alpha *= 1.0 - tone(to, 1.0);
                }
                else if (kind == 5)
                {
                    rgb = lerp(_Ink.rgb, _Heart.rgb, tone(heart(uv * 1.7), 0.0));
                    rgb = lerp(rgb, half3(1, 1, 1), 1.0 - tone(length(uv - float2(-0.25, 0.22)), 0.12));
                    alpha *= tone(heart(uv * 1.3), 0.0);
                }
                else if (kind == 8)
                {
                    rgb = lerp(light, _Colour.rgb, saturate(away * 1.4));
                    alpha *= 1.0 - smoothstep(0.55, 1.0, away);
                }
                else
                {
                    // Lit from above: a band of shade along the bottom of every puff
                    rgb = kind == 6 ? _Ink.rgb : lerp(_Smoke.rgb, _Shade.rgb, tone(length(uv - float2(-0.12, 0.3)), 0.95));
                    alpha *= 1.0 - tone(away, 0.97);
                }
                return half4(rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
