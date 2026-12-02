// Dokulu, kose renkli, isiksiz ve dunya egrilmesine uyan basit malzeme (PixelToon bulunamazsa yedek; WorldMaterials).
Shader "Unlit/CurvedUnlit"
{
	Properties
	{
		_MainTex ("Texture", 2D) = "white" {}
	}
	SubShader
	{
		Tags { "RenderType" = "Opaque" }
		LOD 100

		Pass
		{
			CGPROGRAM
			#pragma vertex CurvedUnlitVert
			#pragma fragment CurvedUnlitFrag
			#pragma multi_compile_fog
			#include "CurvedCode.cginc"
			ENDCG
		}
	}
}
