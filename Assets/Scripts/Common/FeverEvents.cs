using System;
using UnityEngine;

namespace Bendrunner
{
    /// <summary>
    /// Fever Boost olaylari (PlayerEvents deseni). Yayinci: RunSession (Flow/Fever cekirdegi) ve FeverBoost (bump).
    /// Ses ve sahne baglamasi abonelerin isidir (ornegin AudioDirector.PlayFever*); burada ses yok.
    /// Sahne yeniden yuklenirken ya da testte ClearAll ile abonelikler temizlenir.
    /// </summary>
    public static class FeverEvents
    {
        /// <summary>Flow doldu, Fever basladi (seviye; her zaman 1).</summary>
        public static event Action<int> FeverStarted;

        /// <summary>
        /// Fever'da gosterge yeniden doldu ("boost katlandi"): yeni seviye 2..3. Seviye 3'te yeniden dolumda da 3 ile
        /// yayilir (sure yenilendi + sabit bonus).
        /// </summary>
        public static event Action<int> FeverLevelUp;

        /// <summary>Fever suresi kosu icinde doldu (olumde / yeniden baslamada YAYILMAZ; FeverBridge ses kuraliyla ayni).</summary>
        public static event Action FeverEnded;

        /// <summary>Fever dokunulmazligi bir engel temasini yuttu (dunya konumu): yumusak geri bildirim, ceza yok.</summary>
        public static event Action<Vector3> Bumped;

        public static void RaiseFeverStarted(int level) => FeverStarted?.Invoke(level);
        public static void RaiseFeverLevelUp(int level) => FeverLevelUp?.Invoke(level);
        public static void RaiseFeverEnded() => FeverEnded?.Invoke();
        public static void RaiseBumped(Vector3 pos) => Bumped?.Invoke(pos);

        public static void ClearAll()
        {
            FeverStarted = null;
            FeverLevelUp = null;
            FeverEnded = null;
            Bumped = null;
        }
    }
}
