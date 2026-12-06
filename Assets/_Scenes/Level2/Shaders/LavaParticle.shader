// Soft glowing particle for HDRP (embers, sparks, fire, smoke). Unlit, uses the particle's vertex colour and alpha,
// fades where it touches geometry (soft particles) and follows the camera exposure like emissive materials do.
// _SrcBlend/_DstBlend: 5/1 = additive (fire, embers), 5/10 = alpha blended (smoke, ash).
Shader "Level2/LavaParticle"
{
    Properties
    {
        _MainTex("Sprite", 2D) = "white" {}
        _Nits("Brightness (nits)", Float) = 3000
        _Soft("Soft distance (m)", Float) = 1.2
        [HideInInspector] _SrcBlend("Src", Float) = 5
        [HideInInspector] _DstBlend("Dst", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Nits;
                float _Soft;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.color = input.color;
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float alpha = tex.a * i.color.a;

                // soft particles: fade out where the sprite plane meets opaque geometry
                float sceneDepth = LinearEyeDepth(LoadCameraDepth(i.positionCS.xy), _ZBufferParams);
                alpha *= saturate((sceneDepth - i.positionCS.w) / max(_Soft, 0.0001));

                float3 rgb = tex.rgb * i.color.rgb * _Nits * GetCurrentExposureMultiplier();
                return float4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
