// Bendrunner "pikselimsi 3D" toon shader'i (built-in RP, WebGL 2).
// Pas 1: isiksiz govde, N.L ile 3 bant (isik / orta / koyu), bant sinirinda
//        4x4 Bayer dither (ic RT pikselinde sabit, kaymaz).
// Pas 2: ters kabuk kontur (Cull Front), kirpma uzayinda ~_OutlineWidth ic piksel.
// Iki pas da CurvedCode.cginc egrilmesini (_CurveStrength + _CurveX) uygular.
Shader "Bendrunner/PixelToon"
{
	Properties
	{
		_BaseColor ("Base (isik)", Color) = (1, 0.761, 0.604, 1)
		_ShadeMid ("Orta golge", Color) = (0.851, 0.722, 0.627, 1)
		_ShadeDark ("Koyu golge", Color) = (0.290, 0.247, 0.400, 1)
		_DitherAmount ("Dither", Range(0, 1)) = 0.5
		_OutlineColor ("Kontur", Color) = (0.169, 0.137, 0.251, 1) // Palette.Ink #2B2340
		_OutlineWidth ("Kontur (ic piksel)", Float) = 1
		[Toggle] _UseVertexColor ("Kose rengi", Float) = 0
	}

	SubShader
	{
		Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
		LOD 100

		Pass
		{
			Name "TOON"
			Cull Back

			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#define BENDRUNNER_CURVE_ONLY
			#include "CurvedCode.cginc"

			fixed4 _BaseColor;
			fixed4 _ShadeMid;
			fixed4 _ShadeDark;
			float _DitherAmount;
			float _UseVertexColor;
			float4 _ToonLightDir;

			struct appdata
			{
				float4 vertex : POSITION;
				float3 normal : NORMAL;
				float4 color : COLOR;
			};

			struct v2f
			{
				float4 pos : SV_POSITION;
				float3 worldNormal : TEXCOORD0;
				float4 color : TEXCOORD1;
			};

			v2f vert(appdata v)
			{
				v2f o;
				o.pos = BendrunnerCurveClip(UnityObjectToClipPos(v.vertex));
				o.worldNormal = UnityObjectToWorldNormal(v.normal);
				o.color = v.color;
				return o;
			}

			// 4x4 Bayer esikleri (0..1). WebGL 2 (GLSL ES 3.0) dinamik indeksi destekler.
			static const float kBayer[16] =
			{
				 0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
				12.0 / 16.0,  4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
				 3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
				15.0 / 16.0,  7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
			};

			#define BAND_HI 0.6
			#define BAND_LO 0.25
			#define BAND_DITHER 0.06

			// Sinirin +-BAND_DITHER araliginda N.L'yi Bayer esigiyle bir uca iter.
			// _DitherAmount = 0: keskin sinir; 1: araligin tamami desenli.
			float DitherNdl(float ndl, float edge, float threshold)
			{
				float halfWidth = BAND_DITHER * _DitherAmount;
				float d = ndl - edge;
				if (abs(d) < halfWidth)
				{
					float t = (d + halfWidth) / (2.0 * halfWidth); // 0..1 sinir boyunca
					return (t > threshold) ? edge + 0.001 : edge - 0.001;
				}
				return ndl;
			}

			fixed4 frag(v2f i) : SV_Target
			{
				float3 L = _ToonLightDir.xyz;
				L = dot(L, L) > 1e-6 ? normalize(L) : normalize(float3(0.4, 0.8, -0.3));
				float ndl = dot(normalize(i.worldNormal), L);

				// SV_Position.xy = ic RT pikseli; desen ekranda sabit kalir.
				uint2 p = uint2(i.pos.xy) & 3u;
				float threshold = kBayer[p.y * 4u + p.x];

				ndl = DitherNdl(ndl, BAND_HI, threshold);
				ndl = DitherNdl(ndl, BAND_LO, threshold);

				fixed4 col = ndl > BAND_HI ? _BaseColor : (ndl > BAND_LO ? _ShadeMid : _ShadeDark);
				col *= lerp(fixed4(1, 1, 1, 1), i.color, _UseVertexColor);
				col.a = 1;
				return col;
			}
			ENDCG
		}

		Pass
		{
			Name "OUTLINE"
			Cull Front

			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#define BENDRUNNER_CURVE_ONLY
			#include "CurvedCode.cginc"

			fixed4 _OutlineColor;
			float _OutlineWidth;

			struct appdata
			{
				float4 vertex : POSITION;
				float3 normal : NORMAL;
			};

			struct v2f
			{
				float4 pos : SV_POSITION;
			};

			v2f vert(appdata v)
			{
				v2f o;
				float4 clip = BendrunnerCurveClip(UnityObjectToClipPos(v.vertex));

				// Sisirme yonu: normal + nesne merkezinden koseye yon. Kure gibi yumusak
				// normallerde yine normal olur; kup gibi sert kenarlarda koseler disari
				// itildigi icin kabuk kopmaz (yalniz normal kullanilinca kup kenarinda bosluk kaliyordu).
				float3 worldNormal = UnityObjectToWorldNormal(v.normal);
				float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
				float3 fromCenter = worldPos - unity_ObjectToWorld._m03_m13_m23;
				float lc = length(fromCenter);
				float3 dir = worldNormal + (lc > 1e-5 ? fromCenter / lc : float3(0, 0, 0));
				float2 n = mul((float3x3)UNITY_MATRIX_VP, dir).xy;
				float len = length(n);
				n = len > 1e-5 ? n / len : float2(0, 0);

				// 1 ic piksel = NDC'de 2 / hedef boyutu; w ile carpinca bolmeden sonra sabit kalir.
				// _ScreenParams.xy kamera RT'ye cizerken RT boyutudur.
				float2 pixelNdc = 2.0 / _ScreenParams.xy;
				clip.xy += n * pixelNdc * _OutlineWidth * clip.w;
				// Kontursuz malzeme (yol, ada): ucgenleri tek noktaya indir, hic cizilmesin.
				// Yoksa egrilmeyle katlanan arka yuzler murekkep rengine boyanir.
				o.pos = _OutlineWidth > 0.0 ? clip : float4(0, 0, 0, 1);
				return o;
			}

			fixed4 frag(v2f i) : SV_Target
			{
				return fixed4(_OutlineColor.rgb, 1);
			}
			ENDCG
		}
	}
	Fallback Off
}
