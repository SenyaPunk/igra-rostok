Shader "Rostok/DistantBackdrop"
{
    Properties { _BaseMap("Painted distant garden",2D)="white"{} _FocusGrade("Room focus: desaturation, brightness, cool tint",Vector)=(0,1,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            half4 _FocusGrade;
            CBUFFER_END
            V vert(A i){V o;o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;return o;}
            half4 frag(V i):SV_Target
            {
                half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                half gray=dot(c.rgb,half3(.2126,.7152,.0722));
                c.rgb=lerp(c.rgb,gray.xxx,.08h);
                c.rgb=(c.rgb-.5h)*.94h+.5h;
                // Neutral upper-sky lift, confined to the picture behind all room geometry.
                c.rgb=lerp(c.rgb,half3(1,1,1),smoothstep(.58,1.0,i.uv.y)*.035h);
                gray=dot(c.rgb,half3(.2126,.7152,.0722));
                c.rgb=lerp(c.rgb,gray.xxx,_FocusGrade.x)*_FocusGrade.y;
                c.rgb*=lerp(half3(1,1,1),half3(.95h,.985h,1),_FocusGrade.z);
                return c;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex depthVert
            #pragma fragment depthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 depthVert(float4 positionOS:POSITION):SV_POSITION{return TransformObjectToHClip(positionOS.xyz);}
            half4 depthFrag():SV_TARGET{return 0;}
            ENDHLSL
        }
    }
}
