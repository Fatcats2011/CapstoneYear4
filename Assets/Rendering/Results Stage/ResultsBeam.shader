// A results stage spotlight's visible beam (ResultsStage), drawn on an open cone (Models/Results Stage/Beam.fbx: V runs
// from the apex, 0, to the open end, 1). Unlit and additive: it only brightens what is behind it, so it reads as light in
// the air. It is brightest where the cone is seen square-on and fades to nothing at its silhouette (the faces seen
// edge-on), so it has no hard outline, and it fades in just below the apex and out towards the open end, where the
// light reaches the stage. _Intensity is set per beam (a MaterialPropertyBlock): 0 is off.
// Plain HLSL, nothing platform-specific (D3D11, Metal, Vulkan).
Shader "DoA/Results Beam"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 0.82, 0.55, 1)
        _Intensity ("Intensity", Float) = 1
        _Edge ("Edge softness (higher: a thinner beam)", Range(0.25, 6)) = 1.6
        _ApexFade ("Fade in below the apex (share of the length)", Range(0.001, 0.5)) = 0.08
        _EndFade ("Fade out from here to the open end (share of the length)", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _Edge;
                float _ApexFade;
                float _EndFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);
                float squareOn = abs(dot(normalize(input.normalWS), toCamera));
                float edge = pow(saturate(squareOn), _Edge);

                float along = input.uv.y;
                float fade = smoothstep(0.0, _ApexFade, along) * (1.0 - smoothstep(_EndFade, 1.0, along));

                half3 rgb = _Color.rgb * (_Intensity * edge * fade);
                return half4(rgb, 0);
            }
            ENDHLSL
        }
    }
}
