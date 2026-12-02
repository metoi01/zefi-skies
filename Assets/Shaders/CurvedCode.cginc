// Dunya egrilmesi (Zefi Skies). Kirpma uzayinda uzakligin karesiyle buyuyen ofset:
//   y -= _CurveStrength x d^2 (asagi egrilme), x += _CurveX x d^2 (yana kivrim).
// Yakin cisimler duz kalir, uzak yol asagi ve yana kivrilir. Kuresel degiskenleri BendController (oyunda)
// ya da WorldCurver (eski sahne yardimcisi) yazar; CPU tarafi esi: Bendrunner.Render.BendMath.

#include "UnityCG.cginc"

#ifndef BENDRUNNER_CURVE_FUNCS
#define BENDRUNNER_CURVE_FUNCS

float _CurveStrength;
float _CurveX;

float4 BendrunnerCurveClip(float4 clipPos)
{
	float depth = UNITY_Z_0_FAR_FROM_CLIPSPACE(clipPos.z);
	float depthSq = depth * depth;
	clipPos.y -= _CurveStrength * depthSq * _ProjectionParams.x;
	clipPos.x += _CurveX * depthSq;
	return clipPos;
}

#endif

// Kendi vert/frag'ini yazan shader'lar (PixelToon ailesi) yalniz BendrunnerCurveClip'i ister:
// include'dan once BENDRUNNER_CURVE_ONLY tanimlar. Asagidaki basit gecis Unlit/CurvedUnlit icindir:
// doku x kose rengi, sis, egrilme.
#ifndef BENDRUNNER_CURVE_ONLY

sampler2D _MainTex;
float4 _MainTex_ST;

struct CurvedUnlitInput
{
	float4 position : POSITION;
	float2 texcoord : TEXCOORD0;
	float4 tint : COLOR;
};

struct CurvedUnlitVaryings
{
	float4 clipPos : SV_POSITION;
	float2 texcoord : TEXCOORD0;
	float4 tint : TEXCOORD1;
	UNITY_FOG_COORDS(2)
};

CurvedUnlitVaryings CurvedUnlitVert(CurvedUnlitInput input)
{
	CurvedUnlitVaryings output;
	output.clipPos = BendrunnerCurveClip(UnityObjectToClipPos(input.position));
	output.texcoord = TRANSFORM_TEX(input.texcoord, _MainTex);
	output.tint = input.tint;
	UNITY_TRANSFER_FOG(output, output.clipPos);
	return output;
}

fixed4 CurvedUnlitFrag(CurvedUnlitVaryings input) : SV_Target
{
	fixed4 color = tex2D(_MainTex, input.texcoord) * input.tint;
	UNITY_APPLY_FOG(input.fogCoord, color);
	return color;
}

#endif
