Shader "Rostok/CanalWater"
{
    Properties { _BaseColor("Цвет",Color)=(0.17,0.48,0.53,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 vertex:POSITION; }; struct V { float4 p:SV_POSITION;float3 world:TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial) half4 _BaseColor; CBUFFER_END
            V vert(A v) { V o;o.world=TransformObjectToWorld(v.vertex.xyz);o.p=TransformWorldToHClip(o.world);return o; }
            half4 frag(V i):SV_Target {float ripple=sin(i.world.x*4.4+i.world.z*9-_Time.y*1.5)*sin(i.world.x*1.3-i.world.z*5+_Time.y*.7);float glint=pow(saturate(ripple),10);return half4(_BaseColor.rgb+glint*.16+ripple*.025,1);}
            ENDHLSL
        }
    }
}
