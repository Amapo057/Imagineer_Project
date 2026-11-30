Shader "VFX/DragonBreathGroundSmoke_URP"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Smoke Texture", 2D) = "white" {}
        _AshTint ("Ash Tint", Color) = (0.82, 0.81, 0.79, 1)
        _WarmTint ("Fresh Smoke Tint", Color) = (0.42, 0.16, 0.075, 1)
        _Flow ("Flow", Range(0, 0.15)) = 0.048
        _Opacity ("Opacity", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _AshTint, _WarmTint;
                half _Flow, _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv : TEXCOORD0; // UV, AgePercent, StableRandomX
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uv.xy;
                half age = saturate(input.uv.z);
                float phase = _Time.y * 0.85 + input.uv.w * TWO_PI;
                float2 wave = sin(float2(uv.y * 5.5 + phase, uv.x * 5.0 - phase));
                float2 flowUV = saturate(uv + _Flow * wave * float2(1.0, 0.45));
                half4 silhouette = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half4 flowed = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, flowUV);

                half thinning = smoothstep(0.15, 1.0, age);
                half density = lerp(silhouette.a, flowed.a, 0.45);
                density = smoothstep(0.025 + thinning * 0.24, 0.96, density);
                half remaining = 1.0 - age;
                half alpha = density * input.color.a * remaining * lerp(0.7, 1.0, remaining) * _Opacity;

                half3 ash = lerp(silhouette.rgb, flowed.rgb, 0.65) * _AshTint.rgb;
                ash = lerp(half3(0.16, 0.15, 0.14), ash, 0.58);
                half warmWeight = (1.0 - smoothstep(0.04, 0.35, age)) * (1.0 - uv.y) * 0.45;
                half3 rgb = lerp(ash, _WarmTint.rgb, warmWeight) * input.color.rgb;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
