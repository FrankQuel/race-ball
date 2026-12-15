Shader "RaceBall/Magma Surface"
{
    Properties
    {
        [HDR] _Core("Molten Core", Color) = (1.6,.25,.018,1)
        _Crust("Cooling Crust", Color) = (.22,.025,.014,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Core, _Crust;
            CBUFFER_END
            struct Vertex { float3 pos : POSITION; };
            struct Varying { float4 clip : SV_POSITION; float2 plane : TEXCOORD0; half fog : TEXCOORD1; };
            Varying Vert(Vertex input)
            {
                Varying output;
                output.clip = TransformObjectToHClip(input.pos);
                output.plane = TransformObjectToWorld(input.pos).xz;
                output.fog = ComputeFogFactor(output.clip.z);
                return output;
            }
            half4 Frag(Varying input) : SV_Target
            {
                float2 p = input.plane * .17;
                float t = _Time.y * .32;
                float waves = sin(p.x+sin(p.y*.7-t)*1.65)
                            + sin(p.y*1.15-p.x*.55+t)*.8
                            + sin(p.y*2.6+p.x*.71+t*1.25)*.22;
                float vein = pow(1-saturate(abs(waves)*1.42),3.2);
                return half4(MixFog(lerp(_Crust.rgb, _Core.rgb, vein),input.fog),1);
            }
            ENDHLSL
        }
    }
}

