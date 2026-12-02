using UnityEngine;

/// <summary>
/// Sahne yardimcisi: dikey dunya egrilmesini (_CurveStrength, CurvedCode.cginc) sabit bir degere ayarlar.
/// Oyunda egrilmeyi BendController surer; o etkinken <see cref="Suppressed"/> true olur ve bu bilesen yazmaz.
/// </summary>
[ExecuteAlways]
public class WorldCurver : MonoBehaviour
{
	static readonly int CurveStrengthId = Shader.PropertyToID("_CurveStrength");

	/// <summary>Kirpma uzayi katsayisi (ofset = katsayi x uzaklik^2).</summary>
	[Range(-0.1f, 0.1f)]
	public float curveStrength = 0.01f;

	/// <summary>BendController etkinken true: kuresel egrilmeyi o yazar, WorldCurver yazmaz.</summary>
	public static bool Suppressed;

	void Update()
	{
		if (!Suppressed) Shader.SetGlobalFloat(CurveStrengthId, curveStrength);
	}
}
