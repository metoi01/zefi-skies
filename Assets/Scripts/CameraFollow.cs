using Bendrunner;
using Bendrunner.Core.Motion;
using UnityEngine;

/// <summary>
/// Saf kamera takip hesabi. Yatay: kamera x = taban + followX x oyuncu x + ON PAY. On pay bir yayla
/// followX x LeadFraction x (hedef x - oyuncu x) degerine cekilir: komut aninda hedef pay kalan yolun %30'u
/// kadar onde, oyuncu vardikca sifira iner. Boylece kamera serit degisiminde oyuncudan ONDE gider, sonra oturur.
/// (Tum kamera x'ini yaya baglamak gecikme yaratiyordu: olculen on pay ~0; yay yalniz on payi tasir.)
/// </summary>
public static class CameraFollowMath
{
    /// <summary>On-takip orani: kalan serit yolunun bu kadari kadar onden.</summary>
    public const float LeadFraction = 0.3f;

    // His: "cevik, niyeti okuyan" -> Feel.words("snappy, tight"): m 1, f 3,78 Hz, zeta 0,83.
    // Olcum (tek kaydirma, followX 0,75): on pay tepesi ~0,49 m (~0,1 sn), kamera son konumu ~%3,6 asip oturur.
    public const float Mass = 1f;
    public const float Stiffness = 563.8f;
    public const float Damping = 39.65f;

    /// <summary>On payin hedefi (m): followX x LeadFraction x (hedef x - oyuncu x).</summary>
    public static float LeadTarget(float playerX, float targetX, float followX)
    {
        return followX * LeadFraction * (targetX - playerX);
    }

    /// <summary>Kamera x'i = taban + followX x oyuncu x + on pay.</summary>
    public static float CameraX(float baseX, float playerX, float followX, float lead)
    {
        return baseX + followX * playerX + lead;
    }

    public static Spring CreateLeadSpring()
    {
        return new Spring(Mass, Stiffness, Damping, 0f);
    }
}

public class CameraFollow : MonoBehaviour
{
    public Transform target;

    /// <summary>
    /// Kamera x'inin oyuncu x'ini izleme orani (0 = sabit, eski davranis). Serit degisiminde
    /// yayli bir on payla onden gider (CameraFollowMath); ReducedMotion'da on pay yok: dogrudan oran.
    /// </summary>
    [Range(0f, 1f)] public float followX;

    /// <summary>Kamera y'sinin oyuncunun zeminden yuksekligini izleme orani (yuksek ziplamada Pufo kadrajda kalir).</summary>
    [Range(0f, 1f)] public float followY;

    /// <summary>followY icin zemin (oyuncunun ayakta y'si).</summary>
    public float groundY;

    /// <summary>Bu yukseklige kadar (normal ziplama) kamera y'si sabit; ustu followY oraniyla izlenir.</summary>
    public float followYAbove = 2f;

    /// <summary>On-takip icin serit hedefi kaynagi; bos ise sahnede aranir (yoksa on pay 0).</summary>
    public PlayerController lane;

    /// <summary>
    /// Oyuncunun zemini (ayak y'si; vagon guvertesinde groundY + 2,5). lane varsa her kare lane.FloorY'den okunur;
    /// yoksa disaridan yazilir. Kamera y tabani zeminin taban ustu yuksekligi kadar yukselir: His "sakin, agir" = SoftSlowHeavy
    /// (m 3, k 224, c 45; 1,37 Hz, zeta 0,87: guverteye ~1 sn'de asmasiz oturur). Hareketi azalt: dogrudan.
    /// </summary>
    public float SurfaceY;

    private Vector3 _offset;
    private float _baseX;
    private float _baseY;
    private readonly Spring _lead = CameraFollowMath.CreateLeadSpring();
    private readonly Spring _rise = SpringPresets.Create(SpringPreset.SoftSlowHeavy);

    /// <summary>Su anki zemin yukselmesi (m; yayli): kamera y tabaninin _baseY ustu.</summary>
    public float Rise => _rise.Value;

    /// <summary>Su anki yatay on pay (m).</summary>
    public float Lead => _lead.Value;

    void Start()
    {
        _offset = transform.position - target.position;
        _baseX = transform.position.x;
        _baseY = transform.position.y;
        if (lane == null) lane = FindFirstObjectByType<PlayerController>();
        SurfaceY = lane != null ? lane.FloorY : groundY;
        _rise.Snap(SurfaceRise());
    }

    void OnEnable() { GameLogic.OnGameReset += ResetLead; }
    void OnDisable() { GameLogic.OnGameReset -= ResetLead; }

    // Yeniden baslatmada oyuncu isinlanir: on pay sifirdan.
    private void ResetLead()
    {
        _lead.Snap(0f);
        _rise.Snap(0f);
    }

    // Zeminin sahne tabani ustundeki yuksekligi: oyuncu varsa kendi tabanina (lane.groundY) gore, yoksa groundY'ye gore.
    private float SurfaceRise()
    {
        return SurfaceY - (lane != null ? lane.groundY : groundY);
    }

    // LateUpdate: oyuncu Update'te hareket ettikten sonra (ayni karede, titreme yok).
    void LateUpdate()
    {
        float px = target.position.x;
        if (MotionSettings.ReducedMotion || lane == null)
        {
            // Hareketi azalt: gorsel on pay yok, kamera oyuncuyu dogrudan izler (kontrol fizigi ayni).
            _lead.Snap(0f);
        }
        else
        {
            _lead.Step(CameraFollowMath.LeadTarget(px, lane.LaneTargetX, followX), Time.deltaTime);
        }
        float x = CameraFollowMath.CameraX(_baseX, px, followX, _lead.Value);
        if (lane != null) SurfaceY = lane.FloorY;
        float rise = SurfaceRise();
        if (MotionSettings.ReducedMotion) _rise.Snap(rise);
        else _rise.Step(rise, Time.deltaTime);
        // Ziplama izlemesi yayli zemine gore: guverte ucunda zemin aniden dusse de kamera y'si surekli kalir.
        float floor = groundY + _rise.Value;
        float y = _baseY + _rise.Value + Mathf.Max(0f, target.position.y - floor - followYAbove) * followY;
        transform.position = new Vector3(x, y, _offset.z + target.position.z);
    }
}
