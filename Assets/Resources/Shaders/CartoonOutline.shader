// A cartoon outline: draws the mesh's back faces pushed out along their normals in one flat
// color, so a dark rim shows around the silhouette (the "inverted hull" trick). Added as an extra
// material on a renderer (CatOutline), so it follows a skinned mesh's animation for free.
// _Width is in meters, the same whatever the mesh's own scale. Loaded from Resources, which is
// what gets it into builds.
Shader "Friendslop/CartoonOutline"
{
    Properties
    {
        _Color ("Color", Color) = (0.09, 0.06, 0.05, 1)
        _Width ("Width (meters)", Float) = 0.012
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" }
        Pass
        {
            Cull Front
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Width;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 normal = normalize(UnityObjectToWorldNormal(v.normal));
                o.pos = mul(UNITY_MATRIX_VP, float4(world + normal * _Width, 1.0));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                return _Color;
            }
            ENDCG
        }
    }
}
