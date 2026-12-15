// Writes only depth, for a card of a world-space panel (PanelDepth.cs, #283): a quad with the card's round corners cut away. UI Toolkit
// panels write no depth, so without it a window drawn later covers one in front of it where the two cross. The quad covers exactly the
// card's pixels, and writes there the depth of a parallel plane behind the card, so what lies on the panel passes the depth test.
Shader "XR Claw/Panel Depth"
{
    Properties
    {
        _Size ("Card size in panel pixels", Vector) = (100, 100, 0, 0)
        _Radius ("Corner radius in panel pixels", Float) = 0
        _Behind ("Distance of the plane behind the card in meters", Float) = 0.004
    }
    SubShader
    {
        // Drawn with the opaque geometry, so it is in the depth buffer before any window's panel (the transparent queue) is drawn.
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "PanelDepth"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Size;
                float _Radius;
                float _Behind;
            CBUFFER_END

            struct Attributes
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(world);
                // Where this eye's ray through the vertex meets the plane behind the card; a grazing ray goes at most 20 times as far.
                float3 ray = normalize(world - GetCameraPositionWS());
                float3 normal = normalize(TransformObjectToWorldDir(float3(0, 0, 1)));
                float4 behind = TransformWorldToHClip(world + ray * (_Behind / max(abs(dot(ray, normal)), 0.05)));
                output.position.z = behind.z / behind.w * output.position.w;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // The distance outside the rounded rectangle, in panel pixels; outside it, no depth.
                float2 half_size = _Size.xy * 0.5;
                float2 q = abs(input.uv - 0.5) * _Size.xy - (half_size - _Radius);
                clip(_Radius - length(max(q, 0)));
                return 0;
            }
            ENDHLSL
        }
    }
}
