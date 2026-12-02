// Bendrunner "pikselimsi 3D" toon shader'i, KONTURSUZ surum (built-in RP, WebGL 2).
// Bendrunner/PixelToon'un TOON pasi aynen (3 bant, Bayer dither, CurvedCode.cginc egrilmesi: _CurveStrength + _CurveX);
// OUTLINE pasi YOK. Kontursuz nesne (yol kenari dekoru, ileride yol/ada) tek pasla, nesne basina 1 draw call cizer.
// Neden ayri shader: PixelToon'daki OUTLINE pasinin LightMode etiketi yok; Material.SetShaderPassEnabled("OUTLINE", false)
// etiketle eslestigi icin hicbir sey kapatmaz, _OutlineWidth = 0 ise pasi kapatmaz (ucgenleri tek noktaya indirir ama cizer).
// Renkli yol (RoadTint): kose alfasi < 255 olan koseler (yalniz yol mesh'i: 254 yuzey, 253 kenar, 252 alt kesit) kuresel
// _RoadHue0..3 pastel tonlarina, dunya z'sine bagli 6 m'lik bantlarla karisir; agirlik goz uzakligindan (yuzey yakinda 0)
// ve Bayer ile 3 basamaga kirpilir. Alfa 255 (diger tum Plain nesneler) ya da _RoadTint.w = 0: degisiklik yok.
// Tek pass, ek kose/malzeme yok. CPU esi: Bendrunner.Theme.RoadTint.Evaluate.
Shader "Bendrunner/PixelToonPlain"
{
	Properties
	{
		_BaseColor ("Base (isik)", Color) = (1, 0.761, 0.604, 1)
		_ShadeMid ("Orta golge", Color) = (0.851, 0.722, 0.627, 1)
		_ShadeDark ("Koyu golge", Color) = (0.290, 0.247, 0.400, 1)
		_DitherAmount ("Dither", Range(0, 1)) = 0.5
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
			float4 _RoadHue0, _RoadHue1, _RoadHue2, _RoadHue3;
			float4 _RoadTint;   // x uzak baslangic (m), y 1 / uzak aralik, z 1 / bant boyu, w acik (0/1)
			float4 _RoadTintW;  // x yuzey uzak, y kenar yakin, z kenar uzak, w alt kesit uzak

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
				float2 tint : TEXCOORD2; // x ham agirlik, y dunya z
			};

			v2f vert(appdata v)
			{
				v2f o;
				float4 clip = UnityObjectToClipPos(v.vertex);
				o.pos = BendrunnerCurveClip(clip);
				o.worldNormal = UnityObjectToWorldNormal(v.normal);
				o.color = v.color;

				float code = floor((1.0 - v.color.a) * 255.0 + 0.5); // 0 yok, 1 yuzey, 2 kenar, 3 alt
				float far = saturate((clip.w - _RoadTint.x) * _RoadTint.y); // clip.w = goz uzakligi (perspektif)
				float w = code == 1.0 ? far * _RoadTintW.x
				        : code == 2.0 ? lerp(_RoadTintW.y, _RoadTintW.z, far)
				        : code == 3.0 ? far * _RoadTintW.w : 0.0;
				o.tint = float2(w * _RoadTint.w, mul(unity_ObjectToWorld, v.vertex).z);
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
				float4 vcol = i.color;
				if (i.tint.x > 0.0)
				{
					// Basamakli agirlik (piksel stili): floor(w * 3 + bayer) / 3; bant = floor(z / 6 m) mod 4.
					float tw = saturate(floor(i.tint.x * 3.0 + threshold) / 3.0);
					float band = fmod(floor(i.tint.y * _RoadTint.z), 4.0);
					band = band < 0.0 ? band + 4.0 : band;
					float4 hue = band < 0.5 ? _RoadHue0 : (band < 1.5 ? _RoadHue1 : (band < 2.5 ? _RoadHue2 : _RoadHue3));
					vcol.rgb = lerp(vcol.rgb, hue.rgb, tw * hue.a);
				}
				col *= lerp(fixed4(1, 1, 1, 1), vcol, _UseVertexColor);
				col.a = 1;
				return col;
			}
			ENDCG
		}
	}
	Fallback Off
}
