Shader "VFX/DragonBreath_URP"
{
    Properties
    {
        [HDR] _Color1 ("Color 1 (Start)", Color) = (4, 1.5, 0.2, 1)
        [HDR] _Color2 ("Color 2 (End)", Color) = (8, 0.4, 0.05, 1)
        [NoScaleOffset] _MainTex ("Main Texture", 2D) = "white" {}
        _MainTexTiling ("Main Tex Tiling", Vector) = (1.5, 1, 0, 0)
        _MainTexSpeed ("Main Tex Speed", Vector) = (-4, 0, 0, 0)
        _DissolveScale ("Dissolve Scale", Float) = 5
        _DissolveSpeed ("Dissolve Speed", Vector) = (-2, 0, 0, 0)
        _DissolvePower ("Dissolve Power", Float) = 2.5
        [Toggle] _UseCustomData ("Use Particle Custom1.xy (x:Power, y:Scale)", Float) = 0
        [Toggle] _UseEndDissolveMask ("Dissolve Tail Only (1 - UV.x)", Float) = 1
        [HideInInspector] _EffectOpacity ("Effect Opacity", Float) = 1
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
                float4 _Color1, _Color2;
                float4 _MainTexTiling, _MainTexSpeed, _DissolveSpeed;
                float _DissolveScale, _DissolvePower, _UseCustomData, _UseEndDissolveMask;
                float _EffectOpacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv0 : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv0 : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv0 = input.uv0;
                output.color = input.color;
                return output;
            }

            float2 CellOffset(float2 cell, float angleOffset)
            {
                float2 seed = frac(sin(float2(dot(cell, float2(127.1, 311.7)),
                                             dot(cell, float2(269.5, 183.3)))) * 43758.5453);
                return 0.5 + 0.42 * sin(6.2831853 * seed + angleOffset);
            }

            float VoronoiNoise(float2 uv, float angleOffset, float cellDensity)
            {
                float2 cell = floor(uv * cellDensity);
                float2 local = frac(uv * cellDensity);
                float closest = 2.0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 neighbor = float2(x, y);
                        float2 delta = neighbor + CellOffset(cell + neighbor, angleOffset) - local;
                        closest = min(closest, dot(delta, delta));
                    }
                }
                return sqrt(closest);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uv0.xy;
                half4 gradColor = lerp(_Color1, _Color2, saturate(uv.x));
                float2 mainUV = uv * _MainTexTiling.xy + _Time.y * _MainTexSpeed.xy;
                half mainVal = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV).r;
                float power = _UseCustomData > 0.5 && input.uv0.z > 0.001 ? input.uv0.z : _DissolvePower;
                float scale = _UseCustomData > 0.5 && input.uv0.w > 0.001 ? input.uv0.w : _DissolveScale;
                float2 dissolveUV = uv * scale + _Time.y * _DissolveSpeed.xy;
                float voronoi = VoronoiNoise(dissolveUV, 2.0, 1.0);
                float dissolve = pow(saturate(voronoi), power);
                if (_UseEndDissolveMask > 0.5)
                {
                    float tail = smoothstep(0.12, 1.0, uv.x);
                    float headFade = smoothstep(0.0, 0.12, uv.x);
                    dissolve = lerp(1.0, dissolve, tail) * headFade * (1.0 - smoothstep(0.55, 1.0, uv.x));
                }
                half alpha = saturate(mainVal * dissolve) * input.color.a * _EffectOpacity;
                half3 rgb = gradColor.rgb * input.color.rgb * mainVal;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
