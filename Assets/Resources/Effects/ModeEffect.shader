// The light, smoke and sparks of each timed mode's moment (ModeEffects): Hot Potato's blast, Infection's colour drain,
// Kings Crown's light from above and Gold Rush's gold strike. As Handover.shader: the mesh only numbers its parts and
// this places and shapes each from _Age round _At, so one material draws all four; what an effect doesn't use isn't in
// its mesh. Each part goes by shrinking or fading, so nothing is left at its end.
// Premultiplied, no depth write. Plain HLSL (D3D11, Metal, Vulkan), no depth texture.
Shader "DoA/ModeEffect"
{
    Properties
    {
        _Colour ("Main colour", Color) = (1, 0.31, 0.77, 1)
        _Light ("Its light", Color) = (1, 0.76, 0.93, 1)
        _Dark ("Its dark", Color) = (0.48, 0.17, 0.94, 1)
        _Smoke ("Smoke", Color) = (0.54, 0.27, 0.91, 1)
        _Shade ("Smoke in shade", Color) = (0.23, 0.06, 0.47, 1)
        _RingColour ("Ground ring", Color) = (0.48, 0.17, 0.94, 1)
        _RingLight ("Ground ring's inner line", Color) = (1, 0.76, 0.93, 1)
        _GlowColour ("Flash", Color) = (1, 0.76, 0.93, 1)
        _Ink ("Ink", Color) = (0.08, 0.04, 0.11, 1)
        _At ("Where it is: the ground under it", Vector) = (0, 0, 0, 0)
        _Age ("Seconds since it began", Float) = 0
        _Calm ("Reduce motion", Float) = 0
        _Seed ("Its own turn", Float) = 0
        _Faint ("How much of the crown's light a camera close by sees", Float) = 0.35
        _Ring ("Ground ring: its way (m), seconds, first radius, width", Vector) = (11, 0.65, 0, 1.5)
        _RingAt ("Ground ring begins (s)", Float) = 0
        _GlowAt ("Flash: where from _At, and its radius", Vector) = (0, 1.2, 0, 9)
        _GlowWhen ("Flash: begins (s), lasts (s), and grows for (s) before", Vector) = (0, 0.1, 0, 0)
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
                half4 _Colour, _Light, _Dark, _Smoke, _Shade, _RingColour, _RingLight, _GlowColour, _Ink;
                float4 _At, _Ring, _GlowAt, _GlowWhen;
                float _Age, _Calm, _Seed, _Faint, _RingAt;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; // the part's own numbers: three random ones, or which one it is of a set
                float2 uv : TEXCOORD0;        // its corner; a ring: round it (0-1), and across its band (-1 to 1)
                float2 kind : TEXCOORD1;      // what it is, and which one
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 kind : TEXCOORD1; // what it is, which one, and a number of its own
                float shown : TEXCOORD2;
            };

            float easeOut(float t) { t = 1.0 - saturate(t); return 1.0 - t * t * t; }
            float springOut(float t) { t = saturate(t) - 1.0; return 1.0 + 2.7 * t * t * t + 1.7 * t * t; }
            float hash(float a, float b) { return frac(sin(a * 127.1 + b * 311.7) * 43758.5453); }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 own = input.positionOS.xyz;
                float2 uv = input.uv;
                int kind = (int)(input.kind.x + 0.5);
                float number = input.kind.y;

                float3 eye = GetCameraPositionWS();
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float3 ground = _At.xyz, middle = _At.xyz + float3(0, 1.2, 0);
                float3 positionWS = ground;
                float t = _Age, shown = 0.0, nearer = 0.0, extra = 0.0;
                // The crown's light is faint for a camera close by (its holder's is 7 m off): it would fill their view
                float faint = lerp(_Faint, 1.0, smoothstep(8.0, 13.0, distance(eye, ground)));

                if (kind == 0) // the ring along the ground, and the thin line inside it
                {
                    float r = (t - _RingAt) / _Ring.y, turn = uv.x * TWO_PI;
                    bool inner = number > 0.5;
                    float wide = inner ? _Ring.w * 0.4 * (1.0 - r) + 0.06 : _Ring.w * (1.0 - r) + 0.1;
                    float radius = (_Ring.z + _Ring.x * easeOut(r)) * (inner ? 0.965 : 1.0) - wide + (uv.y * 0.5 + 0.5) * wide;
                    positionWS = ground + float3(cos(turn) * radius, inner ? 0.07 : 0.05, sin(turn) * radius);
                    shown = r > 0.0 && r < 1.0 ? (inner ? 1.0 - r : 1.0 - r * r) : 0.0;
                    nearer = 0.35;
                }
                else if (kind == 1) // the blast's star: four, one inside the other
                {
                    float b = t / 0.36;
                    float size = number < 0.5 ? 3.9 : number < 1.5 ? 3.1 : number < 2.5 ? 2.1 : 1.15;
                    positionWS = middle + (right * uv.x + up * uv.y) * size * max(0.0, springOut(b * 2.4));
                    shown = b < 1.0 ? saturate((1.0 - b) / 0.35) : 0.0;
                    nearer = 0.3 + number * 0.05;
                }
                else if (kind == 2 || kind == 3) // the smoke, and the ink round it
                {
                    float p = (t - 0.12) / 0.85, turn = own.x * 2.4 + _Seed;
                    float reach = (0.4 + 1.9 * easeOut(p)) * sqrt((own.x + 0.5) / 15.0);
                    float3 at = middle + float3(cos(turn) * reach, sin(own.x * 3.144 + 0.6) * reach * 0.75 + 0.3 + p * 1.9, sin(turn) * reach);
                    float left = saturate((p - 0.2) / 0.8);
                    float size = max(0.0, (1.0 + 0.55 * own.y) * (p < 0.2 ? springOut(p * 5.0) : 1.0 - left * left));
                    size += kind == 2 ? 0.1 * saturate(size * 4.0) : 0.0;
                    positionWS = at + (right * uv.x + up * uv.y) * size;
                    shown = p > 0.0 && p < 1.0 ? 1.0 : 0.0;
                }
                else if (kind == 4) // the blast's sparks: each a short string of dabs, thrown and falling
                {
                    float life = 0.5 + 0.4 * hash(own.x, 1.0), k = t - own.y * 0.03, q = t / life;
                    float turn = hash(own.x, 2.0) * TWO_PI + _Seed, out_ = 3.0 + 5.0 * hash(own.x, 3.0), rise = 4.0 + 4.0 * hash(own.x, 5.0);
                    float3 at = middle + float3(cos(turn) * out_ * k, rise * k - 4.5 * k * k, sin(turn) * out_ * k);
                    positionWS = at + (right * uv.x + up * uv.y) * 0.2 * (1.0 - q) * (1.0 - own.y * 0.17);
                    shown = k > 0.0 && q < 1.0 ? 1.0 : 0.0;
                    nearer = 0.5;
                }
                else if (kind == 5) // the drain's wisps: the ghost's own colour, spiralling out and up
                {
                    float born = 0.02 + hash(own.x, 1.0) * 0.24, q = (t - born) / 0.55, back = saturate(q - own.y * 0.022);
                    float turn = hash(own.x, 2.0) * TWO_PI + _Seed + back * 3.2, reach = 0.5 + 1.9 * easeOut(back);
                    float3 at = ground + float3(cos(turn) * reach, 0.6 + hash(own.x, 3.0) * 1.4 + 3.4 * back * back, sin(turn) * reach);
                    positionWS = at + (right * uv.x + up * uv.y) * 0.26 * (1.0 - saturate(q)) * (1.0 - own.y * 0.055);
                    shown = q > own.y * 0.022 && q < 1.0 ? 1.0 : 0.0;
                    extra = own.y;
                    nearer = 0.4;
                }
                else if (kind == 6) // the drain's thin rings, moving down the body
                {
                    float k = saturate(t / 0.3), height = 2.6 * (1.0 - k) + number * 0.3 - 0.4, turn = uv.x * TWO_PI;
                    positionWS = ground + float3(cos(turn) * 0.8, height + uv.y * 0.025, sin(turn) * 0.8);
                    shown = t < 0.34 && height > 0.1 && height < 2.3 ? 0.7 * (1.0 - number * 0.15) : 0.0;
                }
                else if (kind == 7) // the flash: not with Reduce motion
                {
                    float since = t - _GlowWhen.x;
                    positionWS = ground + _GlowAt.xyz + (right * uv.x + up * uv.y) * _GlowAt.w;
                    if (since < 0.0)
                        shown = _GlowWhen.z > 0.0 ? 0.55 * saturate(1.0 + since / _GlowWhen.z) : 0.0;
                    else
                        shown = 0.8 * saturate(1.0 - since / _GlowWhen.y);
                    shown *= 1.0 - _Calm;
                    nearer = 0.6;
                }
                else if (kind == 8) // the crown's beam, coming down
                {
                    float3 level = normalize(cross(float3(0, 1, 0), ground - eye) + float3(1e-5, 0, 0));
                    float height = uv.y * 0.5 + 0.5, foot = lerp(16.0, 0.0, easeOut(t / 0.14));
                    positionWS = ground + level * uv.x * lerp(1.7, 0.7, height) + float3(0, lerp(foot, 16.0, height), 0);
                    shown = saturate(t / 0.1) * (1.0 - saturate((t - 0.95) / 0.35)) * faint;
                    nearer = -0.8; // behind the ghost and the crown
                }
                else if (kind == 9) // the rays turning behind the crown
                {
                    float grown = max(0.0, springOut((t - 0.12) / 0.25));
                    positionWS = ground + _GlowAt.xyz + (right * uv.x + up * uv.y) * 3.6 * grown;
                    shown = t > 0.12 ? (1.0 - saturate((t - 0.95) / 0.35)) * faint : 0.0;
                    extra = t * 1.6 * (1.0 - _Calm);
                    nearer = -0.6;
                }
                else if (kind == 10) // the pale disc and gold ring under the crown's holder
                {
                    positionWS = ground + float3(uv.x * 2.05, 0.06, uv.y * 2.05);
                    shown = saturate(t / 0.1) * (1.0 - saturate((t - 0.95) / 0.35)) * lerp(faint, 1.0, 0.5);
                    nearer = 0.35;
                }
                else if (kind == 11) // the small lights rising in the beam
                {
                    float q = frac(t * 0.8 + own.x), turn = own.y * TWO_PI;
                    positionWS = ground + float3(cos(turn) * 1.2, q * 5.0, sin(turn) * 1.2) + (right * uv.x + up * uv.y) * 0.09;
                    shown = saturate(t / 0.1) * (1.0 - saturate((t - 0.95) / 0.35)) * sin(q * PI) * faint;
                }
                else if (kind == 12) // the strike's cracks of light in the road: each five straight pieces
                {
                    float u = t - _RingAt, turn = own.x / 9.0 * TWO_PI + hash(own.x, 0.0) * 0.4 + _Seed;
                    float piece = (2.5 + 2.6 * hash(own.x, 2.0)) * easeOut(u / 0.16) / 5.0;
                    float3 from = ground, to = ground;
                    for (int k = 0; k < 5; k++)
                    {
                        if (k <= (int)(own.y + 0.5))
                        {
                            float way = turn + (hash(own.x, k + 5.0) - 0.5) * 1.1;
                            from = to;
                            to = from + float3(cos(way), 0, sin(way)) * piece;
                        }
                    }
                    float3 along = to - from, across = normalize(float3(-along.z, 0, along.x) + float3(1e-5, 0, 0));
                    float wide = (own.z > 0.5 ? 0.1 : 0.21) * (1.0 - own.y / 5.5);
                    positionWS = lerp(from, to, uv.x * 0.5 + 0.5) + along * uv.x * 0.06 + across * uv.y * wide + float3(0, own.z > 0.5 ? 0.06 : 0.05, 0);
                    shown = u > 0.0 ? 1.0 - saturate((u - 0.7) / 0.4) : 0.0;
                    extra = own.z;
                    nearer = 0.3;
                }
                else // the strike's nuggets: thrown out, one bounce, gone. Not with Reduce motion
                {
                    float u = t - _RingAt, s = u - 0.007 * number;
                    float turn = number / 11.0 * TWO_PI + own.x + _Seed, out_ = 2.0 + 2.6 * own.y, rise = 6.0 + 3.0 * own.z;
                    float height = rise * s - 7.5 * s * s, lands = rise / 7.5;
                    if (s > lands)
                        height = max(0.0, rise * 0.45 * (s - lands) - 7.5 * (s - lands) * (s - lands));
                    float reach = out_ * min(s, 1.1) + 1.0;
                    float3 at = ground + float3(cos(turn) * reach, 0.3 + height, sin(turn) * reach);
                    positionWS = at + (right * uv.x + up * uv.y) * 0.42 * (1.0 - saturate((u - 0.95) / 0.2));
                    shown = s > 0.0 && u < 1.15 ? 1.0 - _Calm : 0.0;
                    extra = s * 8.0 + number;
                    nearer = 0.5;
                }

                // The blast's star and smoke shrink away for a driver going right through them: they never hide the road
                if (kind >= 1 && kind <= 3)
                    positionWS = lerp(middle, positionWS, smoothstep(4.0, 8.5, distance(eye, middle)));

                // Not showing: every corner in one spot, so there's nothing to draw
                output.positionCS = TransformWorldToHClip(shown > 0.0 ? positionWS : ground);
                if (nearer != 0.0 && shown > 0.0)
                {
                    // The same point nearer to the camera, or further: only its depth is used
                    float3 positionVS = TransformWorldToView(positionWS);
                    positionVS.z = min(positionVS.z + nearer, -_ProjectionParams.y * 1.01);
                    float4 nearerCS = TransformWViewToHClip(positionVS);
                    output.positionCS.z = nearerCS.z / nearerCS.w * output.positionCS.w;
                }
                output.uv = uv;
                output.kind = float3(kind, number, extra);
                output.shown = shown;
                return output;
            }

            float tone(float value, float edge)
            {
                float aa = max(fwidth(value), 1e-4);
                return smoothstep(edge - aa, edge + aa, value);
            }

            half4 frag(Varyings input) : SV_Target
            {
                int kind = (int)(input.kind.x + 0.5);
                float number = input.kind.y, extra = input.kind.z;
                float2 uv = input.uv;
                float away = length(uv);
                half3 white = half3(1, 1, 1);
                half3 rgb = _Colour.rgb;
                float alpha = input.shown;

                if (kind == 0)
                    rgb = number > 0.5 ? _RingLight.rgb : _RingColour.rgb;
                else if (kind == 1)
                {
                    // Twelve straight-edged points: how far out this is, 1 on the edge
                    float slice = PI / 12.0;
                    float turn = abs(frac((atan2(uv.y, uv.x) + number * 0.4) / (2.0 * slice) + 100.0) - 0.5) * 2.0 * slice;
                    float2 p = away * float2(cos(turn), sin(turn)), notch = 0.6 * float2(cos(slice), sin(slice));
                    float2 edge = float2(notch.y, 1.0 - notch.x);
                    float to = dot(p, edge) / (edge.x * 0.97);
                    rgb = number < 0.5 ? _Shade.rgb : number < 1.5 ? _Colour.rgb : number < 2.5 ? _Light.rgb : white;
                    if (number < 0.5)
                        rgb = lerp(rgb, _Ink.rgb, tone(to, 0.88));
                    alpha *= 1.0 - tone(to, 1.0);
                }
                else if (kind == 2 || kind == 3)
                {
                    // Lit from above: a band of shade along the bottom of every puff
                    rgb = kind == 2 ? _Ink.rgb : lerp(_Smoke.rgb, _Shade.rgb, tone(length(uv - float2(-0.12, 0.3)), 0.95));
                    alpha *= 1.0 - tone(away, 0.97);
                }
                else if (kind == 4)
                {
                    rgb = lerp(_Light.rgb, _Dark.rgb, tone(away, 0.5));
                    alpha *= 1.0 - tone(away, 0.95);
                }
                else if (kind == 5)
                {
                    // The head of each wisp is light; the rest is the ghost's colour
                    rgb = lerp(_Colour.rgb, _Light.rgb, saturate(1.0 - extra * 0.4) * (1.0 - smoothstep(0.0, 0.8, away)));
                    alpha *= 1.0 - tone(away, 0.95);
                }
                else if (kind == 6)
                    rgb = frac(number * 0.5) > 0.25 ? _RingColour.rgb : white;
                else if (kind == 7)
                {
                    rgb = _GlowColour.rgb;
                    alpha *= saturate(1.0 - away) * saturate(1.0 - away);
                }
                else if (kind == 8)
                {
                    float height = uv.y * 0.5 + 0.5;
                    rgb = lerp(_Light.rgb, white, max(height, 1.0 - tone(abs(uv.x), 0.3)));
                    alpha *= lerp(0.5, 0.12, height) * (1.0 - smoothstep(0.75, 1.0, abs(uv.x)));
                }
                else if (kind == 9)
                {
                    float ray = abs(frac((atan2(uv.y, uv.x) + extra) / TWO_PI * 10.0) - 0.5) * 2.0; // 0 along a ray, 1 between two
                    rgb = lerp(_Light.rgb, _Colour.rgb, saturate(away));
                    alpha *= (1.0 - smoothstep(0.3, 0.52, ray)) * 0.85 * saturate(1.0 - away) * step(0.12, away);
                }
                else if (kind == 10)
                {
                    float metres = away * 2.05, ring = 1.0 - tone(abs(metres - 1.9), 0.08);
                    rgb = lerp(_Light.rgb, _Colour.rgb, ring);
                    alpha *= max(ring, 0.5 * (1.0 - tone(metres, 1.8)));
                }
                else if (kind == 11)
                {
                    rgb = white;
                    alpha *= 1.0 - tone(away, 0.9);
                }
                else if (kind == 12)
                {
                    rgb = extra > 0.5 ? _Light.rgb : _Dark.rgb;
                    alpha *= 1.0 - smoothstep(0.55, 1.0, abs(uv.y));
                }
                else
                {
                    // A lump with five soft corners, lit from the top left
                    float edge = 0.84 + 0.1 * cos(5.0 * (atan2(uv.y, uv.x) + extra));
                    rgb = lerp(_Dark.rgb, _Light.rgb, 1.0 - tone(length(uv - float2(-0.14, 0.18)), 0.36));
                    rgb = lerp(rgb, _Ink.rgb, tone(away, edge * 0.8));
                    alpha *= 1.0 - tone(away, edge);
                }
                return half4(rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
