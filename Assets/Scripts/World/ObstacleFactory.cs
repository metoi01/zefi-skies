using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Engel nesneleri (ilkellerden, koseye renkli; MaterialPropertyBlock yok). Yerel koken: serit ortasi, yol yuzeyi
    /// (y = 0), engelin on yuzu (z = 0); engel +z yonunde derinligi kadar uzanir. Collider'lar trigger ve tasarim
    /// olculeriyle birebir. High/SwingBar direkleri collider'siz.
    /// Biyom derisi: Block/Low/High her biyomda ayri BICIM, renk lavanta ailesi + biyomun ThemeData alanlari
    /// (+-%8 ton; yeni hex yok). Yeni turler her biyomda o biyomun tonlariyla kurulur (dongude kaliplar karisik gelir).
    /// Malzeme: oynanis nesneleri konturlu (WorldMaterials.Outlined); yol parcasi gibi duranlar (Gap, BoostPad, ray)
    /// kontursuz tek pas (DecorFactory.WorldDecorMaterial = Bendrunner/PixelToonPlain). Mesh'ler paylasilir (onbellek).
    /// Sabah Block/Low/High (2026-12-01 yenilendi: lokum yigini, seker cubugu cit, bulut perde): kontur mesh'e pisirili,
    /// tek pasli OutlineShell malzemesi; gorsel "Visual" cocugunda ve ObstacleIdle ile nefes alir (collider kokte, sabit).
    /// Vagon (ObstacleKind.Wagon): gorsel WagonFactory'de (kontursuz tek pas, uzunluga gore paylasilan mesh);
    /// burada yalniz kayit: havuz nesnesi, ObstacleInfo ve yan duvar trigger'lari (SetWagon). Guverte collider'i YOK
    /// (zemin GroundField'dan analitik); yan duvarlar yerden yandan girisi (Stumble) yakalar.
    /// </summary>
    public static class ObstacleFactory
    {
        public const string ObstacleTag = "Obstacle";

        /// <summary>Gap deligi genisligi (m) = serit araligi; dusme algilayicisi bu genislikte.</summary>
        public const float GapHoleWidth = WorldLayout.LaneSpacing;

        /// <summary>Gap algilayici kutusunun yuksekligi (y -0,5..0): oyuncu merkezi delik ustundeyse yol yok.</summary>
        public const float GapSensorHeight = 0.5f;

        /// <summary>Gap algilayicisi her uctan bu kadar kisa (m): uzak kenara 0,3-0,6 m kala inen oyuncu dusmez.</summary>
        public const float GapSensorInset = 0.6f;

        /// <summary>Rampa gorsel yuzeyinin uzak kenar yuksekligi (m; collider ile ayni, 0 -> 0,6 egik).</summary>
        public const float RampRise = 0.6f;

        /// <summary>SpringPad gorsel ust yuzeyi (yukseltilmis disk, m).</summary>
        public const float SpringPadTopY = 0.62f;

        /// <summary>Tunnel yan duvar kalinligi ve yuksekligi (m).</summary>
        public const float TunnelWallThickness = 0.3f;
        public const float TunnelWallHeight = 2.0f;

        private static readonly Dictionary<int, Mesh> Meshes = new Dictionary<int, Mesh>();
        private static readonly List<BoxCollider> BoxBuffer = new List<BoxCollider>(3);

        public static GameObject Create(ObstacleKind kind)
        {
            return Create(kind, 0);
        }

        public static GameObject Create(ObstacleKind kind, int biome)
        {
            biome = Wrap(biome);
            GameObject go = new GameObject("Obstacle_" + kind + "_" + biome);
            bool hazard = IsHazard(kind);
            if (hazard) go.tag = ObstacleTag;
            if (HasIdle(kind, biome))
            {
                // Sabah Block/Low/High: gorsel nefes alan cocukta (tek renderer, tek pasli kabuk); kok collider'i yerinde.
                GameObject visual = new GameObject("Visual");
                visual.transform.SetParent(go.transform, false);
                visual.AddComponent<MeshFilter>().sharedMesh = GetMesh(kind, biome);
                visual.AddComponent<MeshRenderer>().sharedMaterial = MaterialFor(kind, biome);
                ObstacleIdle idle = go.AddComponent<ObstacleIdle>();
                idle.Visual = visual.transform;
                idle.Amplitude = IdleAmplitude(kind);
            }
            else if (kind != ObstacleKind.SpringPad) // SpringPad gorseli yaylanan cocukta
            {
                go.AddComponent<MeshFilter>().sharedMesh = GetMesh(kind, biome);
                go.AddComponent<MeshRenderer>().sharedMaterial = MaterialFor(kind, biome);
            }

            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            float w = WorldLayout.ObstacleWidth;
            switch (kind)
            {
                case ObstacleKind.Block:
                case ObstacleKind.MovingBlock:
                case ObstacleKind.Drop:
                    SetBox(box, w, 0f, WorldLayout.BlockHeight, ChunkLibrary.BlockDepth);
                    break;
                case ObstacleKind.Low:
                    SetBox(box, w, 0f, WorldLayout.LowHeight, ChunkLibrary.LowDepth);
                    break;
                case ObstacleKind.High:
                    SetBox(box, w, WorldLayout.HighBottom, WorldLayout.HighTop, ChunkLibrary.HighDepth);
                    break;
                case ObstacleKind.SpringPad:
                    SetBox(box, 2.4f, 0f, 0.3f, PassabilityTuning.SpringPadDepth);
                    break;
                case ObstacleKind.Ramp:
                    SetBox(box, 12f, 0f, 0.6f, PassabilityTuning.RampDepth);
                    break;
                case ObstacleKind.BoostPad:
                    SetBox(box, w, 0f, 0.2f, PassabilityTuning.BoostPadDepth);
                    break;
                case ObstacleKind.SwingBar:
                    SetSwingBox(box, ObstacleKind.Low);
                    box.enabled = false; // kilitte acilir
                    break;
                case ObstacleKind.Wagon:
                    // 1 sag duvar, 2 on yuz (yalniz rampasiz), 3-4 on rampa yanlari (sol, sag), 5-6 arka rampa yanlari (sol, sag)
                    for (int i = 0; i < 6; i++) go.AddComponent<BoxCollider>().isTrigger = true;
                    SetWagon(go, biome, WagonFactory.DefaultLength, ObstacleFlags.RampFront);
                    break;
                case ObstacleKind.Gap:
                case ObstacleKind.Tunnel:
                    if (kind == ObstacleKind.Tunnel)
                    {
                        for (int i = 0; i < 2; i++) go.AddComponent<BoxCollider>().isTrigger = true;
                    }
                    SetLength(go, kind, biome, kind == ObstacleKind.Gap ? PassabilityTuning.GapMinMeters : PassabilityTuning.TunnelMinMeters);
                    break;
            }

            ObstacleInfo info = go.AddComponent<ObstacleInfo>();
            info.Kind = kind;
            info.FinalKind = kind;
            info.Biome = biome;

            switch (kind)
            {
                case ObstacleKind.MovingBlock:
                    AddMovingBlockParts(go);
                    break;
                case ObstacleKind.SwingBar:
                    AddSwingBarParts(go, box);
                    break;
                case ObstacleKind.SpringPad:
                    AddSpringPadParts(go, biome);
                    break;
            }
            return go;
        }

        /// <summary>
        /// Uzun barikat (Block + ObstacleFlags.Tall): biyom basina mesh (TallBlockMesh; yalniz kenar bandi biyom tonunda), tek pasli kabuk malzemesi,
        /// collider 3,4 x TallBlockHeight x 1,6. Carpisma ve gecilebilirlik Block ile ayni (tur Block); nefes yok (agir, sabit).
        /// tall false ya da tur Block degilse Create(kind, biome).
        /// </summary>
        public static GameObject Create(ObstacleKind kind, int biome, bool tall)
        {
            if (!tall || kind != ObstacleKind.Block) return Create(kind, biome);
            biome = Wrap(biome);
            GameObject go = new GameObject("Obstacle_BlockTall_" + biome);
            go.tag = ObstacleTag;
            go.AddComponent<MeshFilter>().sharedMesh = TallBlockMesh(biome);
            go.AddComponent<MeshRenderer>().sharedMaterial = OutlineShell.Material;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            SetBox(box, WorldLayout.ObstacleWidth, 0f, WorldLayout.TallBlockHeight, ChunkLibrary.BlockDepth);
            ObstacleInfo info = go.AddComponent<ObstacleInfo>();
            info.Kind = ObstacleKind.Block;
            info.FinalKind = ObstacleKind.Block;
            info.Flags = ObstacleFlags.Tall;
            info.Biome = biome;
            return go;
        }

        /// <summary>Oyuncuyu durduran (CollisionDetection'in "Obstacle" saydigi) turler. Pad, rampa ve bosluk degil.</summary>
        public static bool IsHazard(ObstacleKind kind)
        {
            switch (kind)
            {
                case ObstacleKind.Gap:
                case ObstacleKind.SpringPad:
                case ObstacleKind.Ramp:
                case ObstacleKind.BoostPad:
                    return false;
                default:
                    return true;
            }
        }

        private static bool IsPlain(ObstacleKind kind)
        {
            return kind == ObstacleKind.Gap || kind == ObstacleKind.BoostPad;
        }

        public static Material PlainMaterial { get { return DecorFactory.WorldDecorMaterial; } }

        /// <summary>Sabah (biyom 0) Block/Low/High derisi (ve Sabah'ta Block mesh'ini kullanan MovingBlock ile Drop): kontur mesh'e pisirili.</summary>
        private static bool IsShellSkin(ObstacleKind kind, int biome)
        {
            return biome == 0 && (kind == ObstacleKind.Block || kind == ObstacleKind.MovingBlock || kind == ObstacleKind.Drop
                                  || kind == ObstacleKind.Low || kind == ObstacleKind.High);
        }

        /// <summary>Durus canliligi: yalniz Sabah Block/Low/High (MovingBlock zaten hareketli, cocugu yok).</summary>
        private static bool HasIdle(ObstacleKind kind, int biome)
        {
            return biome == 0 && (kind == ObstacleKind.Block || kind == ObstacleKind.Low || kind == ObstacleKind.High);
        }

        // Nefes genligi (olcek orani): uzun Block'ta az (tepe ~5 cm), alcak Low'da biraz fazla (piksel olarak okunsun).
        private static float IdleAmplitude(ObstacleKind kind)
        {
            return kind == ObstacleKind.Low ? 0.025f : kind == ObstacleKind.Block ? 0.018f : 0.015f;
        }

        // Tek pasli kabuk (OutlineShell, Drop'larla ayni paylasilan malzeme) Sabah derisinde; diger derilerde eski malzeme.
        private static Material MaterialFor(ObstacleKind kind, int biome)
        {
            if (kind == ObstacleKind.Wagon) return WagonFactory.Material; // vagon: kendi tek pasli kontursuz malzemesi
            if (IsShellSkin(kind, biome)) return OutlineShell.Material;
            return IsPlain(kind) ? PlainMaterial : WorldMaterials.Outlined;
        }

        /// <summary>Gap ve Tunnel: uzunluga gore mesh (onbellekten) ve collider olculeri. Diger turlerde etkisiz.</summary>
        public static void SetLength(GameObject go, float length)
        {
            ObstacleInfo info = go.GetComponent<ObstacleInfo>();
            SetLength(go, info.Kind, info.Biome, length);
        }

        private static void SetLength(GameObject go, ObstacleKind kind, int biome, float length)
        {
            if (kind != ObstacleKind.Gap && kind != ObstacleKind.Tunnel) return;
            go.GetComponent<MeshFilter>().sharedMesh = GetMesh(kind, biome, length);
            List<BoxCollider> boxes = BoxBuffer;
            go.GetComponents(boxes);
            if (kind == ObstacleKind.Gap)
            {
                // Algilayici her uctan GapSensorInset kisa: kenara govdesinin yarisiyla basan oyuncu dusmez.
                float inset = Mathf.Min(GapSensorInset, length * 0.25f);
                boxes[0].size = new Vector3(GapHoleWidth, GapSensorHeight, length - 2f * inset);
                boxes[0].center = new Vector3(0f, -GapSensorHeight * 0.5f, length * 0.5f);
                return;
            }
            SetBox(boxes[0], WorldLayout.ObstacleWidth, WorldLayout.HighBottom, WorldLayout.HighTop, length);
            float wx = WorldLayout.ObstacleWidth * 0.5f + TunnelWallThickness * 0.5f;
            for (int side = 0; side < 2; side++)
            {
                BoxCollider b = boxes[1 + side];
                b.size = new Vector3(TunnelWallThickness, TunnelWallHeight, length);
                b.center = new Vector3(side == 0 ? -wx : wx, TunnelWallHeight * 0.5f, length * 0.5f);
            }
        }

        /// <summary>Vagon yan duvarlari: x 1,2..1,9 (govdenin 0,2 m icine), y 0..2,4 (guverte ustu 2,5: guverteden inen oyuncu duvara degmez).</summary>
        public const float WagonWallInner = 1.2f;
        public const float WagonWallOuter = 1.9f;
        public const float WagonWallHeight = 2.4f;

        /// <summary>
        /// Rampa yan kutulari: rampa basindan WagonRampWallStart (0,6 m) sonrasindan rampa sonuna tek kutu, tepesi rampanin 2 m'deki
        /// yuksekligi eksi pay (2,5 x 2 / 6 - 0,15 = 0,68 m). Yerden rampa kenarina yandan giren oyuncu (ayak 0) kutuya girer (Stumble);
        /// rampa uzerindeki oyuncunun ayagi kutunun ustundeyse degmez, ustten degerse vagon ustu temasi yok sayilir.
        /// Uctan uca olcum: kutu 2 m'de baslarken yerden rampanin ilk ~1,6 m'sine yandan giren oyuncu zemin almadan
        /// (1b: yan giris > 0,05 m zemin vermez) govdenin icinden 22 m kosuyordu. 0,6 = rampa yuzeyinin 0,05 m oldugu z (0,12) +
        /// kapsul yaricapi (0,5), asagi yuvarlandi: merkezi govde kenarini bu z'den sonra gecen her yan giris kutuya degmeden gecemez.
        /// </summary>
        public const float WagonRampWallStart = 0.6f;
        public const float WagonRampWallMargin = 0.15f;
        /// <summary>Kutu tepesinin olculdugu rampa noktasi (m; rampa basindan): yuksekligi bu noktadaki rampa yuksekligi - pay.</summary>
        public const float WagonRampWallHeightAt = 2f;
        public const float WagonRampWallHeight = PassabilityTuning.DeckTopY * WagonRampWallHeightAt / PassabilityTuning.DeckRampMeters - WagonRampWallMargin;

        /// <summary>
        /// Rampa yan kutusunun genisligi (m; merkez duvar cizgisinde, x 1,55): ince. On yuzune (z 0,6) serit degisimi ortasinda degen
        /// oyuncu StrikeClassifier'da onden giris sayilir; yanal ortusme ov = genislik/2 + r - |dx| en cok 0,06 + 0,5 = 0,56 &lt; 0,6
        /// (CrashOverlapMeters): rampa ayagindaki gec serit degisimi en kotu Stumble, hic Crash degil (uctan uca olcum: 0,7 m genislikte
        /// 12 m/sn'de rampa basindan 1 m once verilen komut Crash verdi).
        /// </summary>
        public const float WagonRampWallWidth = 0.12f;

        /// <summary>
        /// Vagon: uzunluga ve rampa bayraklarina gore mesh (WagonFactory onbellegi; paylasilir, olcek yok) ve trigger kutulari.
        /// Yan duvarlar tam yuksek guverte bolumunde, rampa yanlari rampanin yuksek bolumunde alcak kutu; rampasiz on yuz icin
        /// on kutu acilir (Block kurali). Guverte (basilan yuzey) collider'i yok: zemin GroundField'dan.
        /// Kutu sirasi: 0 sol duvar, 1 sag duvar, 2 on yuz, 3-4 on rampa (sol, sag), 5-6 arka rampa (sol, sag). Diger turlerde etkisiz.
        /// </summary>
        public static void SetWagon(GameObject go, float length, byte flags)
        {
            ObstacleInfo info = go.GetComponent<ObstacleInfo>();
            SetWagon(go, info != null ? info.Biome : 0, length, flags);
        }

        private static void SetWagon(GameObject go, int biome, float length, byte flags)
        {
            go.GetComponent<MeshFilter>().sharedMesh = WagonFactory.GetMesh(biome, length, flags);
            List<BoxCollider> boxes = BoxBuffer;
            go.GetComponents(boxes);
            float front = WagonFactory.FrontRamp(flags);
            float back = WagonFactory.BackRamp(flags);
            float wallStart = front;
            float wallEnd = Mathf.Max(wallStart, length - back);
            float wallLen = wallEnd - wallStart;
            float wx = 0.5f * (WagonWallInner + WagonWallOuter);
            float ww = WagonWallOuter - WagonWallInner;
            for (int side = 0; side < 2; side++)
            {
                BoxCollider b = boxes[side];
                b.enabled = wallLen > 0.01f;
                b.size = new Vector3(ww, WagonWallHeight, Mathf.Max(wallLen, 0.01f));
                b.center = new Vector3(side == 0 ? -wx : wx, WagonWallHeight * 0.5f, wallStart + wallLen * 0.5f);
            }
            BoxCollider f = boxes[2];
            f.enabled = front <= 0f;
            f.size = new Vector3(WorldLayout.ObstacleWidth, WorldLayout.BlockHeight, 0.4f);
            f.center = new Vector3(0f, WorldLayout.BlockHeight * 0.5f, 0.2f);

            // Rampa yan kutulari: on rampa [0, front] (kutu 0,6..6), arka rampa [length - back, length] (ayna: kutu 0..5,4).
            float rampLen = PassabilityTuning.DeckRampMeters;
            float boxLen = rampLen - WagonRampWallStart;
            float frontZ0 = WagonRampWallStart;
            float backZ0 = length - back;
            for (int side = 0; side < 2; side++)
            {
                SetRampWall(boxes[3 + side], side, front > 0f && length >= front + back, frontZ0, boxLen, wx, WagonRampWallWidth);
                SetRampWall(boxes[5 + side], side, back > 0f && length >= front + back, backZ0, boxLen, wx, WagonRampWallWidth);
            }
        }

        /// <summary>
        /// Rampa yan kutulari KAPALI: yandan rampaya giris PlayerController'in analitik duvariyla (GroundField)
        /// karara baglanir; kutu z 0,6'dan baslarken rampa ayagindan mesru cikisi (yuzey &lt; 0,05) kare hizina bagli cezalandiriyordu.
        /// Kutular havuz duzeni (indeks 3-6) ve olculer icin yerinde kalir.
        /// </summary>
        public const bool WagonRampWallsEnabled = false;

        /// <summary>Vagonun yan kutusu mu (yan duvar ya da rampa yani; on yuz degil): kutu merkezi vagon ekseninden yana kayik.</summary>
        public static bool IsWagonSideBox(Collider c, ObstacleKind kind)
        {
            return kind == ObstacleKind.Wagon && c != null && Mathf.Abs(c.bounds.center.x - c.transform.position.x) > 0.5f;
        }

        private static void SetRampWall(BoxCollider b, int side, bool enabled, float z0, float len, float wx, float ww)
        {
            b.enabled = enabled && WagonRampWallsEnabled;
            b.size = new Vector3(ww, WagonRampWallHeight, len);
            b.center = new Vector3(side == 0 ? -wx : wx, WagonRampWallHeight * 0.5f, z0 + len * 0.5f);
        }

        /// <summary>SwingBar kilit kutusu: Low (y 0-0,8, D 0,7) ya da High (y 1,2-2,0, D 0,6).</summary>
        public static void SetSwingBox(BoxCollider box, ObstacleKind final)
        {
            if (final == ObstacleKind.High)
                SetBox(box, WorldLayout.ObstacleWidth, WorldLayout.HighBottom, WorldLayout.HighTop, ChunkLibrary.HighDepth);
            else
                SetBox(box, WorldLayout.ObstacleWidth, 0f, WorldLayout.LowHeight, ChunkLibrary.LowDepth);
        }

        private static void SetBox(BoxCollider box, float width, float bottom, float top, float depth)
        {
            box.size = new Vector3(width, top - bottom, depth);
            box.center = new Vector3(0f, (bottom + top) * 0.5f, depth * 0.5f);
        }

        // ------------------------------------------------------------------ alt parcalar

        private static void AddMovingBlockParts(GameObject go)
        {
            GameObject rail = new GameObject("Rail");
            rail.transform.SetParent(go.transform, false);
            rail.transform.localPosition = new Vector3(0f, 0f, -1.05f); // blogun onunde: arkadan bakan kamerada blok rayi kapatmaz
            rail.AddComponent<MeshFilter>().sharedMesh = RailMesh(go.GetComponent<ObstacleInfo>() != null ? go.GetComponent<ObstacleInfo>().Biome : 0);
            rail.AddComponent<MeshRenderer>().sharedMaterial = PlainMaterial;
            MovingBlockMotion m = go.AddComponent<MovingBlockMotion>();
            m.Rail = rail.transform;
        }

        private static void AddSwingBarParts(GameObject go, BoxCollider box)
        {
            // Pivot (kol ucu, salinir) -> Rope (birim ip, y'de boy kadar olceklenir; kontursuz) + Bar (cubuk + agirlik topu).
            GameObject pivot = new GameObject("Pivot");
            pivot.transform.SetParent(go.transform, false);
            GameObject rope = new GameObject("Rope");
            rope.transform.SetParent(pivot.transform, false);
            rope.AddComponent<MeshFilter>().sharedMesh = SwingRopeMesh();
            rope.AddComponent<MeshRenderer>().sharedMaterial = PlainMaterial;
            GameObject bar = new GameObject("Bar");
            bar.transform.SetParent(pivot.transform, false);
            MeshFilter mf = bar.AddComponent<MeshFilter>();
            bar.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Outlined;
            SwingBarMotion s = go.AddComponent<SwingBarMotion>();
            s.Pivot = pivot.transform;
            s.Rope = rope.transform;
            s.Bar = bar.transform;
            s.Box = box;
            s.BarFilter = mf;
            s.FreeMesh = SwingPivotMesh(false);
            s.LockedMesh = SwingPivotMesh(true);
            mf.sharedMesh = s.FreeMesh;
            s.Configure(ObstacleKind.Low, 0f);
        }

        private static void AddSpringPadParts(GameObject go, int biome)
        {
            // Gorsel cocukta (kok collider'i olcekte kalir); yastik basilinca cocuk yaylanir.
            GameObject visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = GetMesh(ObstacleKind.SpringPad, biome);
            visual.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Outlined;
            PadSpring pad = go.AddComponent<PadSpring>();
            pad.Visual = visual.transform;
        }

        // ------------------------------------------------------------------ mesh onbellegi

        public static Mesh GetMesh(ObstacleKind kind)
        {
            return GetMesh(kind, 0);
        }

        public static Mesh GetMesh(ObstacleKind kind, int biome)
        {
            float len = kind == ObstacleKind.Gap ? PassabilityTuning.GapMinMeters
                : kind == ObstacleKind.Tunnel ? PassabilityTuning.TunnelMinMeters : 0f;
            return GetMesh(kind, biome, len);
        }

        public static Mesh GetMesh(ObstacleKind kind, int biome, float length)
        {
            biome = Wrap(biome);
            if (kind == ObstacleKind.Wagon)
                return WagonFactory.GetMesh(biome, length > 0f ? length : WagonFactory.DefaultLength, ObstacleFlags.RampFront);
            if (kind == ObstacleKind.MovingBlock || kind == ObstacleKind.Drop) kind = ObstacleKind.Block;
            if (kind != ObstacleKind.Gap && kind != ObstacleKind.Tunnel) length = 0f;
            int key = (((int)kind * 8 + biome) << 12) + Mathf.RoundToInt(length * 4f);
            Mesh mesh;
            if (Meshes.TryGetValue(key, out mesh) && mesh != null) return mesh;
            mesh = Build(kind, biome, length);
            Meshes[key] = mesh;
            return mesh;
        }

        /// <summary>Butun derileri ve olasi uzunluklari onceden kurar (kosu icinde ilk gorunumde ayirma olmasin).</summary>
        public static void Warm()
        {
            ObstacleKind[] kinds =
            {
                ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High, ObstacleKind.SpringPad, ObstacleKind.Ramp,
                ObstacleKind.SwingBar, ObstacleKind.BoostPad
            };
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                for (int i = 0; i < kinds.Length; i++) GetMesh(kinds[i], b);
                for (float g = PassabilityTuning.GapMinMeters; g <= PassabilityTuning.GapMaxMeters + 1e-3f; g += 1f)
                    GetMesh(ObstacleKind.Gap, b, g);
                GetMesh(ObstacleKind.Tunnel, b, PassabilityTuning.TunnelMinMeters);
                GetMesh(ObstacleKind.Tunnel, b, PassabilityTuning.TunnelMaxMeters);
            }
            for (int b = 0; b < ZoneRules.BiomeCount; b++) RailMesh(b);
            for (int b = 0; b < ZoneRules.BiomeCount; b++) TallBlockMesh(b);
            SwingPivotMesh(false);
            SwingPivotMesh(true);
            WagonFactory.Warm();
        }

        private static int Wrap(int biome)
        {
            int n = ZoneRules.BiomeCount;
            return ((biome % n) + n) % n;
        }

        private static Mesh Build(ObstacleKind kind, int biome, float length)
        {
            ThemeData t = ThemeData.At(biome);
            switch (kind)
            {
                case ObstacleKind.Block: return BuildBlock(biome, t);
                case ObstacleKind.Low: return BuildLow(biome, t);
                case ObstacleKind.High: return BuildHigh(biome, t);
                case ObstacleKind.SpringPad: return BuildSpringPad(t);
                case ObstacleKind.Ramp: return BuildRamp(t);
                case ObstacleKind.SwingBar: return SwingFrameMesh(1);
                case ObstacleKind.BoostPad: return BuildBoostPad();
                case ObstacleKind.Gap: return BuildGap(t, length);
                case ObstacleKind.Tunnel: return BuildTunnel(t, length);
                default: return BuildBlock(biome, t);
            }
        }

        private static Mesh _swingFree;
        private static Mesh _swingLocked;

        private static readonly Mesh[] Rails = new Mesh[ZoneRules.BiomeCount];

        private static Mesh RailMesh(int biome)
        {
            biome = Wrap(biome);
            return Rails[biome] != null ? Rails[biome] : (Rails[biome] = BuildRail(ThemeData.At(biome)));
        }

        private static Mesh _swingRope;

        private static Mesh SwingRopeMesh()
        {
            if (_swingRope != null) return _swingRope;
            MeshKit kit = new MeshKit();
            Stick(kit, Vector3.zero, Vector3.down, 0.11f, Dark, Dark, 6);
            return _swingRope = kit.ToMesh("SwingRope");
        }

        private static Mesh SwingPivotMesh(bool locked)
        {
            if (locked) return _swingLocked != null ? _swingLocked : (_swingLocked = BuildSwingPivot(true));
            return _swingFree != null ? _swingFree : (_swingFree = BuildSwingPivot(false));
        }

        private static Color32 Lav { get { return Palette.ObstacleLavender; } }
        private static Color32 Dark { get { return Palette.ObstacleDark; } }

        private static Color32 Tone(Color32 c, float k)
        {
            return DecorFactory.Tone(c, k);
        }

        // ------------------------------------------------------------------ Block derileri (3,4 x 2,5 x 1,6)

        private static Mesh BuildBlock(int biome, ThemeData t)
        {
            MeshKit kit = new MeshKit();
            float h = WorldLayout.BlockHeight;
            float d = ChunkLibrary.BlockDepth;
            float hw = WorldLayout.ObstacleWidth * 0.5f;
            Vector3 c = new Vector3(0f, 0f, d * 0.5f);
            switch (biome)
            {
                case 1:
                    // 2 katli makaron: iki basik silindir (elips taban) + krem dolgu bandi.
                    Matrix4x4 m = Matrix4x4.TRS(c, Quaternion.identity, new Vector3(hw, 1f, d * 0.5f));
                    kit.Lathe(new[] { V(0f, 1.05f), V(0.92f, 1.05f), V(1f, 0.92f), V(1f, 0.35f), V(0.82f, 0.06f), V(0.55f, 0f), V(0f, 0f) },
                        new[] { Lav, Lav, Lav, Lav, Lav, Lav }, 10, m);
                    kit.Lathe(new[] { V(0.93f, 1.47f), V(0.93f, 1.03f) }, new[] { t.RoadCream }, 10, m);
                    kit.Lathe(new[] { V(0f, h), V(0.55f, h), V(0.82f, h - 0.06f), V(1f, h - 0.35f), V(1f, 1.58f), V(0.92f, 1.45f), V(0f, 1.45f) },
                        new[] { Dark, Dark, Lav, Lav, Lav, Lav }, 10, m);
                    break;
                case 2:
                    // Boyali sandik: yuvarlak kutu + 2 koyu tahta bandi.
                    kit.RoundedBox(new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(WorldLayout.ObstacleWidth, h, d), 0.22f, 3, p => Lav);
                    kit.RoundedBox(new Vector3(0f, 0.62f, d * 0.5f), new Vector3(WorldLayout.ObstacleWidth + 0.06f, 0.75f, d + 0.06f), 0.1f, 2, p => Dark);
                    kit.RoundedBox(new Vector3(0f, 1.88f, d * 0.5f), new Vector3(WorldLayout.ObstacleWidth + 0.06f, 0.75f, d + 0.06f), 0.1f, 2, p => Dark);
                    break;
                case 3:
                    // Fasetli buz blogu: 6 kenarli prizma; ust yuz acik buz tonu, ust faset koyu (buz okunsun).
                    kit.Lathe(new[] { V(0f, h), V(0.72f, h), V(1f, h - 0.32f), V(1f, 0.12f), V(0.88f, 0f), V(0f, 0f) },
                        new[] { t.CloudLight, Dark, Lav, Lav, Lav }, 6,
                        Matrix4x4.TRS(c, Quaternion.identity, new Vector3(hw, 1f, d * 0.5f / 0.866f)));
                    break;
                case 4:
                    // Ay tasi yigini: 3 basik kure, onde koyu cukur diskler.
                    Blob(kit, new Vector3(-0.8f, 0.8f, d * 0.5f), new Vector3(0.95f, 0.8f, 0.8f), Lav, 6, 8);
                    Blob(kit, new Vector3(0.85f, 0.75f, d * 0.5f), new Vector3(0.9f, 0.75f, 0.78f), Tone(Lav, 1.06f), 6, 8);
                    Blob(kit, new Vector3(0.05f, 1.75f, d * 0.5f), new Vector3(0.85f, 0.75f, 0.72f), Lav, 6, 8);
                    Blob(kit, new Vector3(-0.55f, 1.0f, 0.12f), new Vector3(0.2f, 0.2f, 0.08f), Dark, 3, 6);
                    Blob(kit, new Vector3(0.95f, 0.55f, 0.16f), new Vector3(0.16f, 0.16f, 0.07f), Dark, 3, 6);
                    Blob(kit, new Vector3(0.2f, 1.95f, 0.22f), new Vector3(0.17f, 0.17f, 0.07f), Dark, 3, 6);
                    break;
                default:
                    return BuildSabahBlock();
            }
            return kit.ToMesh(biome == 0 ? "Block" : "Block_B" + biome);
        }

        // Sabah Block (2026-12-01 yenilendi; eski: tek duz lavanta kutu): LOKUM YIGINI. 2 x 2 yastik gibi sisik seker kupu:
        // alt sira koyu (agir, yere basar), ust sira lavanta ve hafif egik (elle yigilmis oyuncak); ust sirada yalniz on ust
        // kenarda ince krem pudra parlamasi (ust yuz duz lavanta kalir: basilabilir yuzey gibi okunmasin). Kupler arasi kontur centigi siluete karakter verir; dis siniri serit genisliginde ve 2,44 m yuksek (dolu
        // duvar: "serit degistir"). Kontur mesh'e pisirili (tek pas). Collider ayni: 3,4 x 2,5 x 1,6.
        private static Mesh BuildSabahBlock()
        {
            MeshKit kit = new MeshKit();
            float d = ChunkLibrary.BlockDepth, zc = d * 0.5f;
            const float r = 0.34f;
            Vector3 low = new Vector3(1.72f, 1.22f, 1.5f), up = new Vector3(1.64f, 1.18f, 1.42f); // yan yana kupler 0,04 m ic ice: orta ek ~1 px
            Color32 cream = Palette.RoadCream;
            for (int side = -1; side <= 1; side += 2)
            {
                Color32 body = side < 0 ? Dark : Tone(Dark, 1.06f);
                kit.RoundedBox(Matrix4x4.Translate(new Vector3(side * 0.84f, low.y * 0.5f, zc)), low, r, 3,
                    p => p.y > low.y * 0.5f - r * 0.5f ? Tone(Lav, 0.94f) : body);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Color32 body = side < 0 ? Tone(Lav, 1.05f) : Lav;
                Matrix4x4 m = Matrix4x4.TRS(new Vector3(side * 0.8f + 0.02f, low.y + up.y * 0.5f + 0.03f, zc),
                    Quaternion.Euler(0f, side * 5f, side * -2.5f), Vector3.one);
                kit.RoundedBox(m, up, r, 3, p => p.y > up.y * 0.5f - r * 0.5f && p.z < -0.3f ? cream : body);
            }
            // Ic dolgu: dort yuvarlak kosenin bulustugu yerde yol gorunmesin (kupun arkasinda koyu cekirdek).
            kit.RoundedBox(Matrix4x4.Translate(new Vector3(0f, low.y, zc + 0.1f)), new Vector3(1.1f, 1.1f, 1.1f), 0.1f, 1, p => Dark);
            return OutlineShell.Add(kit.ToMesh("Block"), Palette.Ink, -1);
        }

        // ------------------------------------------------------------------ Uzun barikat (3,4 x 3,8 x 1,6)

        private static readonly Mesh[] TallBlocks = new Mesh[ZoneRules.BiomeCount];

        /// <summary>Uzun barikat mesh'i (biyom basina; kenar bandi biyom tonunda, gerisi ortak; paylasilan).</summary>
        public static Mesh TallBlockMesh(int biome)
        {
            biome = Wrap(biome);
            return TallBlocks[biome] != null ? TallBlocks[biome] : (TallBlocks[biome] = BuildTallBlock(biome));
        }

        /// <summary>Barikat seridi genisligi (m; yatay olcu) ve egimi (45 derece).</summary>
        public const float TallStripeWidth = 0.62f;

        /// <summary>Barikat "kapali" kiraz ailesi: serit, koyu kenar, acik ton (Palette.ObstacleCherry ailesinin takma adlari).</summary>
        public static readonly Color32 TallCherry = Palette.ObstacleCherry;
        public static readonly Color32 TallCherryDark = Palette.ObstacleCherryDark;
        public static readonly Color32 TallCherryLight = Palette.ObstacleCherryLight;

        /// <summary>
        /// Barikat kenar bandi rengi: biyomun yol kenari tonu; Nane (yesil kenar) ve Gece (soguk acik mavi kenar, koyu gokte
        /// silik) biyomlarinda sicak Pufo yanagi mercani.
        /// </summary>
        public static Color32 TallTrim(int biome)
        {
            biome = Wrap(biome);
            return biome == 1 || biome == 4 ? Palette.PufoCheek : ThemeData.At(biome).RoadEdge;
        }

        // SEKER BARIKATI (oyuncak seker levha): sicak tahta kizak taban; iki seker cubugu dikme (kiraz / krem halkalar, acik
        // kiraz tepe, koyu kiraz dip); aralarinda sicak krem pano, on yuzunde 45 derece kiraz seritler ("kapali"); panonun ust ve alt kenarinda biyom
        // tonunda kenar bandi; her dikmenin ustunde parlak tepeli sari uyari lambasi (yan yana iki barikat lamba sirasiyla
        // tek duvar gibi okunur). Tepe = TallBlockHeight (collider ile ayni). Kontur mesh'e pisirili (tek pas); seritler kabuksuz.
        private static Mesh BuildTallBlock(int biome)
        {
            MeshKit kit = new MeshKit();
            float h = WorldLayout.TallBlockHeight, d = ChunkLibrary.BlockDepth, zc = d * 0.5f;
            float hw = WorldLayout.ObstacleWidth * 0.5f;
            Color32 cream = Palette.RoadCream, candy = TallCherry, wood = Palette.WagonWood, trim = TallTrim(biome);
            const float baseH = 0.32f, postR = 0.27f, lampR = 0.21f;
            float postTop = h - 0.1f - 1.75f * lampR; // lamba tepesi = h
            float panelBottom = baseH, panelTop = postTop - 0.22f;
            const float panelZ0 = 0.35f, panelZ1 = 1.25f;
            float postX = hw - postR;
            // Taban: sicak tahta kizak (ust yuz acik, govde koyu ton).
            kit.RoundedBox(new Vector3(0f, baseH * 0.5f, zc), new Vector3(WorldLayout.ObstacleWidth, baseH, d), 0.1f, 1,
                p => p.y > 0.05f ? Tone(wood, 1.08f) : Tone(wood, 0.92f));
            // Pano (krem) ve biyom tonunda ust/alt kenar bandi.
            kit.RoundedBox(new Vector3(0f, (panelBottom + panelTop) * 0.5f, 0.5f * (panelZ0 + panelZ1)),
                new Vector3(2f * postX, panelTop - panelBottom, panelZ1 - panelZ0), 0.05f, 1, p => cream);
            // Ust bant kalin (uzaktan boy algisi), alt bant ince.
            const float band = 0.2f, topBand = 0.28f;
            kit.RoundedBox(new Vector3(0f, panelBottom + band * 0.5f, 0.5f * (panelZ0 + panelZ1)), new Vector3(2f * postX, band, panelZ1 - panelZ0 + 0.12f), 0.06f, 1, p => trim);
            kit.RoundedBox(new Vector3(0f, panelTop - topBand * 0.5f, 0.5f * (panelZ0 + panelZ1)), new Vector3(2f * postX, topBand, panelZ1 - panelZ0 + 0.12f), 0.06f, 1, p => trim);
            const int rings = 5;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * postX;
                // Seker cubugu dikme: ahududu / krem halkalar (ustten alta profil).
                var prof = new List<Vector2> { V(0f, postTop), V(postR * 0.8f, postTop), V(postR, postTop - 0.06f) };
                var cols = new List<Color32> { TallCherryLight, TallCherryLight };
                float run = postTop - 0.06f - baseH;
                for (int k = 1; k <= rings; k++)
                {
                    prof.Add(V(postR, postTop - 0.06f - run * k / rings));
                    cols.Add(k == rings ? TallCherryDark : (k & 1) == 1 ? candy : cream);
                }
                kit.Lathe(prof, cols, 6, Matrix4x4.Translate(new Vector3(x, 0f, zc)));
                // Uyari lambasi: koyu sari ayak + sari kubbe, tepesi acik sari parlama.
                kit.Lathe(new[] { V(0f, postTop + 0.1f), V(0.17f, postTop + 0.1f), V(0.2f, postTop - 0.02f) }, new[] { Palette.CoinDark, Palette.CoinDark }, 6,
                    Matrix4x4.Translate(new Vector3(x, 0f, zc)));
                float ly = postTop + 0.1f;
                kit.Lathe(new[] { V(0f, ly + 1.75f * lampR), V(lampR * 0.55f, ly + 1.6f * lampR), V(lampR * 0.92f, ly + 1.15f * lampR), V(lampR, ly + 0.6f * lampR), V(lampR * 0.8f, ly) },
                    new[] { Palette.CoinLight, Palette.CoinBody, Palette.CoinBody, Palette.CoinBody }, 6, Matrix4x4.Translate(new Vector3(x, 0f, zc)));
            }
            int hull = kit.VertexCount;
            // Seritler: panonun on yuzunde (dikmeler ve kenar bantlari arasi), 45 derece paralelkenarlar dikdortgene kirpilir.
            float x0 = -postX + postR, x1 = postX - postR, y0 = panelBottom + band, y1 = panelTop - topBand;
            float zf = panelZ0 - 0.06f;
            float period = 2f * TallStripeWidth;
            for (float c = x0 + y0 - period; c < x1 + y1; c += period)
                StripeBand(kit, x0, x1, y0, y1, c, c + TallStripeWidth, zf, TallCherry);
            return OutlineShell.Add(kit.ToMesh("BlockTall_B" + biome), Palette.Ink, hull);
        }

        // { lo <= x + y <= hi } bandi ile [x0,x1] x [y0,y1] dikdortgeninin kesisimi, z = zf'de -z'ye bakan duz yuz.
        private static void StripeBand(MeshKit kit, float x0, float x1, float y0, float y1, float lo, float hi, float zf, Color32 color)
        {
            List<Vector2> poly = new List<Vector2> { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) };
            poly = ClipSum(poly, lo, 1f);
            poly = ClipSum(poly, hi, -1f);
            if (poly.Count < 3) return;
            Vector3 n = Vector3.back;
            for (int i = 1; i + 1 < poly.Count; i += 2)
            {
                Vector2 a = poly[0], b = poly[i], c = poly[i + 1], e = i + 2 < poly.Count ? poly[i + 2] : poly[i + 1];
                kit.FlatQuad(new Vector3(a.x, a.y, zf), new Vector3(b.x, b.y, zf), new Vector3(c.x, c.y, zf), new Vector3(e.x, e.y, zf), n, color);
            }
        }

        // Konveks cokgeni s * (x + y - k) >= 0 yari duzlemine kirpar.
        private static List<Vector2> ClipSum(List<Vector2> poly, float k, float s)
        {
            List<Vector2> result = new List<Vector2>(poly.Count + 2);
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
                float dp = s * (p.x + p.y - k), dq = s * (q.x + q.y - k);
                if (dp >= 0f) result.Add(p);
                if ((dp >= 0f) != (dq >= 0f)) result.Add(Vector2.Lerp(p, q, dp / (dp - dq)));
            }
            return result;
        }

        // ------------------------------------------------------------------ Low derileri (3,4 x 0,8 x 0,7)

        private static Mesh BuildLow(int biome, ThemeData t)
        {
            MeshKit kit = new MeshKit();
            float h = WorldLayout.LowHeight;
            float d = ChunkLibrary.LowDepth;
            float zc = d * 0.5f;
            switch (biome)
            {
                case 1:
                    // Kirpilmis nane citi: yuvarlak kutu, ustte 4 kure.
                    kit.RoundedBox(new Vector3(0f, 0.3f, zc), new Vector3(3.2f, 0.6f, d), 0.2f, 3, p => Lav);
                    for (int i = 0; i < 4; i++)
                        Blob(kit, new Vector3(-1.2f + i * 0.8f, 0.6f, zc), new Vector3(0.22f, 0.2f, 0.22f), (i & 1) == 0 ? Tone(Lav, 1.08f) : Dark, 4, 8);
                    break;
                case 2:
                    // Yatay kutuk: x ekseninde silindir, uclarda koyu halka.
                    Stick(kit, new Vector3(-1.55f, 0.4f, zc), new Vector3(1.55f, 0.4f, zc), 0.38f, Lav, Dark, 10);
                    for (int side = -1; side <= 1; side += 2)
                        kit.Torus(0.36f, 0.06f, Dark, 6, 10, Matrix4x4.TRS(new Vector3(side * 1.42f, 0.4f, zc), Quaternion.Euler(0f, 0f, 90f), Vector3.one));
                    break;
                case 3:
                    // Buz korkulugu: 2 cubuk + 3 dikme.
                    kit.RoundedBox(new Vector3(0f, 0.7f, zc), new Vector3(3.3f, 0.16f, 0.2f), 0.07f, 2, p => Lav);
                    kit.RoundedBox(new Vector3(0f, 0.36f, zc), new Vector3(3.3f, 0.16f, 0.2f), 0.07f, 2, p => Tone(Lav, 1.08f));
                    for (int i = -1; i <= 1; i++)
                        kit.RoundedBox(new Vector3(i * 1.5f, h * 0.5f, zc), new Vector3(0.2f, h, 0.24f), 0.07f, 2, p => Dark);
                    break;
                case 4:
                    // Yildiz rayi: cubuk + 3 civi.
                    Stick(kit, new Vector3(-1.6f, 0.5f, zc), new Vector3(1.6f, 0.5f, zc), 0.17f, Lav, Dark, 8);
                    for (int side = -1; side <= 1; side += 2)
                        kit.RoundedBox(new Vector3(side * 1.45f, 0.25f, zc), new Vector3(0.16f, 0.5f, 0.16f), 0.05f, 2, p => Dark);
                    for (int i = -1; i <= 1; i++)
                        kit.Lathe(new[] { V(0f, 0.8f), V(0.14f, 0.64f), V(0.14f, 0.6f) }, new[] { Dark, Dark }, 6,
                            Matrix4x4.Translate(new Vector3(i * 1.0f, 0f, zc)));
                    break;
                default:
                    return BuildSabahLow();
            }
            // Onunde yolda 2 krem ok noktasi (her biyomda).
            Color32 dot = biome == 0 ? Palette.RoadCream : t.RoadCream;
            Dot(kit, -2.0f, dot);
            Dot(kit, -3.2f, dot);
            return kit.ToMesh(biome == 0 ? "Low" : "Low_B" + biome);
        }

        // Sabah Low (2026-12-01 yenilendi; eski: duz cizgili kutu): SEKER CUBUGU CIT. Yatay kalin seker cubugu (lavanta /
        // CloudShade halkali: krem yol seritlerinde kaybolmasin; uclari koyu yuvarlak kapak) tam genislikte duz koyu tabanin
        // ustunde yatar: alcak, yatay, "uzerinden atla". Tepe 0,77 m (collider 0,8). Onunde yolda 2 iri, konturlu krem ok
        // noktasi (dolu krem, ince koyu kontur; yere yatik isaret kameradan basik gorunur: z'de 2,2 kat uzun). Collider ayni: 3,4 x 0,8 x 0,7.
        private static Mesh BuildSabahLow()
        {
            MeshKit kit = new MeshKit();
            float zc = ChunkLibrary.LowDepth * 0.5f;
            const float railR = 0.27f, railY = 0.5f, half = 1.62f;
            const int bands = 8;
            // Taban: tam genislikte duz koyu kizak (yuvarlak ayaklar tente festonu gibi okunuyordu).
            kit.RoundedBox(new Vector3(0f, 0.13f, zc), new Vector3(3.3f, 0.26f, 0.56f), 0.1f, 2, p => Dark);
            // Cubuk: yerel y ekseni boyunca profil (ust uctan alta), z etrafinda 90 derece donuk = x ekseninde.
            var prof = new List<Vector2> { V(0f, half), V(0.18f, half - 0.02f), V(railR, half - 0.12f) };
            var cols = new List<Color32> { Dark, Dark };
            float run = 2f * (half - 0.12f);
            for (int i = 1; i <= bands; i++)
            {
                prof.Add(V(railR, half - 0.12f - run * i / bands));
                cols.Add((i & 1) == 1 ? Lav : Palette.CloudShade);
            }
            prof.Add(V(0.18f, -half + 0.02f));
            prof.Add(V(0f, -half));
            cols.Add(Dark);
            cols.Add(Dark);
            kit.Lathe(prof, cols, 10, Matrix4x4.TRS(new Vector3(0f, railY, zc), Quaternion.Euler(0f, 0f, 90f), Vector3.one));
            // Krem ok noktalari konturlu ve iri (pembe yolda krem leke, krem seritte murekkep halka okunur).
            BigDot(kit, -2.2f);
            BigDot(kit, -4.6f);
            return OutlineShell.Add(kit.ToMesh("Low"), Palette.Ink, -1);
        }

        // Sabah ok noktasi: yaricap 0,45 m, z'de 2,2 kat (yere yatik: kameradan basik gorunur), 0,03 m kalin DOLU krem disk;
        // kenarda 0,05 m koyu kontur (~1 px; halka degil: yere yatik diskte kabuk konturu kenardan gorunmuyor).
        private static void BigDot(MeshKit kit, float z)
        {
            Vector2[] profile = { new Vector2(0f, 0.03f), new Vector2(0.4f, 0.03f), new Vector2(0.45f, 0.03f), new Vector2(0.45f, 0f) };
            Color32[] colors = { Palette.RoadCream, Dark, Dark };
            kit.Lathe(profile, colors, 10, Matrix4x4.TRS(new Vector3(0f, 0.005f, z), Quaternion.identity, new Vector3(1f, 1f, 2.2f)));
        }

        private static void Dot(MeshKit kit, float z, Color32 color)
        {
            Vector2[] profile = { new Vector2(0f, 0.03f), new Vector2(0.3f, 0.03f), new Vector2(0.3f, 0f) };
            Color32[] colors = { color, color };
            kit.Lathe(profile, colors, 8, Matrix4x4.Translate(new Vector3(0f, 0.005f, z)));
        }

        // ------------------------------------------------------------------ High derileri (kemer y 1,2-2,0, D 0,6)

        // High: uzun direkli kapi; gorsel kiris ince ve yuksek (y 1,5-2,0: alt acik), altindan Pufo'nun kafa hizasina
        // (y 0,92) inen 2-3 IRI sarkan oge "egil" der (collider her biyomda ayni: y 1,2-2,0, D 0,6; sarkan ogeler onu
        // kapsar). Ana silüet biyom basina farkli.
        private static Mesh BuildHigh(int biome, ThemeData t)
        {
            MeshKit kit = new MeshKit();
            float d = ChunkLibrary.HighDepth;
            float top = WorldLayout.HighTop;
            float beamBottom = 1.5f, hangTip = 0.92f;
            float postX = WorldLayout.ObstacleWidth * 0.5f - 0.1f;
            float zc = d * 0.5f;
            float beamH = top - beamBottom;
            Color32 cream = biome == 0 ? Palette.RoadCream : t.RoadCream;
            switch (biome)
            {
                case 1:
                    // Nane: torii (uzun direk + koyu ust ray) + 2 iri sivri dis.
                    Posts(kit, postX, 2.9f, zc, cream);
                    kit.RoundedBox(new Vector3(0f, 2.72f, zc), new Vector3(WorldLayout.ObstacleWidth + 0.9f, 0.26f, d * 0.8f), 0.1f, 3, p => Dark);
                    kit.RoundedBox(new Vector3(0f, beamBottom + beamH * 0.5f, zc), new Vector3(WorldLayout.ObstacleWidth + 0.2f, beamH, d), 0.15f, 3, p => Lav);
                    for (int side = -1; side <= 1; side += 2)
                        kit.Lathe(new[] { V(0.55f, beamBottom + 0.02f), V(0f, hangTip) }, new[] { cream }, 5,
                            Matrix4x4.TRS(new Vector3(side * 0.85f, 0f, zc), Quaternion.identity, new Vector3(1f, 1f, 0.5f)));
                    break;
                case 2:
                    // Gun batimi: kalkik uclu (pagoda) kiris + 2 iri puskul (kisa ip + buyuk top).
                    Posts(kit, postX, 2.6f, zc, cream);
                    kit.RoundedBox(new Vector3(0f, beamBottom + beamH * 0.5f, zc), new Vector3(WorldLayout.ObstacleWidth, beamH, d), 0.2f, 3, p => Lav);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Stick(kit, new Vector3(side * 1.4f, top - 0.12f, zc), new Vector3(side * 2.3f, top + 0.8f, zc), 0.22f, Lav, Dark, 6);
                        Blob(kit, new Vector3(side * 2.36f, top + 0.88f, zc), Vector3.one * 0.24f, Dark, 4, 6);
                        Stick(kit, new Vector3(side * 0.85f, beamBottom, zc), new Vector3(side * 0.85f, 1.25f, zc), 0.07f, Dark, Dark, 4);
                        Blob(kit, new Vector3(side * 0.85f, hangTip + 0.3f, zc), new Vector3(0.38f, 0.3f, 0.3f), cream, 6, 10);
                    }
                    break;
                case 3:
                    // Alacakaranlik: buzlu kiris, ustunde 5 buz sivrisi, altinda 3 iri sarkit.
                    Posts(kit, postX, 2.5f, zc, t.CloudLight);
                    kit.RoundedBox(new Vector3(0f, beamBottom + beamH * 0.5f, zc), new Vector3(WorldLayout.ObstacleWidth + 0.2f, beamH, d), 0.12f, 3,
                        p => p.y > 0f ? t.CloudLight : Lav);
                    for (int i = 0; i < 5; i++)
                        kit.Lathe(new[] { V(0f, top + ((i & 1) == 0 ? 0.6f : 0.4f)), V(0.24f, top - 0.02f) }, new[] { t.CloudLight }, 5,
                            Matrix4x4.Translate(new Vector3(-1.3f + i * 0.65f, 0f, zc)));
                    for (int i = -1; i <= 1; i++)
                        kit.Lathe(new[] { V(0.42f, beamBottom + 0.02f), V(0f, i == 0 ? hangTip : hangTip + 0.12f) }, new[] { t.CloudLight }, 6,
                            Matrix4x4.TRS(new Vector3(i * 1.05f, 0f, zc), Quaternion.identity, new Vector3(1f, 1f, 0.6f)));
                    break;
                case 4:
                    // Gece: tepesi krem kureli fener direkleri + ince koyu kiris + 2 iri asili krem fener (zincir + kapak).
                    for (int side = -1; side <= 1; side += 2)
                    {
                        kit.RoundedBox(new Vector3(side * postX, 1.5f, zc), new Vector3(0.24f, 3f, 0.24f), 0.08f, 4, p => Dark);
                        Blob(kit, new Vector3(side * postX, 3.2f, zc), Vector3.one * 0.32f, cream, 5, 8);
                    }
                    kit.RoundedBox(new Vector3(0f, beamBottom + beamH * 0.5f, zc), new Vector3(WorldLayout.ObstacleWidth + 0.2f, beamH, d * 0.8f), 0.12f, 3, p => Dark);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = side * 0.85f;
                        Stick(kit, new Vector3(x, beamBottom, zc), new Vector3(x, 1.4f, zc), 0.06f, Dark, Dark, 4);
                        kit.RoundedBox(new Vector3(x, 1.4f, zc), new Vector3(0.42f, 0.08f, 0.42f), 0.03f, 1, p => Dark);
                        Blob(kit, new Vector3(x, hangTip + 0.23f, zc), new Vector3(0.34f, 0.26f, 0.34f), cream, 6, 10);
                    }
                    break;
                default:
                    return BuildSabahHigh();
            }
            // Golge seridi (yolda, kemerin altinda).
            float sx = postX - 0.2f;
            kit.FlatQuad(new Vector3(-sx, 0.01f, -0.1f), new Vector3(sx, 0.01f, -0.1f),
                         new Vector3(sx, 0.01f, d + 0.1f), new Vector3(-sx, 0.01f, d + 0.1f), Vector3.up, Palette.RoadEdge);
            return kit.ToMesh(biome == 0 ? "High" : "High_B" + biome);
        }

        // Sabah High (2026-12-01 yenilendi; eski: boncuk dizisi direkler + esit kureler): SEKER DIREKLI BULUT PERDE. Iki ince
        // seker cubugu direk (lavanta/krem halkali, tepede koyu topuz) arasinda ortasi kabarik lavanta bulut (4 lob + tepe
        // pofu) ve duz alt kenar (bant y 1,40); bandin altindan birbirine yakin uc iri koyu seker damlasi (konturlu, arada
        // ~1 px bosluk; ne bacak ne feston) sarkar, ortadaki Pufo'nun kafa hizasina (y 0,92) iner: "egil". Altta yolda
        // golge seridi (kabuksuz). Collider ayni: y 1,2-2,0, D 0,6.
        private static Mesh BuildSabahHigh()
        {
            MeshKit kit = new MeshKit();
            float zc = ChunkLibrary.HighDepth * 0.5f;
            float postX = WorldLayout.ObstacleWidth * 0.5f - 0.1f;
            const float postTop = 2.55f;
            const int bands = 8;
            Color32 light = Tone(Lav, 1.08f);
            for (int side = -1; side <= 1; side += 2)
            {
                var prof = new List<Vector2> { V(0f, postTop), V(0.16f, postTop) };
                var cols = new List<Color32> { Dark };
                for (int i = 1; i <= bands; i++)
                {
                    prof.Add(V(0.16f, postTop - postTop * i / bands));
                    cols.Add((i & 1) == 1 ? Palette.RoadCream : Lav);
                }
                prof.Add(V(0f, 0f));
                cols.Add(Dark);
                kit.Lathe(prof, cols, 8, Matrix4x4.Translate(new Vector3(side * postX, 0f, zc)));
                Blob(kit, new Vector3(side * postX, postTop + 0.1f, zc), Vector3.one * 0.24f, Dark, 3, 8);
            }
            // Bulut: ortasi kabarik 4 lob + tepe pofu (esit boncuk degil); alt kenar ~y 1,4.
            Blob(kit, new Vector3(-1.2f, 1.72f, zc), new Vector3(0.56f, 0.33f, 0.32f), Lav, 5, 8);
            Blob(kit, new Vector3(-0.42f, 1.83f, zc), new Vector3(0.62f, 0.43f, 0.34f), light, 5, 8);
            Blob(kit, new Vector3(0.42f, 1.85f, zc), new Vector3(0.64f, 0.45f, 0.34f), Lav, 5, 8);
            Blob(kit, new Vector3(1.18f, 1.73f, zc), new Vector3(0.56f, 0.33f, 0.32f), light, 5, 8);
            Blob(kit, new Vector3(-0.02f, 2.2f, zc), new Vector3(0.42f, 0.28f, 0.28f), light, 5, 8);
            // Duz alt kenar: bulutun altinda tam genislikte bant (bosluk uzaktan temiz okunsun).
            kit.RoundedBox(new Vector3(0f, 1.52f, zc), new Vector3(3.0f, 0.24f, 0.5f), 0.1f, 2, p => Lav);
            // Sarkan seker damlalari: bandin hemen altindan, 0,8 m arali, 0,54 m genis (arada ~1 px bosluk), koyu; ortadaki en uzun.
            for (int i = -1; i <= 1; i++)
            {
                float tip = i == 0 ? 0.92f : 1.0f;
                Vector2[] drop = { V(0f, 1.5f), V(0.15f, 1.42f), V(0.27f, tip + 0.28f), V(0.22f, tip + 0.08f), V(0f, tip) };
                kit.Lathe(drop, new[] { Dark, Dark, Dark, Dark }, 8, Matrix4x4.Translate(new Vector3(i * 0.8f, 0f, zc))); // aralarinda ~0,26 m bosluk: festona donmesin
            }
            int hull = kit.VertexCount;
            float sx = postX - 0.2f, d = ChunkLibrary.HighDepth;
            kit.FlatQuad(new Vector3(-sx, 0.01f, -0.1f), new Vector3(sx, 0.01f, -0.1f),
                         new Vector3(sx, 0.01f, d + 0.1f), new Vector3(-sx, 0.01f, d + 0.1f), Vector3.up, Palette.RoadEdge);
            return OutlineShell.Add(kit.ToMesh("High"), Palette.Ink, hull);
        }

        private static void Posts(MeshKit kit, float postX, float top, float zc, Color32 stripe)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                kit.RoundedBox(new Vector3(side * postX, top * 0.5f, zc), new Vector3(0.36f, top, 0.36f), 0.12f, 4,
                    p => (Mathf.FloorToInt((p.y + top * 0.5f) / 0.3f) & 1) == 0 ? stripe : Palette.ObstacleLavender);
            }
        }

        // ------------------------------------------------------------------ yeni turler

        // SpringPad (firsat, "sahanda yumurta"; krem/altin, lavanta yok): yandan gorunen 3 kalin altin yay halkasi (genis),
        // ustunde daha kucuk yukseltilmis krem disk (ust yuzu SpringPadTopY), diskin ustunde altin yildiz. Yere yatik
        // BoostPad'den ayrissin diye yuksek ve yan profili belirgin.
        private static Mesh BuildSpringPad(ThemeData t)
        {
            MeshKit kit = new MeshKit();
            const float k = 1.3f;
            float zc = PassabilityTuning.SpringPadDepth * 0.5f;
            float topY = SpringPadTopY;
            // Yay: aralikli 4 ince koyu altin halka + ortada ince direk (ust uste para gibi okunmasin).
            for (int i = 0; i < 4; i++)
                kit.Torus(0.4f * k, 0.035f * k, Palette.CoinDark, 5, 14,
                    Matrix4x4.TRS(new Vector3(0f, 0.08f + i * 0.13f, zc), Quaternion.identity, new Vector3(1.3f, 1f, 1f)));
            Stick(kit, new Vector3(0f, 0f, zc), new Vector3(0f, topY - 0.1f, zc), 0.06f, Palette.CoinDark, Palette.CoinDark, 6);
            Matrix4x4 m = Matrix4x4.TRS(new Vector3(0f, 0f, zc), Quaternion.identity, new Vector3(1.3f * k, 1f, 0.8f * k));
            kit.Lathe(new[] { V(0f, topY), V(0.5f, topY), V(0.6f, topY - 0.04f), V(0.6f, topY - 0.1f), V(0.5f, topY - 0.13f), V(0f, topY - 0.13f) },
                new[] { t.RoadCream, Palette.CoinBody, Palette.CoinBody, Palette.CoinDark, Palette.CoinDark }, 14, m);
            Vector3 c = new Vector3(0f, topY + 0.012f, zc);
            for (int i = 0; i < 5; i++)
            {
                float a0 = Mathf.PI * 2f * i / 5f + Mathf.PI * 0.5f;
                float a1 = a0 + Mathf.PI / 5f, am = a0 - Mathf.PI / 5f;
                Vector3 tip = c + new Vector3(Mathf.Cos(a0) * 0.42f, 0f, Mathf.Sin(a0) * 0.42f);
                Vector3 left = c + new Vector3(Mathf.Cos(am) * 0.17f, 0f, Mathf.Sin(am) * 0.17f);
                Vector3 right = c + new Vector3(Mathf.Cos(a1) * 0.17f, 0f, Mathf.Sin(a1) * 0.17f);
                kit.FlatQuad(c, right, tip, left, Vector3.up, Palette.CoinBody);
            }
            return kit.ToMesh("SpringPad");
        }

        // Ramp (firsat: krem/altin tahtalar): z 0 -> 4'te y 0 -> 0,6 egik yuzey (uzak kenar belirgin), altin yan
        // ucgenler, uzak kosede iki buyuk krem direk. Lavanta yok. Collider eksen hizali 12 x 0,6 x 4.
        private static Mesh BuildRamp(ThemeData t)
        {
            MeshKit kit = new MeshKit();
            float hw = 6f, depth = PassabilityTuning.RampDepth, rise = RampRise;
            int planks = 8;
            Vector3 n = new Vector3(0f, depth, -rise).normalized;
            for (int i = 0; i < planks; i++)
            {
                float z0 = depth * i / planks, z1 = depth * (i + 1) / planks;
                float y0 = rise * i / planks + 0.01f, y1 = rise * (i + 1) / planks + 0.01f;
                Color32 c = i == 0 ? Palette.CoinDark : ((i & 1) == 0 ? t.RoadCream : Palette.CoinLight); // on kenar koyu basamak
                kit.FlatQuad(new Vector3(-hw, y0, z0), new Vector3(hw, y0, z0), new Vector3(hw, y1, z1), new Vector3(-hw, y1, z1), n, c);
            }
            // Uzak kenar: altin dudak (yukseklik okunsun).
            kit.RoundedBox(new Vector3(0f, rise + 0.04f, depth - 0.12f), new Vector3(2f * hw, 0.16f, 0.24f), 0.06f, 2, p => Palette.CoinBody);
            // Uzak kenarin arkasinda yola dusen koyu golge (yukseklik okunsun).
            kit.FlatQuad(new Vector3(-hw, 0.012f, depth), new Vector3(hw, 0.012f, depth), new Vector3(hw, 0.012f, depth + 0.9f),
                new Vector3(-hw, 0.012f, depth + 0.9f), Vector3.up, Palette.CoinDark);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = new Vector3(side * hw, 0f, 0f), b = new Vector3(side * hw, 0f, depth), c2 = new Vector3(side * hw, rise, depth);
                kit.FlatQuad(a, b, c2, c2, new Vector3(side, 0f, 0f), Palette.CoinDark);
                kit.RoundedBox(new Vector3(side * (hw + 0.3f), 1.2f, depth - 0.3f), new Vector3(0.52f, 2.4f, 0.52f), 0.14f, 3,
                    p => p.y > 0.8f ? Palette.CoinBody : t.RoadCream);
            }
            return kit.ToMesh("Ramp");
        }

        // BoostPad (yere duz): altin plaka uzerinde ileri bakan 2 uzun, kalin krem ok (kontursuz).
        private static Mesh BuildBoostPad()
        {
            MeshKit kit = new MeshKit();
            float hw = WorldLayout.ObstacleWidth * 0.5f - 0.1f, depth = PassabilityTuning.BoostPadDepth;
            kit.FlatQuad(new Vector3(-hw, 0.012f, 0f), new Vector3(hw, 0.012f, 0f), new Vector3(hw, 0.012f, depth), new Vector3(-hw, 0.012f, depth),
                Vector3.up, Palette.CoinBody);
            const float arm = 0.38f, spread = 1.35f, rise = 0.75f;
            for (int i = 0; i < 2; i++)
            {
                float z = 0.12f + i * 0.85f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 outer0 = new Vector3(side * spread, 0.024f, z), outer1 = new Vector3(side * spread, 0.024f, z + arm);
                    Vector3 tip0 = new Vector3(0f, 0.024f, z + rise), tip1 = new Vector3(0f, 0.024f, z + rise + arm);
                    kit.FlatQuad(outer0, tip0, tip1, outer1, Vector3.up, Palette.RoadCream);
                }
            }
            return kit.ToMesh("BoostPad");
        }

        // Gap: koyu lavanta golge ic (bosluk, tehlike degil): duvarlar CloudShade tonlari, dipte koyu golge bandi,
        // buyuk kirik fayans disleri (yol kenar rengi), altta lavanta bulut agi (3 basik kure). Delik x [-2, 2], z [0, G].
        private static Mesh BuildGap(ThemeData t, float g)
        {
            MeshKit kit = new MeshKit();
            float hx = GapHoleWidth * 0.5f, deep = -0.7f, band = -0.25f;
            Color32 wall = Dark;
            Color32 shade = Palette.Shadow;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * hx;
                kit.FlatQuad(new Vector3(x, 0f, 0f), new Vector3(x, 0f, g), new Vector3(x, deep, g), new Vector3(x, deep, 0f), new Vector3(-side, 0f, 0f), wall);
            }
            kit.FlatQuad(new Vector3(-hx, 0f, g), new Vector3(hx, 0f, g), new Vector3(hx, band, g), new Vector3(-hx, band, g), Vector3.back, t.RoadCream);
            kit.FlatQuad(new Vector3(-hx, band, g), new Vector3(hx, band, g), new Vector3(hx, deep, g), new Vector3(-hx, deep, g), Vector3.back, wall);
            kit.FlatQuad(new Vector3(-hx, 0f, 0f), new Vector3(hx, 0f, 0f), new Vector3(hx, deep, 0f), new Vector3(-hx, deep, 0f), Vector3.forward, wall);
            // Dip golgesi (bulutlarin arasindan gorunen koyu taban).
            kit.FlatQuad(new Vector3(-hx, deep, 0f), new Vector3(hx, deep, 0f), new Vector3(hx, deep, g), new Vector3(-hx, deep, g), Vector3.up, shade);
            // Kirik fayans disleri: on ve arka kenardan delige uzanan buyuk ucgenler.
            for (int i = 0; i < 4; i++)
            {
                float x0 = -hx + i * 1f, x1 = x0 + 1f, xm = x0 + 0.5f + ((i & 1) == 0 ? 0.15f : -0.15f);
                float jut = (i & 1) == 0 ? 0.8f : 0.5f;
                Vector3 a = new Vector3(x0, 0.012f, 0f), b = new Vector3(x1, 0.012f, 0f), c = new Vector3(xm, 0.012f, jut);
                kit.FlatQuad(a, b, c, c, Vector3.up, t.RoadEdge);
                Vector3 a2 = new Vector3(x0, 0.012f, g), b2 = new Vector3(x1, 0.012f, g), c2 = new Vector3(x1 - (xm - x0), 0.012f, g - jut * 0.8f);
                kit.FlatQuad(a2, b2, c2, c2, Vector3.up, t.RoadEdge);
            }
            // Bulut agi: ust yuzu y ~ -0,3 (dusen ayak oraya degince geri firlar); lavanta golge tonlari.
            for (int i = 0; i < 3; i++)
            {
                float z = g * (0.2f + 0.3f * i);
                float x = i == 1 ? 0.35f : -0.3f;
                Blob(kit, new Vector3(x, -0.62f, z), new Vector3(1.7f, 0.3f, g * 0.22f), i == 1 ? Palette.CloudMid : Palette.CloudShade, 5, 10);
            }
            return kit.ToMesh("Gap_" + g.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        }

        // Tunnel: yan duvarlar (0,3 x 2,0 x L) + 1,5 m'de bir kaburga (tavan y 1,2-2,0, alti koyu) + kaburga ustunde buz
        // kubbe egrisi (6 parcali yay, CloudLight) + yolda golge seridi. Kaburga araligindan Pufo gorunur.
        private static Mesh BuildTunnel(ThemeData t, float len)
        {
            MeshKit kit = new MeshKit();
            float wx = WorldLayout.ObstacleWidth * 0.5f + TunnelWallThickness * 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                kit.RoundedBox(new Vector3(side * wx, TunnelWallHeight * 0.5f, len * 0.5f), new Vector3(TunnelWallThickness, TunnelWallHeight, len), 0.1f, 2,
                    p => Lav);
            }
            float beamH = WorldLayout.HighTop - WorldLayout.HighBottom;
            int ribs = Mathf.Max(2, Mathf.FloorToInt(len / 1.5f) + 1);
            for (int i = 0; i < ribs; i++)
            {
                float z = Mathf.Lerp(0.25f, len - 0.25f, i / (float)(ribs - 1));
                Color32 c = i == 0 ? Dark : Lav; // girisde tek koyu bant
                kit.RoundedBox(new Vector3(0f, WorldLayout.HighBottom + beamH * 0.5f, z), new Vector3(WorldLayout.ObstacleWidth + 0.5f, beamH, 0.5f), 0.15f, 2,
                    p => c);
                // Kubbe: (-wx, 2,0) -> (0, 2,75) -> (wx, 2,0)
                Vector3 prev = new Vector3(-wx, WorldLayout.HighTop, z);
                for (int k = 1; k <= 6; k++)
                {
                    float a = Mathf.PI * k / 6f;
                    Vector3 next = new Vector3(-wx * Mathf.Cos(a), WorldLayout.HighTop + 0.75f * Mathf.Sin(a), z);
                    Stick(kit, prev, next, 0.13f, t.CloudLight, t.CloudLight, 5);
                    prev = next;
                }
            }
            kit.RoundedBox(new Vector3(0f, WorldLayout.HighTop + 0.7f, len * 0.5f), new Vector3(0.24f, 0.14f, len), 0.05f, 2, p => t.CloudLight);
            float sx = WorldLayout.ObstacleWidth * 0.5f - 0.1f;
            kit.FlatQuad(new Vector3(-sx, 0.01f, 0f), new Vector3(sx, 0.01f, 0f), new Vector3(sx, 0.01f, len), new Vector3(-sx, 0.01f, len),
                Vector3.up, Palette.RoadEdge);
            return kit.ToMesh("Tunnel_" + len.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        }

        // MovingBlock rayi (cocuk-yerel; serit merkezinden hedef serit merkezine, +x yonunde 4 m): koyu lavanta serit
        // (0,24 m; iki serit arasi, yolu kaplamaz), iki ucta hedefe bakan koyu lavanta ok ucgenleri, hedef ucunda 2 buyuk
        // krem yon noktasi (sandigin gidecegi yer). Krem/altin genis yuzey yok: rampa ile karismaz.
        private static Mesh BuildRail(ThemeData t)
        {
            // Yere yatik isaretler kameradan ~0,4 kat basik gorunur: z'de genis (ray 0,6, oklar 1,6, noktalar r 0,5).
            MeshKit kit = new MeshKit();
            kit.FlatQuad(new Vector3(0f, 0.02f, -0.3f), new Vector3(WorldLayout.LaneSpacing, 0.02f, -0.3f),
                new Vector3(WorldLayout.LaneSpacing, 0.02f, 0.3f), new Vector3(0f, 0.02f, 0.3f), Vector3.up, Dark);
            foreach (float x in new[] { 0.1f, WorldLayout.LaneSpacing - 0.9f })
            {
                Vector3 a = new Vector3(x, 0.03f, -0.8f), b = new Vector3(x, 0.03f, 0.8f), tip = new Vector3(x + 1.2f, 0.03f, 0f);
                kit.FlatQuad(a, tip, tip, b, Vector3.up, Dark);
            }
            Vector2[] dot = { new Vector2(0f, 0.045f), new Vector2(0.5f, 0.045f), new Vector2(0.5f, 0.02f) };
            Color32[] cols = { t.RoadCream, t.RoadCream };
            kit.Lathe(dot, cols, 10, Matrix4x4.TRS(new Vector3(1.85f, 0f, 0f), Quaternion.identity, new Vector3(1f, 1f, 1.3f)));
            kit.Lathe(dot, cols, 10, Matrix4x4.TRS(new Vector3(2.75f, 0f, 0f), Quaternion.identity, new Vector3(1f, 1f, 1.3f)));
            return kit.ToMesh("MovingBlockRail");
        }

        // SwingBar cercevesi (kok, collider'siz): yol DISINDA tek direk (x = +-7, serit cizgilerinin disinda) + seridin
        // ortasina uzanan ust kol + kanca. postOffset: direk x'i serit merkezine gore.
        private static Mesh BuildSwingFrame(float postOffset)
        {
            MeshKit kit = new MeshKit();
            float px = postOffset, top = SwingBarMotion.PivotY + 0.15f, zc = ChunkLibrary.LowDepth * 0.5f;
            kit.RoundedBox(new Vector3(px, top * 0.5f, zc), new Vector3(0.36f, top, 0.36f), 0.12f, 4,
                p => (Mathf.FloorToInt((p.y + top * 0.5f) / 0.45f) & 1) == 0 ? Lav : Tone(Lav, 1.08f));
            float dir = Mathf.Sign(px);
            Stick(kit, new Vector3(px + dir * 0.1f, SwingBarMotion.PivotY + 0.1f, zc), new Vector3(-dir * 0.1f, SwingBarMotion.PivotY + 0.1f, zc), 0.12f, Dark, Dark, 6);
            Blob(kit, new Vector3(0f, SwingBarMotion.PivotY + 0.02f, zc), Vector3.one * 0.14f, Dark, 4, 6);
            // Cubugun altinda yolda golge diski (cubuk yuksekligi okunsun).
            kit.Lathe(new[] { V(0f, 0.014f), V(1f, 0.014f) }, new[] { Tone(Palette.CloudShade, 0.92f) }, 14,
                Matrix4x4.TRS(new Vector3(0f, 0f, zc), Quaternion.identity, new Vector3(1.7f, 1f, 0.45f)));
            return kit.ToMesh("SwingFrame");
        }

        private static readonly Mesh[] SwingFrames = new Mesh[PassabilityTuning.LaneCount];

        /// <summary>Direk yol disinda: sol serit solda (x -7), orta ve sag serit sagda (x +7).</summary>
        public static float SwingPostOffset(int lane)
        {
            float worldX = lane == 0 ? -7f : 7f;
            return worldX - WorldLayout.LaneX(lane);
        }

        private static Mesh SwingFrameMesh(int lane)
        {
            lane = Mathf.Clamp(lane, 0, PassabilityTuning.LaneCount - 1);
            return SwingFrames[lane] != null ? SwingFrames[lane] : (SwingFrames[lane] = BuildSwingFrame(SwingPostOffset(lane)));
        }

        /// <summary>SwingBar cercevesini seride gore kurar (direk yol disinda).</summary>
        public static void SetSwingLane(GameObject go, int lane)
        {
            go.GetComponent<MeshFilter>().sharedMesh = SwingFrameMesh(lane);
        }

        // SwingBar cubugu (Bar yerel; merkez 0): lavanta/krem seker seritli cubuk, ustunde koyu agirlik topu (ipin ucu).
        // Kilitli surumde uclarda genis koyu bant + koyu kapak kureleri.
        private static Mesh BuildSwingPivot(bool locked)
        {
            MeshKit kit = new MeshKit();
            const int bands = 8;
            float half = 1.6f;
            Vector2[] profile = new Vector2[bands + 3];
            Color32[] colors = new Color32[bands + 2];
            profile[0] = V(0f, half);
            for (int i = 0; i <= bands; i++) profile[i + 1] = V(0.3f, half - 2f * half * i / bands);
            profile[bands + 2] = V(0f, -half);
            Color32 endColor = locked ? Dark : Lav;
            colors[0] = endColor;
            for (int i = 0; i < bands; i++)
            {
                bool end = i == 0 || i == bands - 1;
                colors[i + 1] = locked && end ? Dark : ((i & 1) == 0 ? Palette.RoadCream : Lav);
            }
            colors[bands + 1] = endColor;
            kit.Lathe(profile, colors, 8, Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, 90f), Vector3.one));
            for (int side = -1; side <= 1; side += 2)
                Blob(kit, new Vector3(side * (half - 0.15f), 0f, 0f), Vector3.one * 0.36f, endColor, 5, 8);
            Blob(kit, new Vector3(0f, 0.5f, 0f), Vector3.one * 0.38f, Dark, 6, 10);
            return kit.ToMesh(locked ? "SwingBarLocked" : "SwingBar");
        }

        // ------------------------------------------------------------------ yardimcilar

        private static Vector2 V(float r, float y)
        {
            return new Vector2(r, y);
        }

        // Basik kure: birim kure profili, TRS olcegiyle.
        private static void Blob(MeshKit kit, Vector3 center, Vector3 scale, Color32 color, int rings, int sides)
        {
            Vector2[] profile = new Vector2[rings + 1];
            Color32[] colors = new Color32[rings];
            for (int i = 0; i <= rings; i++)
            {
                float phi = Mathf.PI * i / rings;
                profile[i] = new Vector2(Mathf.Sin(phi), Mathf.Cos(phi));
                if (i < rings) colors[i] = color;
            }
            kit.Lathe(profile, colors, sides, Matrix4x4.TRS(center, Quaternion.identity, scale));
        }

        // a'dan b'ye silindir (yan rengi + kapak rengi).
        private static void Stick(MeshKit kit, Vector3 a, Vector3 b, float radius, Color32 side, Color32 cap, int sides)
        {
            Vector3 dir = b - a;
            float half = dir.magnitude * 0.5f;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir.normalized);
            Matrix4x4 m = Matrix4x4.TRS((a + b) * 0.5f, rot, Vector3.one);
            kit.Lathe(new[] { V(0f, half), V(radius, half), V(radius, -half), V(0f, -half) }, new[] { cap, side, cap }, sides, m);
        }
    }
}
