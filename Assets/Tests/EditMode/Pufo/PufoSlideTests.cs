using System.Collections.Generic;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    /// <summary>
    /// Kayma animasyonu (sirt ustu kizak). Rig duzenleyicide kurulur, olay isleyicileri ve Advance elle cagrilir.
    /// Olculenler: evre DURUMDAN (sabit sure yok), alcak poz, uc eksenli hacim korunumu, hareketi azalt, yerden/havadan
    /// farkli girisler, yarida tutma (30/60/144 Hz'de sicramasiz ve ayni sonuc).
    /// </summary>
    public class PufoSlideTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _roots = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            var mats = new HashSet<Material>();
            foreach (var root in _roots)
            {
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
                Object.DestroyImmediate(root);
            }
            foreach (var m in mats) Object.DestroyImmediate(m);
            _roots.Clear();
        }

        private PufoRig NewRig()
        {
            var root = new GameObject("PufoSlideTestRoot");
            _roots.Add(root);
            PufoRig rig = PufoFactory.Create(root.transform);
            rig.RunSpeed01 = 0.6f;
            rig.SetState(PufoState.Run);
            for (int i = 0; i < 60; i++) rig.Advance(Dt);
            return rig;
        }

        private static Transform Find(PufoRig rig, string name)
        {
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        private static void Run(PufoRig rig, float seconds, float dt = Dt)
        {
            int n = Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < n; i++) rig.Advance(dt);
        }

        // Elipsoit parcanin (birim kure mesh) dunyada en ust noktasi (destek fonksiyonu): AABB degil, gercek yuzey.
        private static float Top(Transform part)
        {
            Vector3 ext = part.GetComponent<MeshFilter>().sharedMesh.bounds.extents;
            Vector3 half = Vector3.Scale(ext, part.lossyScale);
            Vector3 n = part.InverseTransformDirection(Vector3.up);
            float x = half.x * n.x, y = half.y * n.y, z = half.z * n.z;
            return part.position.y + Mathf.Sqrt(x * x + y * y + z * z);
        }

        // Govdenin (gövde + gobek) gorsel tepesi, rig zemininden (rig koku y'si) yukseklik.
        private static float BodyTop(PufoRig rig)
        {
            float top = Mathf.Max(Top(Find(rig, "Torso")), Top(Find(rig, "Belly")));
            return top - rig.transform.position.y;
        }

        private static float Volume(PufoRig rig)
        {
            Vector3 s = rig.Body.localScale;
            return s.x * s.y * s.z;
        }

        private static float Anisotropy(PufoRig rig)
        {
            Vector3 s = rig.Body.localScale;
            return Mathf.Max(s.x, Mathf.Max(s.y, s.z)) / Mathf.Min(s.x, Mathf.Min(s.y, s.z));
        }

        // ------------------------------------------------------------------ Saf hesap

        [TestCase(0f, 80f)]        // dikten: one devril
        [TestCase(-20f, 80f)]      // hazirlik geri egiminden: one
        [TestCase(55f, 80f)]       // dalistan: one devam
        [TestCase(105f, 80f)]      // 25 derece ileride (< slack 30): kucuk geri
        [TestCase(120f, 440f)]     // 40 derece ileride (> slack): one tur (geri sarma yok)
        public void ForwardEquivalent_PicksForwardOrSlightlyBehind(float current, float expected)
        {
            Assert.AreEqual(expected, PufoMath.ForwardEquivalent(80f, current, PufoTuning.SlideBackSlack), 1e-3f); // saf hesap: taban 80
        }

        [Test]
        public void NearestEquivalent_UprightFromBellyIsShortWayBack()
        {
            Assert.AreEqual(0f, PufoMath.NearestEquivalent(0f, 80f), 1e-3f);
            Assert.AreEqual(0f, PufoMath.NearestEquivalent(0f, -100f), 1e-3f);
            Assert.AreEqual(360f, PufoMath.NearestEquivalent(0f, 300f), 1e-3f);
        }

        [Test]
        public void FaceSurface_RestMatchesEyeSurface_AndChinRaiseTiltsBack()
        {
            Assert.AreEqual(PufoMath.EyeSurfaceZ(0.225f), PufoMath.FaceSurfaceZ(0.225f, 0.78f), 1e-5f);
            Assert.AreEqual(0f, PufoMath.FaceTiltDeg(0.78f), 1e-4f);
            Assert.Less(PufoMath.FaceSurfaceZ(0.225f, 0.98f), PufoMath.FaceSurfaceZ(0.225f, 0.78f), "yukarida yuzey iceride");
            Assert.Greater(PufoMath.FaceTiltDeg(0.98f), 15f, "yuz geri yatar");
        }

        [Test]
        public void SlidePrep01_FromRemainingRatio()
        {
            float band = PufoTuning.SlideRisePrepBand;
            Assert.AreEqual(0f, PufoMath.SlidePrep01(1f, band), 1e-6f);
            Assert.AreEqual(0f, PufoMath.SlidePrep01(band, band), 1e-6f);
            Assert.AreEqual(0.5f, PufoMath.SlidePrep01(band * 0.5f, band), 1e-5f);
            Assert.AreEqual(1f, PufoMath.SlidePrep01(0f, band), 1e-6f);
        }

        [Test]
        public void BodyScale_ProductIsPuffCubed_AndNotUniform()
        {
            Vector3 s = PufoMath.BodyScale(PufoTuning.SlideLongS, PufoTuning.SlideThick, 1f);
            Assert.AreEqual(1f, s.x * s.y * s.z, 1e-4f);
            Assert.Greater(s.y, 1.05f, "boyca hafif uzun");
            Assert.LessOrEqual(s.z, 0.9f, "kesit ince (z)");
            Assert.LessOrEqual(s.y, 1.3f + 1e-4f, "uzama tavani y <= 1,3");
            Assert.LessOrEqual(s.x, 1.15f, "genislik en cok ~1,15 (alcaklik olcekten degil devrilmeden)");
            Vector3 p = PufoMath.BodyScale(-0.3f, 0.9f, 1.2f);
            Assert.AreEqual(1.2f * 1.2f * 1.2f, p.x * p.y * p.z, 1e-3f);
        }

        // ------------------------------------------------------------------ Evre durumdan

        [Test]
        public void Phase_FollowsSlideState_NotAFixedDuration()
        {
            PufoRig rig = NewRig();
            float standTop = BodyTop(rig);
            Assert.Greater(standTop, 1.1f, "ayakta tepe");

            rig.OnSlid();
            Assert.AreEqual(PufoSlidePhase.Tuck, rig.SlidePhase, "yerde: once hazirlik");
            // Kayma suresinin (0,7 sn) cok ustunde: durum Slide ve kalan oran 1 kaldikca kizakta kalir
            for (int i = 0; i < 180; i++)
            {
                rig.SlideRemaining01 = 1f;
                rig.Advance(Dt);
                if (i >= 30)
                {
                    Assert.AreEqual(PufoSlidePhase.Hold, rig.SlidePhase, "kare " + i);
                    Assert.LessOrEqual(BodyTop(rig), 0.92f, "alcak (tepe <= 0,92 m: tasarim olcutu), kare " + i);
                    Assert.AreEqual(0f, rig.SlidePrep01, 1e-6f);
                }
            }
            // Tavan altinda bekleme: kalan oran 0'da kalir -> hazirlik tam, ama hala alcak ve kizakta
            for (int i = 0; i < 120; i++)
            {
                rig.SlideRemaining01 = 0f;
                rig.Advance(Dt);
            }
            Assert.AreEqual(PufoSlidePhase.Hold, rig.SlidePhase);
            Assert.AreEqual(1f, rig.SlidePrep01, 1e-6f);
            Assert.LessOrEqual(BodyTop(rig), 1.02f, "hazirlikta (toplanmis govde) da alcak: tepe <= 1,02 m (High alt kenari 1,2; Run y <= 1,1 icin hazirlikta toplanir)");
            Assert.Less(Mathf.Abs(rig.Body.up.y), 0.25f, "hala yatik (uzun eksen yatay)");

            // Egilme tazelendi (kalan oran 1): hazirlik geri cekilir
            for (int i = 0; i < 30; i++) { rig.SlideRemaining01 = 1f; rig.Advance(Dt); }
            Assert.AreEqual(0f, rig.SlidePrep01, 1e-6f);

            // Kalkis yalniz SlideEnded ile
            rig.OnSlideEnded();
            Assert.AreEqual(PufoSlidePhase.None, rig.SlidePhase);
            Run(rig, 1.2f);
            Assert.Greater(BodyTop(rig), 1.1f, "ayaga kalkti");
            Assert.Greater(Vector3.Dot(rig.Body.up, Vector3.up), 0.99f, "dik");
        }

        [Test]
        public void RisePrep_LiftsTheHeadForward_FromRemainingRatioOnly()
        {
            PufoRig rig = NewRig();
            rig.OnSlid();
            Run(rig, 0.6f);
            float pitchHold = rig.RollAngle;
            for (int i = 0; i < 40; i++) { rig.SlideRemaining01 = 0.05f; rig.Advance(Dt); }
            float pitchPrep = rig.RollAngle;
            float d = Mathf.DeltaAngle(pitchHold, pitchPrep);
            Assert.AreEqual(-PufoTuning.SlideRisePrepDeg * PufoMath.SlidePrep01(0.05f, PufoTuning.SlideRisePrepBand), d, 2f,
                "kalan oran 0,05: bas hazirlik acisinda kalkar (pitch azalir)");
        }

        // ------------------------------------------------------------------ Alcak poz ve hacim

        [Test]
        public void Volume_IsConservedInEveryPhase_AndShapeIsNotUniform()
        {
            PufoRig rig = NewRig();
            float maxAniso = 0f;
            System.Action check = () =>
            {
                Assert.AreEqual(1f, Volume(rig), 0.10f, "hacim (olcek urunu) +-%10, evre " + rig.SlidePhase);
                Assert.LessOrEqual(rig.Body.localScale.x, 1.3f, "jole tepesinde bile genislik sinirli, evre " + rig.SlidePhase);
                if (rig.SlidePhase == PufoSlidePhase.Hold) maxAniso = Mathf.Max(maxAniso, Anisotropy(rig));
            };
            // yerden: hazirlik, takla, kizak, kalkis
            rig.OnSlid();
            for (int i = 0; i < 60; i++) { rig.Advance(Dt); check(); }
            rig.OnSlideEnded();
            for (int i = 0; i < 60; i++) { rig.Advance(Dt); check(); }
            // havadan: dalis, inis + egilme, kizak, kalkis
            rig.OnJumped();
            for (int i = 0; i < 10; i++) { rig.Advance(Dt); check(); }
            rig.SlideDiving = true;
            for (int i = 0; i < 15; i++) { rig.Advance(Dt); check(); }
            rig.OnLanded();
            rig.OnSlid();
            rig.SlideDiving = false;
            for (int i = 0; i < 60; i++) { rig.Advance(Dt); check(); }
            rig.OnSlideEnded();
            for (int i = 0; i < 60; i++) { rig.Advance(Dt); check(); }
            Assert.Greater(maxAniso, 1.3f, "karin ustu uniform olcek degil: boyca uzun, dikeyde jole basik");
            // oturmus karin ustu pozda genislik ~1,15'i asmaz (alcaklik devrilmeden)
            rig.OnSlid();
            Run(rig, 1.2f);
            Assert.LessOrEqual(rig.Body.localScale.x, 1.15f, "oturmus poz kesit genisligi");
            Assert.Less(Mathf.Abs(rig.Body.up.y), 0.25f, "alcaklik devrilmeden: uzun eksen yatay");
        }

        [Test]
        public void ReducedMotion_NoRollNoTurn_ButFlatLowPose()
        {
            PufoRig rig = NewRig();
            rig.ReducedMotion = true;
            rig.OnSlid();
            for (int i = 0; i < 120; i++)
            {
                rig.SlideRemaining01 = 1f - i / 120f;
                rig.Advance(Dt);
                Assert.Less(Quaternion.Angle(rig.Body.localRotation, Quaternion.identity), 0.01f, "donus yok, kare " + i);
                Assert.AreEqual(0f, rig.RollAngle, 1e-4f, "yuvarlanma yok");
                Assert.AreEqual(0f, rig.HeadingDeg, 1e-3f, "yan yatis yok");
                Assert.Less(BodyTop(rig), PlayerTuning.SlideHeight, "alcak poz, kare " + i);
                Assert.AreEqual(1f, Volume(rig), 1e-3f, "basik ama hacim korunur");
                Assert.Greater(rig.Body.localScale.x, 1.2f, "yassi (genis)");
            }
            rig.SlideDiving = true;
            rig.Advance(Dt);
            Assert.AreEqual(0f, rig.RollAngle, 1e-4f, "dalis donusu yok");
            rig.OnSlideEnded();
            rig.Advance(Dt);
            Assert.AreEqual(Vector3.one, rig.Body.localScale, "kalkinca normal");
        }

        // ------------------------------------------------------------------ silüet

        private static Vector2 LaneThenSlide(PufoSlideTests self, int lane)
        {
            PufoRig rig = self.NewRig();
            if (lane != 1) { rig.OnLaneChanged(lane); Run(rig, 1.0f); }
            rig.OnSlid();
            Run(rig, 0.8f);
            return new Vector2(rig.SideRollDeg, rig.HeadingDeg);
        }

        [Test]
        public void SideLean_35to40Degrees_TowardLastLaneChange()
        {
            Vector2 none = LaneThenSlide(this, 1), left = LaneThenSlide(this, 0), right = LaneThenSlide(this, 2);
            Debug.Log("[SLIDE-SIDE] (yatis, yon) serit yok " + none + ", sola " + left + ", saga " + right);
            // saga yatis: Z negatif; yon (bas ekseni) saga pozitif
            Assert.That(-none.x, Is.InRange(35f, 40f), "serit degisimi yoksa saga yatar");
            Assert.That(-right.x, Is.InRange(35f, 40f), "son serit sagaysa saga");
            Assert.That(left.x, Is.InRange(35f, 40f), "son serit solaysa sola");
            Assert.Greater(right.y, 25f, "uzun eksen saga capraz");
            Assert.Less(left.y, -25f, "uzun eksen sola capraz");
        }

        [Test]
        public void SideLean_IsSpringy_OnlyAtEntryAndExit_AndGoneAfterExit()
        {
            PufoRig rig = NewRig();
            rig.OnSlid();
            // (bas ekseninin yatay acisi govde dikken tanimsiz: adim yan donus yayindan olculur)
            float prev = rig.SideYawDeg, peakRoll = 0f;
            for (int i = 0; i < 60; i++)
            {
                rig.Advance(Dt);
                Assert.Less(Mathf.Abs(rig.SideYawDeg - prev), 15f, "yan donus kare adimi sinirli (sert ama yay; 88 derece), kare " + i);
                prev = rig.SideYawDeg;
                peakRoll = Mathf.Max(peakRoll, -rig.SideRollDeg);
            }
            Assert.Greater(peakRoll, PufoTuning.SlideSideRollDeg * 1.04f, "girista belirgin asma (snappy, bouncy)");
            float held = rig.HeadingDeg;
            Run(rig, 0.5f);
            Assert.AreEqual(held, rig.HeadingDeg, 1f, "tutusta sabit (yay yalniz giris/cikista oynar)");
            Assert.AreEqual(PufoTuning.SlideSideYawDeg, rig.SideYawDeg, 1f);
            Assert.AreEqual(-PufoTuning.SlideSideRollDeg, rig.SideRollDeg, 1f);
            rig.OnSlideEnded();
            Run(rig, 1.2f);
            Assert.AreEqual(0f, rig.SideYawDeg, 1f, "kalkinca yan donus yok");
            Assert.AreEqual(0f, rig.SideRollDeg, 1f, "kalkinca yan yatis yok");
        }

        // Tutam parcalarinin (birim kure) tutam yerel z'sindeki uzunlugu x dunya olcegi.
        private static float TuftLength(PufoRig rig)
        {
            Transform tuft = Find(rig, "Tuft");
            float mn = float.MaxValue, mx = float.MinValue;
            foreach (Transform c in tuft)
            {
                float r = 0.5f * c.localScale.z;
                mn = Mathf.Min(mn, c.localPosition.z - r);
                mx = Mathf.Max(mx, c.localPosition.z + r);
            }
            return (mx - mn) * tuft.lossyScale.z;
        }

        [Test]
        public void BellyPose_TuftTrailsAboutHalfBodyLength_FeetFlatBehind_TopLow()
        {
            PufoRig rig = NewRig();
            float tuftRun = TuftLength(rig);
            rig.OnSlid();
            Run(rig, 0.8f);
            float bodyLen = 2f * 0.6f * rig.transform.lossyScale.y; // Pufo'nun (kosu) govde boyu
            float ratio = TuftLength(rig) / bodyLen;
            Debug.Log("[SLIDE-TUFT] kosu " + tuftRun + " m, karin ustu oran " + ratio);
            Assert.That(ratio, Is.InRange(0.4f, 0.5f), "tutam govde boyunun 0,4-0,5'i");
            Transform tuft = Find(rig, "Tuft");
            Vector3 heading = rig.Body.up; heading.y = 0f; heading.Normalize();
            Assert.Greater(Vector3.Dot(tuft.up, -heading), 0.3f, "tutamin ust yuzu kameraya (arkaya) donuk");
            Assert.Greater(tuft.position.y, rig.BodyCenter.y, "tutam govdenin ust yaninda");
            foreach (string f in new[] { "FootL", "FootR" })
            {
                Transform foot = Find(rig, f);
                Assert.Less(Mathf.Abs(Vector3.Dot(foot.up, Vector3.up)), 0.3f, f + ": taban yere paralel (uzun eksen yatay)");
                Assert.Less(foot.position.y, rig.BodyCenter.y, f + ": alt yanda");
                Assert.Less(foot.position.y - rig.transform.position.y, 0.25f, f + ": yere yakin");
            }
            float top = BodyTop(rig);
            foreach (string t in new[] { "TuftA", "TuftB", "TuftC" }) top = Mathf.Max(top, Top(Find(rig, t)) - rig.transform.position.y);
            Debug.Log("[SLIDE-TOP] govde+tutam tepe " + top);
            Assert.LessOrEqual(top, 0.92f, "tepe (tutam dahil) <= 0,92 m");
        }

        [Test]
        public void ExitStandUp_AspectChangesSmoothly()
        {
            PufoRig rig = NewRig();
            rig.OnSlid();
            Run(rig, 0.8f);
            rig.OnSlideEnded();
            Vector3 s0 = rig.Body.localScale;
            float prev = s0.y / s0.x, maxStep = 0f;
            for (int i = 0; i < 60; i++)
            {
                rig.Advance(Dt);
                Vector3 s = rig.Body.localScale;
                maxStep = Mathf.Max(maxStep, Mathf.Abs(s.y / s.x - prev));
                prev = s.y / s.x;
            }
            Debug.Log("[SLIDE-EXIT] en/boy kare adimi en cok " + maxStep);
            Assert.LessOrEqual(maxStep, 0.2f, "kalkista en/boy orani karede sicramaz (60 Hz; kritik sonumlu toplama 2-3 karede)");
        }

        [Test]
        public void Dive_BodyShiftsForward_ShadowStretches()
        {
            PufoRig rig = NewRig();
            Transform shadow = Find(rig, "Shadow");
            float sh0 = shadow.localScale.y / shadow.localScale.x;
            rig.OnJumped();
            Run(rig, 0.1f);
            rig.SlideDiving = true;
            Run(rig, 0.3f);
            Assert.Greater(rig.BodyCenter.z - rig.transform.position.z, 0.15f, "govde one kaydi");
            Assert.Greater(shadow.localScale.y / shadow.localScale.x, sh0 * 1.3f, "golge kosu yonunde uzadi");
            Assert.GreaterOrEqual(shadow.localScale.x, PufoTuning.ShadowDiameter * 0.95f, "golge okunur boyda");
        }

        // Bulunan hata: kalkis darbesi s yayinin o anki ayariyla hesaplanip ayar sonra degisirse (kritik -> jole) s
        // 0,13'e asiyordu. Hazirlik suresi kare kare taranir (dalis inisi dahil): her kalkistan sonra Run'da s <= 0,1.
        [Test]
        public void ExitPop_NeverPushesRunStretchAbove1_1_AcrossPrepTimings([Values(false, true)] bool fromDive)
        {
            const float dt = 1f / 144f;
            float worst = 0f; int worstK = -1;
            // oyunda kayma ancak kalan oran 0'a inince biter: hazirlik bandi (0,25 x 0,7 sn = 144 Hz'de ~25 kare) hep gecer;
            // tavan altinda bekleme daha uzun. Tutus suresi de taranir.
            int band = Mathf.CeilToInt(PufoTuning.SlideRisePrepBand * PlayerTuning.SlideSeconds / dt);
            for (int c = 0; c < 3 * 21; c++)
            {
                int k = band + c % 21;
                float holdS = 0.15f + 0.15f * (c / 21);
                PufoRig rig = NewRig();
                if (fromDive)
                {
                    rig.OnJumped(); Run(rig, 0.15f, dt);
                    rig.SlideDiving = true; Run(rig, 0.1f, dt);
                    rig.OnLanded(); rig.OnSlid(); rig.SlideDiving = false;
                }
                else rig.OnSlid();
                Run(rig, holdS, dt);
                // hazirlik: kalan oran banddan 0'a iner (PlayerController gibi), sonra k - band kare 0'da (tavan alti)
                for (int i = 0; i < k; i++) { rig.SlideRemaining01 = Mathf.Max(0f, PufoTuning.SlideRisePrepBand * (1f - (i + 1f) / band)); rig.Advance(dt); }
                rig.OnSlideEnded();
                rig.SlideRemaining01 = 1f;
                for (int i = 0; i < 90; i++)
                {
                    rig.Advance(dt);
                    if (rig.State == PufoState.Run && rig.S > worst) { worst = rig.S; worstK = k; }
                }
            }
            Debug.Log("[SLIDE-EXITPOP] dalis " + fromDive + ": Run s en cok " + worst.ToString("F3") + " (hazirlik " + worstK + " kare)");
            Assert.LessOrEqual(worst, PufoTuning.RunMaxS + 0.002f, "kalkistan sonra Run'da s <= 0,1 (y <= 1,1)");
        }

        // Kok neden: kalkis aninda s hazirlik degerinin altinda (dalis inisi/ezilme) iken kalkis darbesi.
        [Test]
        public void ExitPop_WithLowS_DoesNotOvershootAfterSpringSwitch([Values(30, 60, 144)] int hz)
        {
            float dt = 1f / hz;
            PufoRig rig = NewRig();
            rig.OnSlid();
            Run(rig, 0.5f, dt);
            int band = Mathf.CeilToInt(PufoTuning.SlideRisePrepBand * PlayerTuning.SlideSeconds / dt);
            for (int i = 0; i < band; i++) { rig.SlideRemaining01 = Mathf.Max(0f, PufoTuning.SlideRisePrepBand * (1f - (i + 1f) / band)); rig.Advance(dt); }
            rig.Squish(Vector3.up * 0.4f); // s'yi asagi iter (dalis inisinin ezilmesi gibi)
            for (int i = 0; i < 60 && rig.S > 0.04f; i++) rig.Advance(dt);
            Assert.Less(rig.S, 0.045f, "kalkis aninda s dusuk (olcum anlamli)");
            rig.OnSlideEnded();
            float worst = 0f;
            for (int i = 0; i < Mathf.CeilToInt(0.6f / dt); i++) { rig.Advance(dt); if (rig.State == PufoState.Run) worst = Mathf.Max(worst, rig.S); }
            Debug.Log("[SLIDE-EXITLOW] " + hz + " Hz: Run s en cok " + worst.ToString("F3"));
            Assert.LessOrEqual(worst, PufoTuning.RunMaxS, "Run'da s <= 0,1 (y <= 1,1)");
        }

        // ------------------------------------------------------------------ Iki giris

        [Test]
        public void GroundAndAirEntries_AreDifferent()
        {
            // Yerden: hazirlik cokmesi (s < 0) ve bas hafif one, sonra takla
            PufoRig g = NewRig();
            g.OnSlid();
            float minS = 0f, minSAfterTuckG = 1f;
            for (int i = 0; i < 6; i++) { g.Advance(Dt); minS = Mathf.Min(minS, g.S); }
            Assert.Less(minS, -0.12f, "yerden: hazirlik cokmesi");
            for (int i = 0; i < 60; i++)
            {
                g.Advance(Dt);
                if (g.SlidePhase != PufoSlidePhase.Tuck) minSAfterTuckG = Mathf.Min(minSAfterTuckG, g.S);
            }

            // Havadan: dalis pozu (bas one, uzamis), inince hazirliksiz takla, daha tok temas
            PufoRig a = NewRig();
            a.OnJumped();
            Run(a, 0.2f);
            a.SlideDiving = true;
            Assert.AreEqual(PufoSlidePhase.Dive, a.SlidePhase);
            Run(a, 0.3f);
            Assert.AreEqual(PufoTuning.SlideDiveAirDeg, Mathf.Repeat(a.RollAngle, 360f), 8f, "havada bas one dalis");
            Assert.Less(Mathf.Abs(a.S), 0.15f, "dalis: dikey uzamis yumurta degil");
            Assert.Greater(a.Chin01, 0.9f, "dalista cene kalkik (yuz ileri)");
            a.OnLanded();
            a.OnSlid();
            a.SlideDiving = false;
            Assert.AreEqual(PufoSlidePhase.Roll, a.SlidePhase, "havadan: hazirlik yok");
            float minSA = 1f;
            for (int i = 0; i < 60; i++) { a.Advance(Dt); minSA = Mathf.Min(minSA, a.S); }
            Assert.AreEqual(PufoSlidePhase.Hold, a.SlidePhase);
            // Havadan temas tok: inis ezilmesi (dusus hizindan) kaymaya tasinir; yerden girişte hazirliktan sonra ezilme yok
            Assert.Less(minSA, minSAfterTuckG - 0.1f, "havadan temas daha tok (inis ezilmesi)");
        }

        [Test]
        public void DiveCancelled_ReturnsUprightForward()
        {
            PufoRig rig = NewRig();
            rig.OnJumped();
            Run(rig, 0.2f);
            rig.SlideDiving = true;
            Run(rig, 0.15f);
            rig.SlideDiving = false; // ziplama tamponu egilmeyi iptal etti
            Assert.AreEqual(PufoSlidePhase.None, rig.SlidePhase);
            float prev = rig.RollAngle, total = 0f;
            for (int i = 0; i < 90; i++)
            {
                rig.Advance(Dt);
                float d = Mathf.DeltaAngle(prev, rig.RollAngle);
                Assert.Less(Mathf.Abs(d), 20f, "kare basina donus sinirli (sicrama yok)");
                total += d;
                prev = rig.RollAngle;
            }
            Assert.AreEqual(0f, Mathf.DeltaAngle(rig.RollAngle, 0f), 3f);
            Assert.Greater(total, -120f, "kisa yoldan dik (tam tur geri sarma yok)");
        }

        // ------------------------------------------------------------------ Yarida tutma (30 / 60 / 144 Hz)

        private struct Trace
        {
            public float MaxCenterStep, MaxScaleStep, MaxTuftStep, MaxAngleRate;
            public float RollAt1, SAt1, ThickAt1;
            public Vector3 CenterAt1, CenterAt2;
            public PufoSlidePhase PhaseAt1;
            public string ScaleStepNote, TuftStepNote;
            public float RunMaxY, RunMaxSide, SlideMaxY, SlideMaxAspect;
        }

        // Senaryolar: 0 = kayarken zipla, 1 = zipla + havada egil (dalis) + inince kizak, 2 = kayma bitmeden yeniden egil,
        // 3 = havada egil sonra iptal (ziplama tamponu), 4 = ziplarken (havada) Slid olayi, 5 = taban: duz ziplama (kaymasiz),
        // 6 = kalkarken (dogrulma yarida) yeniden egil, 7 = tavan altinda bekleyen kayma (kalan oran 0'da 0,8 sn).
        private Trace RunScenario(int scenario, float dt)
        {
            PufoRig rig = NewRig();
            Transform root = rig.transform.parent;
            float t = 0f, y = 0f, vy = 0f;
            bool air = false, diving = false, sliding = false, firedA = false, firedB = false, postSlide = false;
            float slideStart = 0f;
            var tr = new Trace();
            Vector3 prevC = rig.BodyCenter - rig.transform.position;
            Vector3 prevS = rig.Body.localScale;
            Vector3 prevT = Find(rig, "Tuft").localPosition;
            Quaternion prevR = rig.Body.localRotation;

            System.Action jump = () => { air = true; vy = PlayerTuning.BaseJumpForce; postSlide = false; rig.OnJumped(); };
            System.Action slide = () => { sliding = true; slideStart = t; postSlide = false; rig.OnSlid(); };

            switch (scenario)
            {
                case 0: case 2: case 6: case 7: slide(); break;
                default: jump(); break;
            }

            int n = Mathf.RoundToInt(2f / dt);
            for (int f = 0; f < n; f++)
            {
                // olaylar simule zamanda (kare sinirinda)
                if (scenario == 0 && !firedA && t >= 0.3f) { firedA = true; sliding = false; rig.OnSlideEnded(); postSlide = true; jump(); }
                if (scenario == 1 && !firedA && t >= 0.25f) { firedA = true; diving = true; }
                if (scenario == 2 && !firedA && t >= 0.6f) { firedA = true; slideStart = t; } // tazelendi
                if (scenario == 3 && !firedA && t >= 0.2f) { firedA = true; diving = true; }
                if (scenario == 3 && !firedB && t >= 0.3f) { firedB = true; diving = false; }
                if (scenario == 4 && !firedA && t >= 0.25f) { firedA = true; slide(); }
                if (scenario == 6 && sliding == false && !firedB && t >= PlayerTuning.SlideSeconds + 0.06f) { firedB = true; slide(); }

                // basit fizik (yalniz rig koku; oyun fizigi degil)
                if (air)
                {
                    vy -= 9.81f * dt;
                    if (diving) vy = Mathf.Max(-18f, vy - 120f * dt);
                    y += vy * dt;
                    if (y <= 0f)
                    {
                        y = 0f; vy = 0f; air = false;
                        rig.OnLanded();
                        if (diving) { diving = false; slide(); }
                    }
                }
                float wait = scenario == 7 ? 0.8f : 0f; // tavan altinda bekleyen kayma: sure dolar, kalkis gecikir
                if (sliding && !air && t - slideStart >= PlayerTuning.SlideSeconds + wait)
                {
                    sliding = false;
                    postSlide = rig.State == PufoState.Slide; // yalniz gercekten kaymadan cikiliyorsa
                    rig.OnSlideEnded();
                }
                root.position = new Vector3(0f, y, 0f);
                rig.SlideDiving = diving && air;
                rig.SlideRemaining01 = sliding ? Mathf.Clamp01(1f - (t - slideStart) / PlayerTuning.SlideSeconds) : 1f;

                rig.Advance(dt);
                t += dt;

                Vector3 c = rig.BodyCenter - rig.transform.position;
                Vector3 s = rig.Body.localScale;
                Vector3 tp = Find(rig, "Tuft").localPosition;
                Quaternion r = rig.Body.localRotation;
                Assert.IsFalse(float.IsNaN(c.x + c.y + c.z + s.x + s.y + s.z + r.x + r.w), "NaN, senaryo " + scenario + " kare " + f);
                tr.MaxCenterStep = Mathf.Max(tr.MaxCenterStep, (c - prevC).magnitude);
                if ((s - prevS).magnitude > tr.MaxScaleStep) tr.ScaleStepNote = "t=" + t.ToString("F3") + " d=" + (s - prevS).ToString("F3") + " evre " + rig.SlidePhase + " durum " + rig.State;
                tr.MaxScaleStep = Mathf.Max(tr.MaxScaleStep, (s - prevS).magnitude);
                if ((tp - prevT).magnitude > tr.MaxTuftStep) tr.TuftStepNote = "t=" + t.ToString("F3") + " evre " + rig.SlidePhase + " durum " + rig.State;
                tr.MaxTuftStep = Mathf.Max(tr.MaxTuftStep, (tp - prevT).magnitude);
                tr.MaxAngleRate = Mathf.Max(tr.MaxAngleRate, Quaternion.Angle(prevR, r) / dt);
                prevC = c; prevS = s; prevT = tp; prevR = r;

                // Olcut: kayma sonrasi Run karelerinde uzama ve yan donus; kayma karelerinde uzama/en-boy
                if (rig.State == PufoState.Run && postSlide) // kayma bitisinden sonraki kosu (bir sonraki ziplama/egilmeye dek)
                {
                    tr.RunMaxY = Mathf.Max(tr.RunMaxY, s.y);
                    tr.RunMaxSide = Mathf.Max(tr.RunMaxSide, Mathf.Abs(rig.SideYawDeg));
                }
                if (rig.State == PufoState.Slide && rig.SlidePhase == PufoSlidePhase.Hold) // tutus/temas (temas sonrasi)
                {
                    tr.SlideMaxY = Mathf.Max(tr.SlideMaxY, s.y);
                    tr.SlideMaxAspect = Mathf.Max(tr.SlideMaxAspect, s.y / Mathf.Min(s.x, s.z));
                }

                if (Mathf.Abs(t - 1f) < 0.5f * dt)
                {
                    tr.RollAt1 = rig.RollAngle; tr.SAt1 = rig.S; tr.ThickAt1 = rig.StretchZ;
                    tr.CenterAt1 = c; tr.PhaseAt1 = rig.SlidePhase;
                }
            }
            tr.CenterAt2 = prevC;
            return tr;
        }

        [Test]
        public void MidFlightGrab_NoJumps_SameResultAt30_60_144Hz([Values(0, 1, 2, 3, 4, 6, 7)] int scenario)
        {
            float[] rates = { 30f, 60f, 144f };
            var traces = new Trace[rates.Length];
            for (int k = 0; k < rates.Length; k++)
            {
                Trace tr = RunScenario(scenario, 1f / rates[k]);
                traces[k] = tr;
                string at = " (senaryo " + scenario + ", " + rates[k] + " Hz)";
                Debug.Log("[SLIDE-GRAB]" + at + " merkez " + tr.MaxCenterStep.ToString("F3") + " olcek " + tr.MaxScaleStep.ToString("F3")
                          + " tutam " + tr.MaxTuftStep.ToString("F3") + " donus " + tr.MaxAngleRate.ToString("F0") + " der/sn; en buyuk olcek adimi " + tr.ScaleStepNote + "; en buyuk tutam adimi " + tr.TuftStepNote);
            }
            // Olcut: kayma-yalniz senaryolarda (2, 6) govde merkezi ve olcek adimi her hizda <= 0,2 / kare. Ziplama
            // iceren senaryolarda ziplamanin KENDI kalkisi (taban 5: kaymasiz duz ziplama) 60 Hz'de zaten ~0,34 olcek
            // adimi yapar ("firlayan jole", mevcut davranis): orada olcut tabanin en cok %30 ustu (kayma sicrama eklemez).
            // Donus: duz ziplama taklasinin kare adimini asmaz. Tutam: kayma-yalniz senaryolarda <= 12 m/sn.
            bool slideOnly = scenario == 2 || scenario == 6 || scenario == 7;
            for (int k = 0; k < rates.Length; k++)
            {
                Trace tr = traces[k];
                string at = " (senaryo " + scenario + ", " + rates[k] + " Hz)";
                Debug.Log("[SLIDE-RUNPOSE]" + at + " Run y en cok " + tr.RunMaxY.ToString("F3") + ", Run yan donus en cok " + tr.RunMaxSide.ToString("F1")
                          + ", kayma y en cok " + tr.SlideMaxY.ToString("F3") + ", kayma en/boy en cok " + tr.SlideMaxAspect.ToString("F2"));
                Assert.LessOrEqual(tr.RunMaxY, 1.1f, "Run evresinde her karede y <= 1,1" + at);
                Assert.LessOrEqual(tr.RunMaxSide, 30f, "Run evresinde her karede yan donus <= 30 derece" + at);
                Assert.LessOrEqual(tr.SlideMaxY, 1.3f + 0.002f, "kayma/temas y <= 1,3" + at);
                Assert.LessOrEqual(tr.SlideMaxAspect, 2.1f, "kayma en/boy <= 2,1" + at);
            }
            for (int k = 0; k < rates.Length; k++)
            {
                Trace tr = traces[k];
                string at = " (senaryo " + scenario + ", " + rates[k] + " Hz)";
                float capC = 0.2f, capS = 0.2f;
                Trace b = RunScenario(5, 1f / rates[k]);
                if (!slideOnly)
                {
                    capC = Mathf.Max(capC, 1.3f * b.MaxCenterStep);
                    capS = Mathf.Max(capS, 1.3f * b.MaxScaleStep);
                }
                Assert.LessOrEqual(tr.MaxCenterStep, capC, "govde merkezi kare adimi" + at);
                Assert.LessOrEqual(tr.MaxScaleStep, capS, "olcek kare adimi" + at);
                // tutam basa bagli: dalista bas ~80 derece doner, tutam yaricap boyunca supurulur; olcut hiz: <= 12 m/sn
                // (60 Hz'de 0,2 m / kare). Kopma/sicrama (bir karede tasinma) bunu asar.
                if (slideOnly) Assert.LessOrEqual(tr.MaxTuftStep, 12f * (1f / rates[k]), "tutam kare adimi (sicramaz)" + at);
                // donus (derece; 0,2 m olcutu burada anlamsiz): duz ziplama taklasinin kare adimini asmaz (ayni hiz, %5 sayisal pay)
                Assert.LessOrEqual(tr.MaxAngleRate, 1.05f * b.MaxAngleRate, "donus kare adimi duz ziplama taklasini asmaz" + at);
            }
            for (int k = 1; k < rates.Length; k++)
            {
                string at = " (senaryo " + scenario + ", " + rates[k] + " Hz vs 30 Hz)";
                Assert.AreEqual(traces[0].PhaseAt1, traces[k].PhaseAt1, "evre t=1" + at);
                Assert.AreEqual(0f, Mathf.DeltaAngle(traces[0].RollAt1, traces[k].RollAt1), 8f, "takla acisi t=1" + at);
                Assert.AreEqual(traces[0].SAt1, traces[k].SAt1, 0.06f, "s t=1" + at);
                Assert.AreEqual(traces[0].ThickAt1, traces[k].ThickAt1, 0.06f, "kalinlik t=1" + at);
                Assert.Less((traces[0].CenterAt1 - traces[k].CenterAt1).magnitude, 0.06f, "govde merkezi t=1" + at);
                Assert.Less((traces[0].CenterAt2 - traces[k].CenterAt2).magnitude, 0.06f, "govde merkezi t=2" + at);
            }
        }
    }
}
