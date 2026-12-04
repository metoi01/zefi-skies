using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    /// <summary>
    /// Uzun kuyruk: parca sayisi ve incelme, uzunluk/yukseklik siniri (kamera arkada: yol, engel ve coin kapanmasin),
    /// kayma pozunda govdeye toplanma, hareketi azalt'ta durgun, sallanma ve ikincil hareket (uc kokten gec), 30/60/144 Hz
    /// ayni egri, yarida tutmada sicrama yok, mesh ve cizim butcesi. Rig duzenleyicide kurulur; Advance elle cagrilir.
    /// </summary>
    public class PufoTailTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _roots = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            var mats = new HashSet<Material>();
            var meshes = new HashSet<Mesh>();
            foreach (var root in _roots)
            {
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null && mf.sharedMesh.name == "PufoTail") meshes.Add(mf.sharedMesh);
                Object.DestroyImmediate(root);
            }
            foreach (var m in mats) Object.DestroyImmediate(m);
            foreach (var m in meshes) Object.DestroyImmediate(m);
            _roots.Clear();
        }

        private PufoRig NewRig(PufoState state = PufoState.Run, float speed = 0.6f)
        {
            var root = new GameObject("PufoTailTestRoot");
            _roots.Add(root);
            PufoRig rig = PufoFactory.Create(root.transform);
            rig.RunSpeed01 = speed;
            rig.SetState(state);
            return rig;
        }

        private static void Run(PufoRig rig, float seconds, float dt, System.Action<float> perFrame = null)
        {
            int n = Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < n; i++)
            {
                rig.Advance(dt);
                perFrame?.Invoke(dt);
            }
        }

        private static Transform Find(PufoRig rig, string name)
        {
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        // ------------------------------------------------------------------ Bicim

        [Test]
        public void Tail_HasFiveToSevenSegments_TaperingToATuft()
        {
            PufoRig rig = NewRig();
            Assert.That(rig.TailSegmentCount, Is.InRange(5, 7), "parcali kuyruk (5-7 parca)");
            Assert.AreEqual(PufoTuning.TailSegments, rig.TailSegmentCount);
            for (int i = 1; i < PufoTuning.TailSegments; i++)
                Assert.Less(PufoMath.TailSegmentLength(i), PufoMath.TailSegmentLength(i - 1), "parcalar uca dogru kisalir");
            for (int j = 1; j <= PufoTuning.TailSegments; j++)
                Assert.Less(PufoMath.TailRadius(j), PufoMath.TailRadius(j - 1), "uca dogru incelir");
            Assert.Greater(PufoTuning.TailTuftRadius, 2f * PufoMath.TailRadius(PufoTuning.TailSegments), "ucta belirgin tutam");
            Assert.GreaterOrEqual(PufoMath.TailArcLength(), 0.6f, "uzun kuyruk (eski kuyruk 0,2 m kureydi)");
        }

        [Test]
        public void Tail_LengthBound_AtMostMaxReach_AndUnderOneMetre()
        {
            Assert.LessOrEqual(PufoTuning.TailMaxReach, 1.0f, "kuyruk erisimi en cok 1 m");
            Assert.LessOrEqual(PufoMath.TailReachBound(), PufoTuning.TailMaxReach,
                "dumduz uzansa bile kokten en uzak nokta (yay boyu + tutam) siniri asmaz");
        }

        [Test]
        public void Tail_MeasuredReach_StaysUnderBound_InEveryPose()
        {
            PufoRig rig = NewRig(PufoState.Run, 1f);
            float max = 0f, front = float.MinValue;
            bool hit = false;
            System.Action<float> track = _ =>
            {
                max = Mathf.Max(max, rig.TailReachNow());
                // carpmada govde yarim tur doner (kuyruk dogal olarak one gelir): yalniz kosu yonune bakarken
                if (!hit) front = Mathf.Max(front, rig.TailFrontNow());
            };
            Run(rig, 2f, Dt, track);
            rig.OnLaneChanged(2); Run(rig, 0.5f, Dt, track);
            rig.OnLaneChanged(0); Run(rig, 0.5f, Dt, track);
            rig.OnJumped(); Run(rig, 0.8f, Dt, track);
            rig.OnLanded(); Run(rig, 0.6f, Dt, track);
            rig.Stagger(1f); Run(rig, 0.6f, Dt, track);
            rig.SetState(PufoState.Idle); Run(rig, 3f, Dt, track);
            rig.SetPuff(1f); Run(rig, 1f, Dt, track);
            hit = true;
            rig.OnHit(); Run(rig, 1.5f, Dt, track);
            Debug.Log("[TAIL] en uzak nokta " + max.ToString("F3") + " m (sinir " + PufoTuning.TailMaxReach + "), en one kose z "
                      + front.ToString("F3") + " m");
            Assert.Greater(max, 0.6f, "kuyruk gercekten uzun");
            Assert.LessOrEqual(max, PufoTuning.TailMaxReach + 1e-3f);
            // govde merkezinin onune (yol tarafina) gecmez: kuyruk hep govdenin arkasinda
            Assert.Less(front, 0f, "kuyruk kosu yonunde govde merkezinin onune uzanmaz");
        }

        [TestCase(PufoState.Idle, 0f)]
        [TestCase(PufoState.Run, 0.35f)]
        [TestCase(PufoState.Run, 1f)]
        public void Tail_CurlsUpBehindBody_WithinBodyHeight(PufoState state, float speed)
        {
            // Kamera yukaridan ve arkadan bakar: govdenin gerisinde ve alcakta kalan kuyruk ekranda govde tabanina gomulur.
            // Kuyruk bu yuzden govdenin arkasinda yukari kivrilir; tepe govde tepesinin altinda kalir (bas silueti ve yol
            // kapanmaz), tutam yerden kalkik ve govde tepesinin belirgin altinda.
            PufoRig rig = NewRig(state, speed);
            float top = float.MinValue, tuftHi = float.MinValue, tuftLo = float.MaxValue;
            // bekleme sekmesi tum govdeyi kaldirir: yukseklik sekme tabanina gore
            Run(rig, 4f, Dt, _ =>
            {
                top = Mathf.Max(top, rig.TailTopNow() - rig.HopHeight);
                float ty = rig.TailTuftLocal.y - rig.HopHeight;
                tuftHi = Mathf.Max(tuftHi, ty);
                tuftLo = Mathf.Min(tuftLo, ty);
            });
            float bodyTop = 0.06f + 1.2f; // govde kaldirma + yumurta boyu (rig yerel)
            Debug.Log("[TAIL] " + state + " hiz " + speed + ": en yuksek nokta " + top.ToString("F3") + " m, tutam merkezi "
                      + tuftLo.ToString("F3") + "-" + tuftHi.ToString("F3") + " m (govde tepesi " + bodyTop.ToString("F2") + ")");
            Assert.LessOrEqual(top, PufoTuning.TailMaxHeight, "kuyruk tepesi govde tepesinin altinda");
            Assert.Less(PufoTuning.TailMaxHeight, bodyTop, "sinir bas siluetinin altinda");
            Assert.LessOrEqual(tuftHi, PufoTuning.TailTuftMaxHeight, "tutam govde tepesinin belirgin altinda");
            // sarkan eski pozlarda tutam merkezi 0,42-0,6 m'de, ekranda ayak hizasinda okunuyordu
            Assert.GreaterOrEqual(tuftLo, PufoTuning.TailTuftMinHeight, "tutam yerden kalkik, govdenin arkasinda yukarida");
        }

        // Oyun kamerasi (Level sahnesi): oyuncunun 8,6 m gerisinde, 5,4 m yukarida, 7,8 derece asagi egik, dikey FOV 60,
        // dikey 9:16 ic cozunurluk (180x320). CameraFollow x'i oyuncuya kismen izler; burada oyuncu x = 0.
        private Camera GameCamera()
        {
            var go = new GameObject("TailTestGameCam");
            _roots.Add(go);
            Camera cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = 60f;
            cam.aspect = 180f / 320f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            go.transform.SetPositionAndRotation(new Vector3(0f, 5.4f, -8.6f), Quaternion.Euler(7.81f, 0f, 0f));
            return cam;
        }

        [TestCase(1f)]
        [TestCase(0.35f)]
        public void Tail_FromGameCamera_TuftLeavesBodySilhouette_ButNotOverHead(float speed)
        {
            // Arkadan bakan oyun kamerasinda kuyruk okunur olmali: sallanmanin en az bir ucunda tutam merkezi govde siluetinin
            // DISINA cikar. Bas siluetinin (govde y >= 0,95) ustune binmez; govde merkezinin onune gecmez.
            PufoRig rig = NewRig(PufoState.Run, speed);
            Camera cam = GameCamera();
            Run(rig, 1f, Dt);
            Transform rt = rig.transform;
            float bodyMin = float.MaxValue, bodyMax = float.MinValue;
            for (float y = 0.06f; y <= 1.26f; y += 0.05f)
                foreach (float x in new[] { -PufoTuning.BodyHalfXZ, PufoTuning.BodyHalfXZ })
                {
                    float vx = cam.WorldToViewportPoint(rt.TransformPoint(new Vector3(x, y, 0f))).x;
                    bodyMin = Mathf.Min(bodyMin, vx);
                    bodyMax = Mathf.Max(bodyMax, vx);
                }
            float headY = cam.WorldToViewportPoint(rt.TransformPoint(new Vector3(0f, 0.95f, 0f))).y;
            float tuftMin = float.MaxValue, tuftMax = float.MinValue, tuftTop = float.MinValue, maxAbsX = 0f;
            Run(rig, 4f, Dt, _ =>
            {
                Vector3 c = rig.TailTuftLocal;
                Vector3 v = cam.WorldToViewportPoint(rt.TransformPoint(c));
                tuftMin = Mathf.Min(tuftMin, v.x);
                tuftMax = Mathf.Max(tuftMax, v.x);
                tuftTop = Mathf.Max(tuftTop, v.y);
                maxAbsX = Mathf.Max(maxAbsX, Mathf.Abs(c.x));
            });
            float outside = Mathf.Max(tuftMax - bodyMax, bodyMin - tuftMin) * 180f; // ic piksel (180 genis)
            Debug.Log("[TAIL] kamera hiz " + speed + ": govde ekran x " + bodyMin.ToString("F3") + "-" + bodyMax.ToString("F3")
                      + ", tutam ekran x " + tuftMin.ToString("F3") + "-" + tuftMax.ToString("F3") + " (siluet disi en cok "
                      + outside.ToString("F1") + " ic piksel), tutam |x| en cok " + maxAbsX.ToString("F2") + " m, tutam ekran y en cok "
                      + tuftTop.ToString("F3") + " / bas cizgisi " + headY.ToString("F3"));
            Assert.Greater(outside, 3f, "sallanmanin bir ucunda tutam merkezi govde siluetinin disinda (>= 3 ic piksel)");
            Assert.Less(tuftTop, headY, "tutam bas siluetinin ustune binmez");
        }

        // ------------------------------------------------------------------ Hareket

        private static float TipYawRange(PufoRig rig, float seconds)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            int tip = rig.TailSegmentCount - 1;
            Run(rig, seconds, Dt, _ => { lo = Mathf.Min(lo, rig.TailYawDeg(tip)); hi = Mathf.Max(hi, rig.TailYawDeg(tip)); });
            return hi - lo;
        }

        [Test]
        public void Tail_WagsSlowlyWhenIdle_AndRhythmicallyWhenRunning_AmplitudeGrowsWithSpeed()
        {
            PufoRig idle = NewRig(PufoState.Idle, 0f);
            Run(idle, 2f, Dt);
            float idleRange = TipYawRange(idle, 4f);

            PufoRig slow = NewRig(PufoState.Run, 0.2f);
            Run(slow, 2f, Dt);
            float slowRange = TipYawRange(slow, 4f);

            PufoRig fast = NewRig(PufoState.Run, 1f);
            Run(fast, 2f, Dt);
            float fastRange = TipYawRange(fast, 4f);

            Debug.Log("[TAIL] uc yaw araligi: bekleme " + idleRange.ToString("F1") + ", kosu 0,2 " + slowRange.ToString("F1") + ", kosu 1 " + fastRange.ToString("F1"));
            Assert.Greater(idleRange, 20f, "beklerken gorunur sallanma");
            Assert.Greater(slowRange, 20f);
            Assert.Greater(fastRange, slowRange + 5f, "kosuda genlik hizla buyur");
        }

        [Test]
        public void Tail_LaneChange_SwingsOpposite_TipCatchesUpLater()
        {
            // Iki ayni rig (ayni sallanma fazi); yalniz biri serit degistirir: fark = serit tepkisi
            PufoRig rig = NewRig(PufoState.Run, 0.6f);
            PufoRig control = NewRig(PufoState.Run, 0.6f);
            Run(rig, 2f, Dt);
            Run(control, 2f, Dt);
            Transform tr = rig.transform;
            int tip = rig.TailSegmentCount - 1;
            rig.OnLaneChanged(2); // saga (+x)
            float rootMin = 0f, tipMin = 0f, last = 0f;
            int rootAt = -1, tipAt = -1;
            for (int f = 0; f < 150; f++)
            {
                // 0,2 sn boyunca 12,5 m/sn saga (2,5 m serit)
                if (f < 12) tr.position += new Vector3(12.5f * Dt, 0f, 0f);
                rig.Advance(Dt);
                control.Advance(Dt);
                float r = rig.TailYawDeg(0) - control.TailYawDeg(0), t = rig.TailYawDeg(tip) - control.TailYawDeg(tip);
                if (r < rootMin) { rootMin = r; rootAt = f; }
                if (t < tipMin) { tipMin = t; tipAt = f; }
                last = t;
            }
            Debug.Log("[TAIL] serit: kok tepe " + rootMin.ToString("F1") + " derece @" + rootAt + ", uc tepe " + tipMin.ToString("F1") + " derece @" + tipAt + ", 2,5 sn sonra " + last.ToString("F2"));
            Assert.Less(rootMin, -10f, "kok hareketin tersine savrulur");
            Assert.Less(tipMin, -10f, "uc da savrulur");
            Assert.Greater(tipAt, rootAt + 3, "uc kokten gec yetisir (ikincil hareket)");
            Assert.Less(Mathf.Abs(last), 3f, "sonra yerine oturur");
        }

        [Test]
        public void Tail_Jump_WavesInTheAir_TipStaysBehind()
        {
            // Kuyruk zaten yukari kivrik: havada kok biraz daha kalkar ve dikey dalga uca yurur; uc dikeyi pek gecmez
            // (govdenin ustunden one, yol tarafina donmez).
            PufoRig rig = NewRig(PufoState.Run, 0.6f);
            Run(rig, 2f, Dt);
            float rest = rig.TailPitchDeg(0);
            rig.OnJumped();
            float maxRoot = float.MinValue, tipLo = float.MaxValue, tipHi = float.MinValue;
            int tip = rig.TailSegmentCount - 1;
            Run(rig, 0.8f, Dt, _ =>
            {
                maxRoot = Mathf.Max(maxRoot, rig.TailPitchDeg(0));
                tipLo = Mathf.Min(tipLo, rig.TailPitchDeg(tip));
                tipHi = Mathf.Max(tipHi, rig.TailPitchDeg(tip));
            });
            Debug.Log("[TAIL] ziplama: kok en cok " + maxRoot.ToString("F1") + " (dinlenme " + rest.ToString("F1") + "), uc "
                      + tipLo.ToString("F1") + "-" + tipHi.ToString("F1") + " derece");
            Assert.Greater(maxRoot, rest + 5f, "havada kok yukari kalkar");
            Assert.Greater(tipHi - tipLo, 10f, "uc dikey dalgalanir");
            Assert.Less(tipHi, 110f, "uc dikeyi pek gecmez (one donmez)");
        }

        [Test]
        public void Tail_Hit_GoesLimpAndDroops()
        {
            PufoRig rig = NewRig(PufoState.Run, 0.6f);
            Run(rig, 1f, Dt);
            rig.OnHit();
            Run(rig, 3f, Dt);
            Assert.AreEqual(PufoTuning.TailRootPitchDeg + PufoTuning.TailHitDroopDeg, rig.TailPitchDeg(0), 2f, "kok sarkar");
            Assert.Less(rig.TailPitchDeg(rig.TailSegmentCount - 1), PufoTuning.TailRootPitchDeg + PufoTuning.TailCurlDeg * (rig.TailSegmentCount - 1) - 10f, "uc da sarkar");
        }

        [Test]
        public void Tail_SlidePose_TucksIntoBody()
        {
            PufoRig rig = NewRig(PufoState.Run, 0.6f);
            Run(rig, 1f, Dt);
            float runReach = rig.TailReachNow();
            rig.OnSlid();
            float maxReach = 0f;
            Run(rig, 1.5f, Dt);
            Run(rig, 0.5f, Dt, _ => maxReach = Mathf.Max(maxReach, rig.TailReachNow()));
            // toplanmis kuyruk: govde icinde kucuk tutam (eski kuyruk gibi). Tutam merkezi govde elipsoidinin icinde.
            Vector3 c = rig.Body.InverseTransformPoint(rig.transform.TransformPoint(rig.TailTuftLocal));
            float e = (c.x * c.x) / 0.25f + (c.y - 0.6f) * (c.y - 0.6f) / 0.36f + (c.z * c.z) / 0.25f;
            Debug.Log("[TAIL] kayma: kosuda uzanim " + runReach.ToString("F3") + ", kizakta en cok " + maxReach.ToString("F3") + ", tutam elipsoid olcusu " + e.ToString("F2"));
            Assert.Less(maxReach, 0.2f, "kizakta kuyruk govdeye toplanir");
            Assert.Less(e, 1f, "tutam merkezi govdenin icinde");
        }

        [Test]
        public void Tail_ReducedMotion_IsStillAtRest()
        {
            PufoRig rig = NewRig(PufoState.Run, 1f);
            rig.ReducedMotion = true;
            int n = rig.TailSegmentCount;
            Run(rig, 0.1f, Dt);
            var yaw0 = new float[n];
            var pitch0 = new float[n];
            for (int i = 0; i < n; i++) { yaw0[i] = rig.TailYawDeg(i); pitch0[i] = rig.TailPitchDeg(i); }
            float maxDev = 0f;
            System.Action<float> check = _ =>
            {
                for (int i = 0; i < n; i++)
                    maxDev = Mathf.Max(maxDev, Mathf.Abs(rig.TailYawDeg(i) - yaw0[i]), Mathf.Abs(rig.TailPitchDeg(i) - pitch0[i]));
            };
            Run(rig, 2f, Dt, check);
            rig.OnLaneChanged(2); Run(rig, 0.5f, Dt, check);
            rig.OnJumped(); Run(rig, 0.5f, Dt, check);
            rig.Stagger(1f); Run(rig, 0.5f, Dt, check);
            Assert.AreEqual(0f, maxDev, 1e-4f, "hareketi azalt: kuyruk sallanmaz, durgun");
            for (int i = 0; i < n; i++)
            {
                Assert.AreEqual(PufoTuning.TailYawBiasDeg, yaw0[i], 1e-4f, "dinlenme: kalici yan egim");
                Assert.AreEqual(PufoTuning.TailRootPitchDeg + i * PufoTuning.TailCurlDeg, pitch0[i], 1e-4f, "dinlenme pozu");
            }
        }

        // ------------------------------------------------------------------ Kare hizi ve yarida tutma

        // Ayni senaryo (kosu sallanmasi + serit degisimi + ziplama): olaylar ve rig hareketi zamanin fonksiyonu.
        // Donus: her kare sonundaki (zaman, uc yaw) ciftleri.
        private List<Vector2> Scenario(float dt)
        {
            PufoRig rig = NewRig(PufoState.Run, 0.7f);
            var trace = new List<Vector2>();
            int frames = Mathf.RoundToInt(3f / dt);
            int tip = rig.TailSegmentCount - 1;
            bool lane = false, jump = false;
            for (int f = 0; f < frames; f++)
            {
                float t = f * dt; // bu karenin basi
                if (!lane && t >= 1f - 1e-4f) { lane = true; rig.OnLaneChanged(2); }
                // olay anlari 1/6 sn'nin katlari: 30, 60 ve 144 Hz'de tam kare sinirinda (1,6 sn 144 Hz'de 4 ms kayiyordu)
                if (!jump && t >= 1.5f - 1e-4f) { jump = true; rig.OnJumped(); }
                float tEnd = t + dt;
                float x = Mathf.Clamp01((tEnd - 1f) / 0.2f) * 2.5f; // serit: 0,2 sn'de 2,5 m
                rig.transform.position = new Vector3(x, 0f, 0f);
                rig.Advance(dt);
                trace.Add(new Vector2(tEnd, rig.TailYawDeg(tip)));
            }
            return trace;
        }

        private static float At(List<Vector2> trace, float t)
        {
            for (int i = 1; i < trace.Count; i++)
                if (trace[i].x >= t)
                {
                    float u = Mathf.InverseLerp(trace[i - 1].x, trace[i].x, t);
                    return Mathf.Lerp(trace[i - 1].y, trace[i].y, u);
                }
            return trace[trace.Count - 1].y;
        }

        [TestCase(30)]
        [TestCase(144)]
        public void Tail_SameMotion_AtFrameRate_As60Hz(int hz)
        {
            List<Vector2> reference = Scenario(1f / 60f);
            List<Vector2> other = Scenario(1f / hz);
            float diff = 0f, amp = 0f;
            // 0,1 sn'den sonra her 1/30 sn (iki egri de o ana dogrusal ara degerle)
            for (float t = 0.1f; t <= 2.95f; t += 1f / 30f)
            {
                float a = At(reference, t), b = At(other, t);
                diff = Mathf.Max(diff, Mathf.Abs(a - b));
                amp = Mathf.Max(amp, Mathf.Abs(a));
            }
            Debug.Log("[TAIL] " + hz + " Hz: uc yaw genlik " + amp.ToString("F1") + " derece, 60 Hz'den en buyuk fark " + diff.ToString("F2") + " derece");
            Assert.Greater(amp, 10f, "senaryo gercekten hareketli");
            // tolerans genlige oranli: genligin %5'i (en az 1,5 derece). Tek adimli zincir %15'in ustunu verir.
            Assert.Less(diff, Mathf.Max(1.5f, 0.05f * amp), hz + " Hz ile 60 Hz ayni egri (zaman adimindan bagimsiz)");
        }

        // Senaryo: savrulmanin ortasinda poz degisir (ziplama, havada dalis, dalista serit, inis + kayma, kalkis, carpma).
        // Olaylar sabit ZAMANLARDA. Donus: kare basina en buyuk tutam adimi (m, rig yerel) ve en buyuk aci adimi (derece).
        private void MidFlightSteps(float dt, out float tuftStep, out float angleStep)
        {
            PufoRig rig = NewRig(PufoState.Run, 0.8f);
            Run(rig, 1f, dt);
            int n = rig.TailSegmentCount;
            var prevY = new float[n];
            var prevP = new float[n];
            Vector3 prevTuft = rig.TailTuftLocal;
            for (int i = 0; i < n; i++) { prevY[i] = rig.TailYawDeg(i); prevP[i] = rig.TailPitchDeg(i); }
            float ts = 0f, an = 0f;
            float[] at = { 0f, 0.13f, 0.30f, 0.40f, 0.50f, 0.83f, 0.93f };
            int next = 0;
            int frames = Mathf.RoundToInt(1.5f / dt);
            for (int f = 0; f < frames; f++)
            {
                float t = f * dt;
                while (next < at.Length && t >= at[next] - 1e-4f)
                {
                    switch (next)
                    {
                        case 0: rig.OnLaneChanged(2); break;
                        case 1: rig.OnJumped(); break;
                        case 2: rig.SlideDiving = true; break;
                        case 3: rig.OnLaneChanged(1); break;
                        case 4: rig.SlideDiving = false; rig.OnLanded(); rig.OnSlid(); break;
                        case 5: rig.OnSlideEnded(); break;
                        case 6: rig.OnHit(); break;
                    }
                    next++;
                }
                rig.Advance(dt);
                ts = Mathf.Max(ts, (rig.TailTuftLocal - prevTuft).magnitude);
                prevTuft = rig.TailTuftLocal;
                for (int i = 0; i < n; i++)
                {
                    an = Mathf.Max(an, Mathf.Abs(rig.TailYawDeg(i) - prevY[i]), Mathf.Abs(rig.TailPitchDeg(i) - prevP[i]));
                    prevY[i] = rig.TailYawDeg(i); prevP[i] = rig.TailPitchDeg(i);
                }
            }
            tuftStep = ts;
            angleStep = an;
        }

        [Test]
        public void Tail_PoseChangeMidFlight_NoJump()
        {
            // Sicrama (sureksizlik) kare hizindan bagimsizdir; surekli hareketin kare adimi dt ile kuculur.
            // 240 Hz'de en buyuk adim 60 Hz'dekinin ~1/4'u olmali (sicrama olsaydi ikisi de ayni kalirdi).
            MidFlightSteps(1f / 60f, out float tuft60, out float ang60);
            MidFlightSteps(1f / 240f, out float tuft240, out float ang240);
            Debug.Log("[TAIL] yarida tutma: tutam adimi 60 Hz " + tuft60.ToString("F3") + " m / 240 Hz " + tuft240.ToString("F3")
                      + " m; aci adimi 60 Hz " + ang60.ToString("F2") + " / 240 Hz " + ang240.ToString("F2") + " derece");
            Assert.Less(tuft240, 0.4f * tuft60, "tutam konumu surekli (adim dt ile kuculur)");
            Assert.Less(ang240, 0.4f * ang60, "kuyruk acilari surekli (adim dt ile kuculur)");
            Assert.Less(tuft60, 0.3f, "60 Hz'de kare basina tutam adimi makul");
        }

        // ------------------------------------------------------------------ Butce ve gorunum

        [Test]
        public void Tail_MeshBudget_OneRenderer_NoExtraDrawCalls()
        {
            PufoRig rig = NewRig();
            Transform tail = Find(rig, "Tail");
            Assert.IsNotNull(tail);
            var renderer = tail.GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer);
            Assert.AreEqual(1, renderer.sharedMaterials.Length, "tek malzeme");
            Mesh mesh = tail.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(rig.TailMesh, mesh);
            Assert.AreEqual(1, mesh.subMeshCount, "tek alt mesh: tek cizim (+ kontur pasi, eski kuyruk kuresiyle ayni)");
            Assert.LessOrEqual(mesh.vertexCount, 128, "dusuk cozunurluk icin hafif mesh");
            Mesh sphere = Find(rig, "Belly").GetComponent<MeshFilter>().sharedMesh;
            Assert.Less(mesh.vertexCount, sphere.vertexCount, "eski kuyruk kuresinden (Unity kuresi) az kose");
            // Pufo cizici sayisi degismedi (eski kuyruk kuresinin yerini tek mesh aldi):
            // govde, gobek, 2 goz bebegi, 2 parilti, 14 sevinc noktasi, 2 yanak, kuyruk, 2 ayak, 3 tutam, golge = 29
            Assert.AreEqual(29, rig.GetComponentsInChildren<Renderer>(true).Length, "cizici sayisi sabit (+0 cizim)");
            Assert.AreEqual(0, rig.GetComponentsInChildren<Collider>(true).Length);
        }

        [Test]
        public void Tail_UsesBodyTone_TuftSlightlyLighter()
        {
            PufoRig rig = NewRig();
            Transform tail = Find(rig, "Tail");
            Material m = tail.GetComponent<Renderer>().sharedMaterial;
            Color baseCol = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.GetColor("_Color");
            Color[] cols = rig.TailMesh.colors;
            Color tube = cols[0] * baseCol;
            Color tuft = cols[cols.Length - 1] * baseCol;
            Color body = Palette.PufoBody, belly = Palette.PufoBelly;
            Assert.AreEqual(body.r, tube.r, 0.01f);
            Assert.AreEqual(body.g, tube.g, 0.01f);
            Assert.AreEqual(body.b, tube.b, 0.01f, "tup govde tonunda");
            float lb = PufoRig.Luminance(body), lt = PufoRig.Luminance(tuft), lc = PufoRig.Luminance(belly);
            Assert.Greater(lt, lb + 0.02f, "tutam govdeden acik");
            Assert.Less(lt, lc + 1e-3f, "tutam gobek kreminden acik degil (yeni renk yok)");
            if (m.HasProperty("_UseVertexColor")) Assert.AreEqual(1f, m.GetFloat("_UseVertexColor"));
        }
    }
}
