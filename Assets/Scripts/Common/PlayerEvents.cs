using System;
using Bendrunner.Core.Chunks;
using UnityEngine;

namespace Bendrunner
{
    /// <summary>
    /// Oyuncunun "Obstacle" etiketli bir trigger'a girdigi anin olculeri (dunya koordinati). Sonucu (Crash/Stumble)
    /// burada verilmez: dinleyen StrikeClassifier'a ToStrikeInput ile verir.
    /// </summary>
    public struct ContactInfo
    {
        /// <summary>Oyuncu ayak noktasi: onceki karede (hareketten once) ve simdi.</summary>
        public Vector3 PrevPos;
        public Vector3 Pos;

        /// <summary>Kutuya ilk degme noktasi (PrevPos ile sonraki kayit arasinda ara degerleme).</summary>
        public Vector3 EntryPos;

        /// <summary>Degilen collider'in dunya kutusu (Tunnel'da tavan ya da yan duvar ayri kutudur).</summary>
        public Bounds Box;

        public ObstacleKind Kind;
        public byte Flags;
        public int ObstacleId;

        /// <summary>Engelin yanal hizi (m/sn, + sag; MovingBlock kayarken), oyuncunun yanal hizi.</summary>
        public float ObstacleLateralVelocity;
        public float PlayerLateralVelocity;

        public GameObject Obstacle;

        public StrikeInput ToStrikeInput(float radius, bool shieldActive)
        {
            return new StrikeInput
            {
                PrevZ = PrevPos.z,
                PlayerX = EntryPos.x,
                PlayerY = EntryPos.y,
                Radius = radius,
                BoxZMin = Box.min.z,
                BoxCenterX = Box.center.x,
                BoxHalfWidth = Box.extents.x,
                Kind = Kind,
                Flags = Flags,
                ShieldActive = shieldActive,
                PrevY = PrevPos.y,
                BoxYMax = Box.max.y
            };
        }
    }

    /// <summary>
    /// Oyuncu olaylari: yayinci (PlayerController) Raise* cagirir; gorsel/ses/HUD katmani abone olur.
    /// Sahne yeniden yuklenirken ya da testte ClearAll ile abonelikler temizlenir.
    /// </summary>
    public static class PlayerEvents
    {
        public static event Action Jumped;
        public static event Action Slid;
        public static event Action SlideEnded;
        public static event Action Landed;
        public static event Action Hit;

        /// <summary>Puf suzulme basladi / bitti (birakma, sure, egilme, inis, carpma ya da yeniden baslatma).</summary>
        public static event Action GlideStarted;
        public static event Action GlideEnded;

        /// <summary>Yeni serit indeksi 0..2.</summary>
        public static event Action<int> LaneChanged;

        /// <summary>
        /// Niyet (YALNIZ gorsel): parmak yatay kaydirirken esige varmadan once yon (-1 sol, +1 sag, 0 yok) ve
        /// esige yakinlik 0..1. Komut gelince ya da parmak kalkinca (0, 0) gelir. Fizik/serit degismez.
        /// </summary>
        public static event Action<int, float> LaneIntent;
        public static void RaiseLaneIntent(int dir, float amount01) => LaneIntent?.Invoke(dir, amount01);

        /// <summary>Oyuncu bir engel trigger'ina girdi (her giriste bir kez; CollisionDetection ile ayni fizik mesaji).</summary>
        public static event Action<ContactInfo> ObstacleContact;
        public static void RaiseObstacleContact(ContactInfo contact) => ObstacleContact?.Invoke(contact);

        /// <summary>Oyuncu bosluga dustu (y &lt; PlayerTuning.GapFallY); bulut agi onu ayni seritte geri firlatir.</summary>
        public static event Action GapFall;
        public static void RaiseGapFall() => GapFall?.Invoke();

        /// <summary>
        /// Birinci sersemleme: oyuncunun z'si ve o anki kosu hizi (m/sn). Haksizlik guvencesi buna baglanir:
        /// [pz, pz + v x ChaseTuning.ClearLeadSeconds] engelleri kirintiya doner, ChaseTuning.TelegraphSuppressSeconds yeni
        /// Drop telegraph'i yok (baglama: GameWiring ChaserDirector'u kurar, Clearer = WorldStreamer, SuppressTelegraphs = SkyDropDirector).
        /// </summary>
        public static event Action<float, float> StumbleStarted;
        public static void RaiseStumbleStarted(float playerZ, float speed) => StumbleStarted?.Invoke(playerZ, speed);

        /// <summary>Toparlanma bitti: ikinci hak geri geldi ("Shook him off!").</summary>
        public static event Action Recovered;
        public static void RaiseRecovered() => Recovered?.Invoke();

        /// <summary>Toparlanma surerken ikinci sersemleme: Grumbo yakaladi (Hit ve Collided'dan ONCE yayilir).</summary>
        public static event Action Caught;
        public static void RaiseCaught() => Caught?.Invoke();

        public static void RaiseGlideStarted() => GlideStarted?.Invoke();
        public static void RaiseGlideEnded() => GlideEnded?.Invoke();
        public static void RaiseJumped() => Jumped?.Invoke();
        public static void RaiseSlid() => Slid?.Invoke();
        public static void RaiseSlideEnded() => SlideEnded?.Invoke();
        public static void RaiseLanded() => Landed?.Invoke();
        public static void RaiseHit() => Hit?.Invoke();
        public static void RaiseLaneChanged(int lane) => LaneChanged?.Invoke(lane);

        public static void ClearAll()
        {
            Jumped = null;
            Slid = null;
            SlideEnded = null;
            Landed = null;
            Hit = null;
            GlideStarted = null;
            GlideEnded = null;
            LaneChanged = null;
            LaneIntent = null;
            ObstacleContact = null;
            GapFall = null;
            StumbleStarted = null;
            Recovered = null;
            Caught = null;
        }
    }
}
