// Paints the buildings, parks and streets of a walk. Bricks, boards, rooms behind windows and dirt are worked out here, so there are no pictures of them.
// See WalkPainter.cs, and walk/models/pack.py for the numbers of a look.
Shader "Tycoon/WalkCity"
{
    SubShader
    {
        Pass
        {
            Cull Off
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Place
            #pragma fragment Color
            #include "Assets/App/WalkCity.cginc"
            ENDCG
        }
        Pass
        {
            Cull Off
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #define SEES_THROUGH 1
            #pragma vertex Place
            #pragma fragment Color
            #include "Assets/App/WalkCity.cginc"
            ENDCG
        }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex PlaceDeep
            #pragma fragment KeepDepth
            #include "Assets/App/WalkCity.cginc"
            ENDCG
        }
    }
}
