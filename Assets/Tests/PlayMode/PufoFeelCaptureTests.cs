using System.Collections.Generic;
using System.IO;
using Bendrunner;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;

// HISS A kare seritleri (grafikli calistir; Explicit). Kodla kurulan sahne: pembe yol, yandan-onden ortografik kamera
// oyuncuyu izler, Pufo + VfxDirector (toz, artil) + CameraJuice. Zaman elle 1/60. Cikti: Logs/captures/fa/*.png
// (her serit tek PNG, kareler 6x, 6'li siralar). -testFilter PufoFeelCaptureTests
[Explicit("Grafikli kare seridi uretir; yalniz elle/filtreyle")]
[Category("Capture")]
public class PufoFeelCaptureTests
{
    public const string OutDir = "Logs/captures/fa";
    private const float Dt = 1f / 60f;
    private const int W = 100, H = 110, K = 6, Cols = 6;

    private readonly List<Object> _trash = new List<Object>();
    private GameObject _root;
    private Transform _player;
    private PufoRig _rig;
    private VfxDirector _vfx;
    private CameraJuice _juice;
    private Camera _cam, _shot;
    private RenderTexture _rt;
    private float _y, _vy;
    private bool _air;
    private const float Speed = 10f;

    [TearDown]
    public void TearDown()
    {
        if (_shot != null) _shot.targetTexture = null;
        if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
        if (_root != null) Object.Destroy(_root);
        foreach (var o in _trash) if (o != null) Object.Destroy(o);
        PlayerEvents.ClearAll();
    }

    private void Build()
    {
        PlayerEvents.ClearAll();
        MotionSettings.Set(false, false);
        _root = new GameObject("FeelCapture");
        var light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(_root.transform, false);
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50f, 200f, 0f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.Destroy(ground.GetComponent<Collider>());
        ground.transform.SetParent(_root.transform, false);
        ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ground.transform.localScale = new Vector3(40f, 4000f, 1f);
        var gm = new Material(Shader.Find("Unlit/Color")) { color = (Color)Palette.RoadPink };
        _trash.Add(gm);
        ground.GetComponent<MeshRenderer>().sharedMaterial = gm;

        _player = new GameObject("Player").transform;
        _player.SetParent(_root.transform, false);
        _rig = PufoFactory.Create(_player);
        _rig.RunSpeed01 = 0.6f;
        _rig.GroundWorldY = 0f;

        // Cekim kamerasi efekt kamerasidir: kareler ona donuk (yandan gorulur), CameraJuice cokme/durtusu seritte okunur.
        _shot = new GameObject("ShotCam", typeof(Camera)).GetComponent<Camera>();
        _shot.transform.SetParent(_root.transform, false);
        _shot.orthographic = true;
        _shot.orthographicSize = 2f;
        _shot.clearFlags = CameraClearFlags.SolidColor;
        _shot.backgroundColor = (Color)Palette.Horizon;
        _shot.allowMSAA = false;
        _shot.nearClipPlane = 0.1f;
        _shot.farClipPlane = 60f;
        _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1 };
        _shot.targetTexture = _rt;
        _shot.enabled = false;
        _shot.transform.SetPositionAndRotation(ShotOffset, Quaternion.LookRotation(-ShotOffset));
        _cam = _shot;
        _vfx = VfxDirector.Install(_root, _player, _shot);
        _vfx.AutoTick = false;
        _juice = _shot.GetComponent<CameraJuice>();
        _juice.AutoTick = false;
        _y = 0f; _vy = 0f; _air = false;
        PlayerEvents.RaiseLanded();
        for (int i = 0; i < 60; i++) Frame();
    }

    private void Frame()
    {
        if (_air)
        {
            _vy -= 9.81f * Dt;
            _y += _vy * Dt;
            if (_y <= 0f) { _y = 0f; _vy = 0f; _air = false; _player.position = new Vector3(0f, 0f, _player.position.z); PlayerEvents.RaiseLanded(); }
        }
        Vector3 p = new Vector3(0f, _y, _player.position.z + Speed * Dt);
        _player.position = p;
        // yandan-onden, hafif yukaridan; Pufo'yu yatayda izler, dikeyde sabit (ziplama yuksekligi okunur).
        // CameraFollow gibi yalniz konum yazilir; CameraJuice donus/ofset ekler.
        _shot.transform.position = new Vector3(0f, 1.5f, p.z + 0.3f) + ShotOffset;
        _rig.Advance(Dt);
        _juice.Tick(Dt);
        _vfx.Tick(Dt);
    }

    private static readonly Vector3 ShotOffset = new Vector3(-8f, 1.2f, 3.5f);

    private Texture2D Grab()
    {
        _shot.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = _rt;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
        t.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        t.Apply();
        RenderTexture.active = prev;
        return t;
    }

    // frames: kaydedilecek kare indeksleri (0 = olay karesi, olaydan SONRA ilk Frame); before: olaydan once cekilen kare
    private static void WriteStrip(string name, List<Texture2D> tiles)
    {
        int rows = (tiles.Count + Cols - 1) / Cols;
        int tw = W * K + K, th = H * K + K;
        var sheet = new Texture2D(tw * Cols, th * rows, TextureFormat.RGBA32, false);
        var px = new Color32[sheet.width * sheet.height];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(40, 35, 64, 255);
        for (int n = 0; n < tiles.Count; n++)
        {
            Color32[] src = tiles[n].GetPixels32();
            int ox = (n % Cols) * tw, oy = (rows - 1 - n / Cols) * th;
            for (int y = 0; y < H * K; y++)
                for (int x = 0; x < W * K; x++)
                    px[(oy + y) * sheet.width + ox + x] = src[(y / K) * W + x / K];
        }
        sheet.SetPixels32(px);
        sheet.Apply();
        Directory.CreateDirectory(OutDir);
        File.WriteAllBytes(Path.Combine(OutDir, name), sheet.EncodeToPNG());
        Object.Destroy(sheet);
        foreach (var t in tiles) Object.Destroy(t);
    }

    [Test]
    public void CaptureStrips()
    {
        Build();

        // --- Ziplama: komut karesi + kalkis, yukselis, tepe, dusus (12 kare)
        var jump = new List<Texture2D> { Grab() };
        int[] jf = { 1, 2, 3, 4, 6, 9, 14, 20, 30, 38, 48 };
        _vy = 6f; _air = true;
        PlayerEvents.RaiseJumped();
        int f = 0;
        foreach (int target in jf) { while (f < target) { Frame(); f++; } jump.Add(Grab()); }
        WriteStrip("jump_strip.png", jump);

        // --- Inis: inisten once 1 kare + sonrasi (8 kare)
        var land = new List<Texture2D>();
        while (_air && !(_vy < 0f && _y < 0.45f)) Frame();
        land.Add(Grab());
        while (_air) Frame();
        land.Add(Grab());
        int[] lf = { 1, 2, 3, 5, 7, 10, 16 };
        f = 0;
        foreach (int target in lf) { while (f < target) { Frame(); f++; } land.Add(Grab()); }
        WriteStrip("landing_strip.png", land);
        for (int i = 0; i < 90; i++) Frame();

        // --- Egilme: dalis, kayma, kalkis (12 kare)
        var slide = new List<Texture2D> { Grab() };
        PlayerEvents.RaiseSlid();
        int[] sf = { 1, 2, 4, 6, 9, 14, 24, 36 };
        f = 0;
        foreach (int target in sf) { while (f < target) { Frame(); f++; } slide.Add(Grab()); }
        PlayerEvents.RaiseSlideEnded();
        int[] ef = { 2, 5, 10 };
        f = 0;
        foreach (int target in ef) { while (f < target) { Frame(); f++; } slide.Add(Grab()); }
        WriteStrip("slide_strip.png", slide);

        Assert.IsTrue(File.Exists(Path.Combine(OutDir, "slide_strip.png")));
    }
}
