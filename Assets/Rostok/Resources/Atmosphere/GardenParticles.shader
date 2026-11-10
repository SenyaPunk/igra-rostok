Shader "Rostok/GardenParticles" {
Properties { _BaseMap("Particle atlas",2D)="white"{} }
SubShader { Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
Pass { ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct A {float4 pos:POSITION;half4 color:COLOR;float3 uv:TEXCOORD0;};
struct V {float4 pos:SV_POSITION;half4 color:COLOR;float2 uv:TEXCOORD0;};
TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
V vert(A i){V o;o.pos=TransformObjectToHClip(i.pos.xyz);o.color=i.color;float t=clamp(floor(i.uv.z+.1),0,7);o.uv=(i.uv.xy+float2(fmod(t,4),1-floor(t/4)))/float2(4,2);return o;}
half4 frag(V i):SV_Target{half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);c*=i.color;return c;}
ENDHLSL
}}}