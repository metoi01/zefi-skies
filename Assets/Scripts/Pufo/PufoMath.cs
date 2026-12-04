using UnityEngine;
using Bendrunner.Core.Motion;

namespace Bendrunner.Pufo
{
    /// <summary>
    /// Pufo icin saf hesaplar (sahne gerektirmez, EditMode'da test edilir).
    /// Sureler burada yok: yalnizca hacim korunumu, adim ritmi ve yay darbesi.
    /// </summary>
    public static class PufoMath
    {
        /// <summary>Alt sinir: s = -1 olsaydi yukseklik 0 olurdu; asiri vurusta bile gorunur kalsin.</summary>
        public const float MinS = -0.85f;

        /// <summary>Adim sikligi (adim/sn) en yavas ve en hizli kosuda; hizdan gelir, sure degil.</summary>
        public const float MinCadence = 2.6f;
        public const float MaxCadence = 4.2f;

        /// <summary>Darbe zirvesi aramasi: 60 adim x 1/120 sn. Ilk dip yarim periyottan (~0,17 sn) once gelir.</summary>
        private const int PeakSearchSteps = 60;
        private const float PeakSearchDt = 1f / 120f;

        public static float ScaleY(float s)
        {
            return 1f + Mathf.Max(s, MinS);
        }

        /// <summary>Hacim korunumu: scaleY * scaleXZ^2 = 1.</summary>
        public static float ScaleXZ(float s)
        {
            return 1f / Mathf.Sqrt(ScaleY(s));
        }

        public static float RunCadence(float speed01)
        {
            return Mathf.Lerp(MinCadence, MaxCadence, Mathf.Clamp01(speed01));
        }

        /// <summary>
        /// Verilen yaya hedef 0 iken oyle bir ASAGI hiz darbesi (negatif) bulur ki yayin ilk dibi
        /// -depth olsun (mevcut deger ve hizdan devam eder). Yay zaten daha derine inecekse 0 doner.
        /// Yayin kopyasi ileri simule edilir (bisection); asil yaya dokunulmaz.
        /// </summary>
        public static float ImpulseToReach(Spring spring, float depth)
        {
            if (spring == null) throw new System.ArgumentNullException(nameof(spring));
            if (!(depth > 0f)) return 0f;

            if (MinAfter(spring, 0f) <= -depth) return 0f;

            float lo = -200f; // cok negatif: dip kesin -depth'ten derin
            float hi = 0f;
            for (int i = 0; i < 32; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (MinAfter(spring, mid) > -depth) hi = mid; else lo = mid;
            }
            return 0.5f * (lo + hi);
        }

        // ------------------------------------------------------------------ Canlilik (donus, yatis, puf)

        /// <summary>Aciyi [-180, 180) araligina sarar (tam tur gorunmez).</summary>
        public static float WrapTurn(float deg)
        {
            return deg - 360f * Mathf.Floor((deg + 180f) / 360f);
        }

        /// <summary>
        /// Yaymin tam turda duracagi hedef: kayma noktasi (aci + v * kutle / sonumleme) en yakin tam tura
        /// yuvarlanir; bias &gt; 0 ileri yonde yuvarlamayi tercih eder (geri sarma gorunmesin).
        /// </summary>
        public static float SettleTurn(float angle, float velocity, float mass, float damping, float bias)
        {
            float coast = damping > 0f ? velocity * mass / damping : 0f;
            float turns = (angle + coast) / 360f;
            return Mathf.Floor(turns + 0.5f + bias) * 360f;
        }

        /// <summary>Serit farkindan (hedef - mevcut) yatis tepe acisi (Z, derece). Saga (+) gidince govde saga yatar: Z negatif.</summary>
        public static float BankPeak(int laneDelta)
        {
            if (laneDelta == 0) return 0f;
            float mag = Mathf.Min(PufoTuning.BankMaxDeg, PufoTuning.BankDegPerLane * Mathf.Abs(laneDelta));
            return -Mathf.Sign(laneDelta) * mag;
        }

        /// <summary>Serit farkindan hafif yaw tepe acisi: hareket yonune dogru doner.</summary>
        public static float YawPeak(int laneDelta)
        {
            return laneDelta == 0 ? 0f : Mathf.Sign(laneDelta) * PufoTuning.LaneYawDeg;
        }

        /// <summary>Kosu hizina gore one egilme (derece), 0..RunLeanMaxDeg.</summary>
        public static float RunLean(float speed01)
        {
            return PufoTuning.RunLeanMaxDeg * Mathf.Clamp01(speed01);
        }

        /// <summary>Yuvarlanma acisal hizi (derece/sn): kosu hiziyla orantili, sabit.</summary>
        public static float RollRate(float speed01)
        {
            return 360f * Mathf.Lerp(PufoTuning.RollTurnsPerSecMin, PufoTuning.RollTurnsPerSecMax, Mathf.Clamp01(speed01));
        }

        /// <summary>Ayaklar govdenin yatisini yalnizca buyuk acilarda izler (kosu sallanmasinda yerde kalir): 0..1.</summary>
        public static float FootFollow(float bankDeg)
        {
            return Mathf.Clamp01((Mathf.Abs(bankDeg) - 10f) / 20f);
        }

        /// <summary>Elipsoit (yari eksenler half) R ile dondurulunce merkezin zeminden en az yuksekligi (destek fonksiyonu).</summary>
        public static float SupportHeight(Quaternion rotation, Vector3 half)
        {
            Vector3 n = Quaternion.Inverse(rotation) * Vector3.up;
            float x = half.x * n.x, y = half.y * n.y, z = half.z * n.z;
            return Mathf.Sqrt(x * x + y * y + z * z);
        }

        /// <summary>Golge olcegi: yukseklik arttikca kuculur (1 / (1 + f h)), alt sinirli.</summary>
        public static float ShadowScale(float height)
        {
            float h = Mathf.Max(0f, height);
            return Mathf.Max(PufoTuning.ShadowMinScale, 1f / (1f + PufoTuning.ShadowHeightFalloff * h));
        }

        /// <summary>Gozun yuzeyde kalmasi icin z: x kayinca govde egrisine gore geri gelir (x = 0,225 icin 0,395).</summary>
        public static float EyeSurfaceZ(float x)
        {
            const float z0 = 0.395f, rx2 = 0.2304f, ey2 = 0.09f, x0 = 0.225f;
            float k0 = 1f - x0 * x0 / rx2 - ey2;
            float k = Mathf.Max(0.25f * k0, 1f - x * x / rx2 - ey2);
            return z0 * Mathf.Sqrt(k / k0);
        }

        /// <summary>
        /// Bekleme bakisi (-1..1): iki sabit hizli faz; kapi yalnizca ara sira acilir, yon de faza bagli.
        /// </summary>
        public static float IdleGaze(float phaseA, float phaseB)
        {
            float gate = Mathf.Clamp01((Mathf.Sin(phaseA) - 0.55f) / 0.45f);
            float dir = Mathf.Clamp(3f * Mathf.Sin(phaseB), -1f, 1f);
            return gate * dir;
        }

        /// <summary>Puf olcek carpani: 1 + PuffGrow * amount.</summary>
        public static float PuffScale(float amount)
        {
            return 1f + PufoTuning.PuffGrow * amount;
        }

        /// <summary>
        /// Yaya (hedef 0) oyle bir hiz darbesi bulur ki ilk tepe (isaretli) peak olsun. Isaret peak'ten gelir;
        /// negatif tepe icin yay aynalanir. Asil yaya dokunulmaz.
        /// </summary>
        public static float ImpulseToPeak(Spring spring, float peak)
        {
            if (spring == null) throw new System.ArgumentNullException(nameof(spring));
            return ImpulseToPeakCore(spring.Mass, spring.Stiffness, spring.Damping, spring.Value, spring.Velocity, peak);
        }

        // Yer ayirmaz (GC yok): yay kopyasi yerine yerel x, v ile simule eder.
        private static float ImpulseToPeakCore(float m, float k, float c, float x, float v, float peak)
        {
            if (peak == 0f) return 0f;
            float sign = peak < 0f ? -1f : 1f;
            float want = Mathf.Abs(peak);
            float v0 = v * sign, x0 = x * sign;

            if (Extreme(m, k, c, x0, v0, true) >= want) return 0f;
            float lo = 0f, hi = 4000f;
            for (int i = 0; i < 32; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (Extreme(m, k, c, x0, v0 + mid, true) < want) lo = mid; else hi = mid;
            }
            return sign * 0.5f * (lo + hi);
        }

        /// <summary>
        /// Hedef 0'a giden yayin (x0, v0'dan) PeakSearchSteps x PeakSearchDt boyunca en buyuk (max) ya da en kucuk
        /// degeri. Spring.Step ile ayni sema (yari-ortuk Euler, 1/240 alt adim); yer ayirmaz.
        /// </summary>
        private static float Extreme(float m, float k, float c, float x, float v, bool max)
        {
            const float sub = 1f / 240f;
            int n = Mathf.CeilToInt(PeakSearchDt / sub);
            float h = PeakSearchDt / n;
            float best = x;
            for (int i = 0; i < PeakSearchSteps; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    v += (-k * x - c * v) / m * h;
                    x += v * h;
                }
                if (max ? x > best : x < best) best = x;
            }
            return best;
        }

        // ------------------------------------------------------------------ HISS A (ziplama / inis / egilme)

        /// <summary>Tepe "asili" karisimi 0..1: |vy| = 0'da 1, HangBand ve ustunde 0 (parabolik, yumusak).</summary>
        public static float Hang01(float vy)
        {
            float u = Mathf.Clamp01(Mathf.Abs(vy) / PufoTuning.HangBand);
            return 1f - u * u;
        }

        /// <summary>Dusus karisimi 0..1: asagi hiz / AirRefSpeed.</summary>
        public static float Fall01(float vy)
        {
            return Mathf.Clamp01(-vy / PufoTuning.AirRefSpeed);
        }

        /// <summary>
        /// Havadaki s hedefi dikey hizdan: yukselirken uzama (RiseS), tepede yuvarlak ve hafif genis (-HangRoundS),
        /// duserken asagi dogru uzama (FallS). Yalniz gorsel.
        /// </summary>
        public static float AirStretch(float vy)
        {
            float rise = PufoTuning.RiseS * Mathf.Clamp01(vy / PufoTuning.AirRefSpeed);
            float fall = PufoTuning.FallS * Fall01(vy);
            return rise + fall - PufoTuning.HangRoundS * Hang01(vy);
        }

        /// <summary>Inis ezilme derinligi (pozitif): dusus hiziyla monoton artar, LandDepthMin..LandDepthMax.</summary>
        public static float LandDepth(float fallSpeed)
        {
            float t = Mathf.Clamp01(Mathf.Max(0f, fallSpeed) / PufoTuning.LandRefSpeed);
            return Mathf.Lerp(PufoTuning.LandDepthMin, PufoTuning.LandDepthMax, t);
        }

        /// <summary>Takla kalkis acisal hizi (derece/sn): 360 x tur x FlipLaunchOmega.</summary>
        public static float FlipLaunchSpeed(int turns)
        {
            return 360f * turns * PufoTuning.FlipLaunchOmega;
        }

        /// <summary>
        /// Hedef target etrafinda (hedef 0 yerine) ilk tepesi peak olacak hiz durtusu: yay kopyasi target kadar kaydirilir.
        /// </summary>
        public static float ImpulseToPeakAbout(Spring spring, float target, float peak)
        {
            if (spring == null) throw new System.ArgumentNullException(nameof(spring));
            return ImpulseToPeakCore(spring.Mass, spring.Stiffness, spring.Damping, spring.Value - target, spring.Velocity, peak - target);
        }

        /// <summary>Yayin kutle/sertlik/sonumlemesini degistirir (konum ve hiz korunur: gecis atlamasiz).</summary>
        public static void SetParams(Spring spring, float mass, float stiffness, float damping)
        {
            spring.Mass = mass;
            spring.Stiffness = stiffness;
            spring.Damping = damping;
        }

        /// <summary>
        /// Hazirlik baslat: s yayi sert ezilme ayarina gecer ve ilk dibi -AnticipateS olacak asagi durtu alir
        /// (hedef 0 iken; mevcut konum/hizdan devam). Dondurulen deger uygulanan durtudur.
        /// </summary>
        public static float BeginCrouch(Spring s)
        {
            SetParams(s, PufoTuning.CrouchMass, PufoTuning.CrouchStiffness, PufoTuning.CrouchDamping);
            float dv = ImpulseToReach(s, PufoTuning.AnticipateS);
            s.Impulse(dv);
            return dv;
        }

        /// <summary>Hazirlik dibe ulasti mi (hiz &gt;= 0): karar konumdan/hizdan, zamanlayicidan degil.</summary>
        public static bool CrouchBottomed(Spring s)
        {
            return s.Velocity >= 0f;
        }

        /// <summary>Firlama: jole ayarina doner, airTarget etrafinda ilk tepesi peak olacak yukari durtu.</summary>
        public static float Launch(Spring s, float airTarget, float peak, float jellyMass, float jellyK, float jellyC)
        {
            SetParams(s, jellyMass, jellyK, jellyC);
            float dv = ImpulseToPeakAbout(s, airTarget, peak);
            s.Impulse(dv);
            return dv;
        }

        /// <summary>Inis: dusuk sonumlu inis yayina gecer, ilk dibi -LandDepth(fallSpeed) olacak durtu.</summary>
        public static float BeginLand(Spring s, float fallSpeed)
        {
            SetParams(s, PufoTuning.LandMass, PufoTuning.LandStiffness, PufoTuning.LandDamping);
            float dv = ImpulseToReach(s, LandDepth(fallSpeed));
            s.Impulse(dv);
            return dv;
        }

        /// <summary>Inis asmasi tepesini gecti mi (s &gt; 0 ve hiz &lt;= 0): normal jole yayina donus ani.</summary>
        public static bool LandReboundPeaked(Spring s)
        {
            return s.Value > 0f && s.Velocity <= 0f;
        }

        // ------------------------------------------------------------------ YUZ (arkaya bakma, piruet)

        /// <summary>Arkaya bakma fazinin acisal hizi (rad/sn): 2 pi / aralik; aralik hizla kisalir, kombo heyecani sıklastirir.</summary>
        public static float LookBackRate(float speed01, float excite01)
        {
            float interval = Mathf.Lerp(PufoTuning.LookIntervalSlow, PufoTuning.LookIntervalFast, Mathf.Clamp01(speed01));
            return 2f * Mathf.PI / interval * (1f + PufoTuning.LookExciteBoost * Mathf.Clamp01(excite01));
        }

        /// <summary>Bakisin baslayabilmesi icin engel mesafesi (m): hizla buyur.</summary>
        public static float LookSafeDistance(float speed01)
        {
            return Mathf.Lerp(PufoTuning.LookStartMin, PufoTuning.LookStartMax, Mathf.Clamp01(speed01));
        }

        /// <summary>Suren bakisin kesilecegi engel mesafesi (m; baslama esiginden kucuk: histerezis).</summary>
        public static float LookAbortDistance(float speed01)
        {
            return Mathf.Lerp(PufoTuning.LookAbortMin, PufoTuning.LookAbortMax, Mathf.Clamp01(speed01));
        }

        /// <summary>Bir sonraki engel yeterince uzak mi (bakis baslayabilir).</summary>
        public static bool LookSafe(float nextObstacleDistance, float speed01)
        {
            return nextObstacleDistance >= LookSafeDistance(speed01);
        }

        /// <summary>Suren bakis devam edebilir mi (engel kesme esiginden uzak).</summary>
        public static bool LookKeep(float nextObstacleDistance, float speed01)
        {
            return nextObstacleDistance >= LookAbortDistance(speed01);
        }

        /// <summary>Tamsayi karistirma (tohumlu secimler icin; yer ayirmaz).</summary>
        public static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU;
            x ^= x >> 15; x *= 0x846ca68bU;
            x ^= x >> 16;
            return x;
        }

        /// <summary>
        /// jumpIndex. ziplama (0'dan) piruet mi: ilk ziplama (0) takla; sonra (1,2), (3,4), ... ikililerinin her
        /// birinde TAM BIRI piruet, hangisi oldugu tohumdan. Boylece "2 ziplamada 1", ardisik ikiden fazla takla yok.
        /// </summary>
        public static bool IsPirouette(int seed, int jumpIndex)
        {
            if (jumpIndex <= 0) return false;
            int k = jumpIndex - 1;
            uint bit = Hash((uint)seed * 0x9E3779B9U + (uint)(k >> 1)) & 1U;
            return (uint)(k & 1) == bit;
        }

        /// <summary>Piruet/bakis yonu (+1 / -1), tohumdan.</summary>
        public static float TurnSide(int seed, int index)
        {
            return (Hash((uint)seed ^ ((uint)index * 0x85EBCA6BU)) & 2U) != 0 ? 1f : -1f;
        }

        // ------------------------------------------------------------------ KAYMA

        /// <summary>
        /// baseDeg'in (mod 360) esdegerlerinden current - slack'ten buyuk ya da esit en kucugu: donus hep ONE (ya da en
        /// cok slack kadar geri) gider, geri sarma (tam tur geri) gorunmez. Yarida tutmada mevcut acidan devam eder.
        /// </summary>
        public static float ForwardEquivalent(float baseDeg, float current, float slack)
        {
            float a = current - Mathf.Max(0f, slack);
            return baseDeg + 360f * Mathf.Ceil((a - baseDeg) / 360f);
        }

        /// <summary>baseDeg'in (mod 360) current'a en yakin esdegeri: dogrulma geri sarmadan, kisa yoldan.</summary>
        public static float NearestEquivalent(float baseDeg, float current)
        {
            return baseDeg + 360f * Mathf.Round((current - baseDeg) / 360f);
        }

        /// <summary>
        /// Govde yuzeyinde (yumurta: yari eksenler x 0,5, y 0,6 merkez 0,6, z 0,5) yuz ogesinin z'si: y yukari kayinca
        /// (cene kalkik) yuzeyde kalir. y = 0,78'de EyeSurfaceZ ile ayni.
        /// </summary>
        public static float FaceSurfaceZ(float x, float y)
        {
            float u = (y - 0.6f) / 0.6f;
            float k = Mathf.Max(0.08f, 1f - u * u - x * x / 0.25f);
            float k0 = Mathf.Max(0.08f, 1f - 0.09f - x * x / 0.25f);
            return EyeSurfaceZ(x) * Mathf.Sqrt(k / k0);
        }

        /// <summary>Yuzey normalinin rest'e (y 0,78) gore yukari egimi (derece): yuz ogesi bu kadar geri yatar.</summary>
        public static float FaceTiltDeg(float y)
        {
            return (Mathf.Asin(Mathf.Clamp((y - 0.6f) / 0.6f, -0.95f, 0.95f)) - Mathf.Asin(0.3f)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Kalkisa hazirlik 0..1: kalan sure orani (PlayerController: kalan egilme suresi / SlideSeconds) bandin altina
        /// inince 0'dan 1'e dogrusal. Oran sure degil DURUM: tavan altinda beklerken 0'da kalir, egilme tazelenince 1'e doner.
        /// </summary>
        public static float SlidePrep01(float remaining01, float band)
        {
            if (!(band > 0f)) return 0f;
            return Mathf.Clamp01(1f - Mathf.Clamp01(remaining01) / band);
        }

        /// <summary>Uc eksenli hacim korunumlu olcek: (xz / thick, ScaleY(s), xz * thick) x puf; urun = puf^3.</summary>
        public static Vector3 BodyScale(float s, float thick, float puffScale)
        {
            float t = Mathf.Clamp(thick, 0.5f, 1.5f);
            float y = ScaleY(s) * puffScale;
            float xz = ScaleXZ(s) * puffScale;
            // Basikken (t < 1) genislik en cok SlideMaxWidth x puf: fazlasi kalinliga doner (x z = xz^2 sabit: hacim korunur).
            // t >= 1 (kosu, carpma, inis) degismez.
            if (t < 1f) t = Mathf.Min(1f, Mathf.Max(t, xz / (PufoTuning.SlideMaxWidth * puffScale)));
            return new Vector3(xz / t, y, xz * t);
        }

        /// <summary>Yayin kopyasina dv eklenince ilk dip (en kucuk deger).</summary>
        public static float MinAfter(Spring spring, float dv)
        {
            return Extreme(spring.Mass, spring.Stiffness, spring.Damping, spring.Value, spring.Velocity + dv, false);
        }

        // ------------------------------------------------------------------ Kuyruk geometrisi

        /// <summary>i. kuyruk parcasinin boyu (m, yerel): kokten uca TailSegTaper katiyla kisalir.</summary>
        public static float TailSegmentLength(int i)
        {
            return PufoTuning.TailSegRootLength * Mathf.Pow(PufoTuning.TailSegTaper, Mathf.Max(0, i));
        }

        /// <summary>Kuyrugun toplam yay boyu (tutam haric).</summary>
        public static float TailArcLength()
        {
            float sum = 0f;
            for (int i = 0; i < PufoTuning.TailSegments; i++) sum += TailSegmentLength(i);
            return sum;
        }

        /// <summary>Kokten en uzak kuyruk noktasinin ust siniri (kuyruk dumduz uzansa): yay boyu + tutam ofseti + tutam ucu.</summary>
        public static float TailReachBound()
        {
            return TailArcLength() + PufoTuning.TailTuftRadius * (PufoTuning.TailTuftInset + PufoTuning.TailTuftStretch);
        }

        /// <summary>j. halkanin (0 kok, TailSegments uc) yaricapi: dogrusal incelme.</summary>
        public static float TailRadius(int j)
        {
            return Mathf.Lerp(PufoTuning.TailRadiusRoot, PufoTuning.TailRadiusTip, Mathf.Clamp01(j / (float)PufoTuning.TailSegments));
        }

        /// <summary>
        /// Govde ekseninde kuyruk yonu: yaw 0 / pitch 0 dumduz geri (-z); yaw + saga (+x), pitch + yukari (+y).
        /// </summary>
        public static Vector3 TailDirection(float yawDeg, float pitchDeg)
        {
            float a = yawDeg * Mathf.Deg2Rad, b = pitchDeg * Mathf.Deg2Rad;
            float cb = Mathf.Cos(b);
            return new Vector3(Mathf.Sin(a) * cb, Mathf.Sin(b), -Mathf.Cos(a) * cb);
        }
    }
}
