Shader "Neon/Stamp"
{
    Properties { _MainTex ("Sprite", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            ZWrite Off Cull Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct In { float4 position:POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; };
            struct Out { float4 clip:SV_POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; };
            Out Vert(In v)
            {
                Out o;
                o.clip=TransformObjectToHClip(v.position.xyz);
                o.tint=v.tint; o.uv=v.uv;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb=SRGBToLinear(o.tint.rgb);
                #endif
                return o;
            }
            half4 Frag(Out v) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,v.uv)*v.tint;
            }
            ENDHLSL
        }
    }
}
