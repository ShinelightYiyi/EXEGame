Shader "Neon/Ink"
{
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
            struct In { float4 position : POSITION; float4 tint : COLOR; };
            float4 _Wave, _Tone;
            struct Out { float4 clip : SV_POSITION; half4 tint : COLOR; float3 plane : TEXCOORD0; };
            Out Vert(In v)
            {
                Out o;
                o.plane = v.position.xyz * float3(1,-1,1);
                v.position.z=0;
                o.clip = TransformObjectToHClip(v.position.xyz);
                o.tint = v.tint;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb = SRGBToLinear(o.tint.rgb);
                #endif
                return o;
            }
            half4 Frag(Out v) : SV_Target
            {
                if(v.plane.z < .1) return v.tint;
                // The pulse blends over the scene and fades out before the HUD.
                float2 p=v.plane.xy;
                float band=smoothstep(149,225,p.y)*(1-smoothstep(612,688,p.y));
                float2 uv=(p-float2(800,413))/float2(803,340);
                float edge=smoothstep(.36,1.64,dot(uv,uv));
                float radius=length((p-_Wave.xy)*float2(1,1.43));
                float wave=1-smoothstep(1,13,abs(radius-26-_Wave.z*310));
                float light=(.39*wave+.115*(1-smoothstep(0,228,radius)))*_Wave.w;
                float shade=edge*(.11+.24*_Wave.w);
                float3 tint=lerp(float3(.034,.064,.096),_Tone.rgb,light/max(.0001,shade+light));
                return half4(tint,saturate((shade+light)*_Tone.w*band));
            }
            ENDHLSL
        }
    }
}
