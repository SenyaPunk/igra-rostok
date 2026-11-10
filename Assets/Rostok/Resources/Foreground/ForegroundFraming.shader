Shader "Rostok/ForegroundFraming"
{
    Properties { _BaseMap("Baked blurred kit silhouettes",2D)="white"{} _Opacity("Opacity",Range(0,1))=1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS:POSITION;float2 uv:TEXCOORD0;half4 color:COLOR; };
            struct V { float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;half4 color:COLOR;float4 screen:TEXCOORD1; };
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            half _Opacity;
            CBUFFER_END
            V vert(A i){V o;o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;o.color=i.color;o.screen=ComputeScreenPos(o.positionCS);return o;}
            half4 frag(V i):SV_Target
            {
                float2 p=i.color.rg; // Explicit viewport coordinates: independent of URP render-target Y flip.
                // Two-pixel inside margin plus a soft inward falloff. Nothing reaches the centre.
                half edge=max(1-smoothstep(.15,.178,p.y),max(1-smoothstep(.085,.118,p.x),smoothstep(.882,.915,p.x)));
                half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);c.a*=edge*_Opacity*i.color.a;return c;
            }
            ENDHLSL
        }
    }
}
