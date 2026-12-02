Shader "DuskPatrol/VertexColor"
{
    Properties
    {
        _Emission ("Emission", Range(0,2)) = 0
        _ClipZ ("Clip Z (object space)", Float) = -1000
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Emission;
            float _ClipZ;

            struct Attributes
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
                float3 normal : TEXCOORD0;
                float3 objectPosition : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.normal = UnityObjectToWorldNormal(input.normal);
                output.objectPosition = input.vertex.xyz;
                return output;
            }

            fixed4 frag(Varyings input) : SV_Target
            {
                // Cockpit view: keep only the airframe in front of the eye point.
                clip(input.objectPosition.z - _ClipZ);
                float3 sunDirection = normalize(float3(-0.66,0.45,-0.59));
                float light = 0.45 + 0.55 * max(dot(normalize(input.normal), sunDirection), 0.0);
                return fixed4(input.color.rgb * (light + _Emission), 1.0);
            }
            ENDCG
        }
    }
}
