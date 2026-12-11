// Three latitude-longitude panoramas in one skybox: A and B cross-fade with the time of day (_Blend), and a storm sky
// (C) fades in over both (_Storm). Each has its own exposure and rotation. Used by SyntyGame.World.SkyCycle.
// Sampling is at mip 0 (the panoramas are imported without mipmaps), so there's no seam where longitude wraps.
Shader "SyntyGame/SkyBlend"
{
    Properties
    {
        _TexA ("Sky A (360 panorama)", 2D) = "grey" {}
        _ExpA ("Exposure A", Float) = 1
        _RotA ("Rotation A", Range(0, 360)) = 0
        _TexB ("Sky B (360 panorama)", 2D) = "grey" {}
        _ExpB ("Exposure B", Float) = 1
        _RotB ("Rotation B", Range(0, 360)) = 0
        _Blend ("A to B", Range(0, 1)) = 0
        _TexC ("Storm sky (360 panorama)", 2D) = "grey" {}
        _ExpC ("Exposure storm", Float) = 1
        _RotC ("Rotation storm", Range(0, 360)) = 0
        _Storm ("Storm", Range(0, 1)) = 0
        _Tint ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _TexA, _TexB, _TexC;
            float _ExpA, _ExpB, _ExpC, _RotA, _RotB, _RotC, _Blend, _Storm;
            half4 _Tint;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float2 Radial (float3 d, float rotDeg)
            {
                float r = radians(rotDeg);
                float s = sin(r), c = cos(r);
                d = normalize(float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z));
                float lat = acos(clamp(d.y, -1.0, 1.0));
                float lon = atan2(d.z, d.x);
                return float2(0.5, 1.0) - float2(lon, lat) * float2(0.5 / UNITY_PI, 1.0 / UNITY_PI);
            }

            half3 Pano (sampler2D t, float3 d, float rot, float e)
            {
                return tex2Dlod(t, float4(Radial(d, rot), 0, 0)).rgb * e;
            }

            half4 frag (v2f i) : SV_Target
            {
                half3 col = lerp(Pano(_TexA, i.dir, _RotA, _ExpA), Pano(_TexB, i.dir, _RotB, _ExpB), _Blend);
                if (_Storm > 0.001) col = lerp(col, Pano(_TexC, i.dir, _RotC, _ExpC), _Storm);
                return half4(col * _Tint.rgb, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
