Shader "Rostok/SoftGlow"
{
    Properties { _BaseMap("Texture", 2D) = "white" {} _BaseColor("Tint", Color) = (0.44,0.83,0.69,1) _Ring("Ring Mask", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _Ring;
            CBUFFER_END
            Varyings Vert(Attributes v) { Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.uv=TRANSFORM_TEX(v.uv,_BaseMap); o.color=v.color; return o; }
            half4 Frag(Varyings i) : SV_Target
            {
                half4 glow = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*_BaseColor*i.color;
                // The supplied halo is a soft disc. A radial rim makes the lesson target
                // readable around the robot while retaining the original texture's glow.
                float radius = length(i.uv - .5);
                float rim = 1.0 - smoothstep(.012, .045, abs(radius - .39));
                half4 ring = half4(_BaseColor.rgb, _BaseColor.a * rim) * i.color;
                return lerp(glow, ring, saturate(_Ring));
            }
            ENDHLSL
        }
    }
}
