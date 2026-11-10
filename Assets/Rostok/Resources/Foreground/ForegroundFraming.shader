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
            struct A { float4 positionOS:POSITION;float2 uv:TEXCOORD0;half4 color:COLOR;float4 tile:TEXCOORD1; };
            struct V { float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;half4 color:COLOR;float4 screen:TEXCOORD1;float4 tile:TEXCOORD2; };
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            half _Opacity;
            CBUFFER_END
            V vert(A i){V o;o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;o.color=i.color;o.tile=i.tile;o.screen=ComputeScreenPos(o.positionCS);return o;}
            half4 frag(V i):SV_Target
            {
                float2 p=i.color.rg; // Explicit viewport coordinates: independent of URP render-target Y flip.
                // Two-pixel inside margin plus a soft inward falloff. Nothing reaches the centre.
                half edge=max(max(1-smoothstep(.17,.248,p.y),smoothstep(.752,.83,p.y)),max(1-smoothstep(.15,.178,p.x),smoothstep(.822,.85,p.x)));
                half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);float4 gap=float4(p-i.tile.xy,i.tile.zw-p);gap.x=i.tile.x<.00001?1:gap.x;gap.y=i.tile.y<.00001?1:gap.y;gap.z=i.tile.z>.99999?1:gap.z;gap.w=i.tile.w>.99999?1:gap.w;half safe=smoothstep(0,.03,min(min(gap.x,gap.y),min(gap.z,gap.w)));c.a*=edge*safe*_Opacity*i.color.a;return c;
            }
            ENDHLSL
        }
    }
}
