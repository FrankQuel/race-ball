Shader "RaceBall/Course Sky"
{
    Properties
    {
        _Zenith("Zenith", Color) = (.025,.045,.13,1)
        _Horizon("Horizon", Color) = (.12,.34,.58,1)
        _Lower("Lower", Color) = (.02,.035,.07,1)
        _Mist("Mist", Color) = (.1,.15,.35,1)
        _Stars("Stars", Range(0,1)) = 0
        _Clouds("Clouds", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _Lower, _Mist;
                half _Stars, _Clouds;
            CBUFFER_END

            struct Vertex { float3 pos : POSITION; };
            struct Varying { float4 clip : SV_POSITION; float3 dir : TEXCOORD0; };

            Varying SkyVertex(Vertex input)
            {
                Varying output;
                output.clip = TransformObjectToHClip(input.pos);
                output.dir = input.pos;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(.1031,.11369));
                p += dot(p,p.yx+19.19);
                return frac(p.x*p.y*39.82);
            }

            float Noise(float2 p)
            {
                float2 cell=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(cell),Hash(cell+float2(1,0)),f.x),
                    lerp(Hash(cell+float2(0,1)),Hash(cell+1),f.x),f.y);
            }

            half4 SkyFragment(Varying input) : SV_Target
            {
                float3 dir = normalize(input.dir);
                float u = atan2(dir.z,dir.x) * .15915494;
                float v = asin(dir.y) * .31830989;
                float2 uv = float2(u,v);
                half3 sky = lerp(_Horizon.rgb, dir.y > 0 ? _Zenith.rgb : _Lower.rgb, pow(abs(dir.y),.6));
                float haze = pow(max(0,1-abs(dir.y+.08)),5);
                float clouds=Noise(uv*float2(22,38))+ .47*Noise(uv*float2(62,91))+.18*Noise(uv*float2(131,153));
                sky += _Mist.rgb * smoothstep(.75,1.19,clouds) * haze * _Clouds;

                float2 grid=uv*float2(580,310);
                float2 id=floor(grid);
                float star=(1-smoothstep(.035,.11,length(frac(grid)-.5))) * step(.985,Hash(id)) * _Stars;
                sky+=star*half3(1.12,1.2,1.4);
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
