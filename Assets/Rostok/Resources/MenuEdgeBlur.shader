Shader "Hidden/Rostok/MenuEdgeBlur"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Soft RGB edges"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _MenuEdgeParams; // blur pixels, RGB separation pixels, sharp inner rectangle, strength
            float4 _MenuEdgePixelSize; // output texel XY, aspect; same apparent radius at every render scale

            half3 Spectral(float2 uv, float2 split)
            {
                return half3(
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + split).r,
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).g,
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - split).b);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 original = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float2 border = smoothstep(_MenuEdgeParams.z, 1.0, abs(uv - .5) * 2.0);
                float weight = 1.0 - (1.0 - border.x) * (1.0 - border.y);
                // The whole central rectangle is an exact passthrough, including the robot and signs.
                [branch] if (weight < .0001) return original;
                float2 pixel = _MenuEdgePixelSize.xy;
                float2 radial = normalize((uv - .5) * float2(_MenuEdgePixelSize.z, 1.0));
                float2 split = radial * pixel * (_MenuEdgeParams.y * weight);
                float2 radius = pixel * (_MenuEdgeParams.x * weight);
                half3 blurred = Spectral(uv, split) * .28h;
                blurred += Spectral(uv + float2(radius.x, 0), split) * .18h;
                blurred += Spectral(uv - float2(radius.x, 0), split) * .18h;
                blurred += Spectral(uv + float2(0, radius.y), split) * .18h;
                blurred += Spectral(uv - float2(0, radius.y), split) * .18h;
                return half4(lerp(original.rgb, blurred, weight * _MenuEdgeParams.w), original.a);
            }
            ENDHLSL
        }
    }
}
