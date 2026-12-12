Shader "Hidden/CreatureManager/Blinding"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            sampler2D _CameraDepthNormalsTexture;
            float4 _PlayerAndRadius;
            float4 _View; // frustum half-width and height at unit depth, opacity, depth far plane (0 if unavailable)

            half4 frag(v2f_img i) : SV_Target
            {
                half4 scene = tex2D(_MainTex, i.uv);
                float2 uv = i.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) uv.y = 1.0 - uv.y;
                #endif
                float2 screen = uv * 2.0 - 1.0;
                float vignette = smoothstep(0.13, 1.32, dot(screen, screen));
                // Third-person zoom changes camera depth, not the player's sight radius.
                float farFog = 0;
                if (_View.w > 0.0)
                {
                    float depth = DecodeFloatRG(tex2D(_CameraDepthNormalsTexture, uv).zw);
                    float3 pos = float3(screen * _View.xy, 1.0) * (depth * _View.w);
                    float radius = _PlayerAndRadius.w;
                    float range = distance(pos, _PlayerAndRadius.xyz);
                    // Empty depth (including the sky) cannot reveal distant particles.
                    farFog = depth <= 0.0 || depth >= 1.0 ? 1.0 : smoothstep(radius * 0.75, radius, range);
                }

                float weight = _View.z * lerp(vignette * 0.84, 1.0, farFog);
                half3 haze = lerp(half3(0.043,0.066,0.104), half3(0.007,0.011,0.021), vignette);
                #ifndef UNITY_COLORSPACE_GAMMA
                haze = GammaToLinearSpace(haze);
                #endif
                return half4(weight >= 1.0 ? haze : lerp(scene.rgb, haze, weight), scene.a);
            }
            ENDCG
        }
    }
}
