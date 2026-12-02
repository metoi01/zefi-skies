using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.Render
{
    /// <summary>
    /// Oyun kamerasini dusuk cozunurluklu RenderTexture'a cizer (Point filtre, mip yok, AA 1,
    /// derinlik 24) ve RT'yi ayri bir Screen Space Overlay Canvas'ta tamsayi olcekle gosterir.
    /// Yatay ekranda ortalanmis 9:16 cerceve; yanlar gok ust rengi. HUD baska Canvas'ta ustte.
    /// Ekran boyutu ya da QualityHigh degisince kendini yeniden kurar.
    /// </summary>
    public sealed class PixelRenderer : MonoBehaviour
    {
        /// <summary>true: ic yukseklik 480 (kaliteli mod), false: Setup'taki deger (varsayilan 320).</summary>
        public bool QualityHigh;

        /// <summary>Gosterim Canvas'inin siralamasi; HUD Canvas'i bundan buyuk olmali.</summary>
        public const int CanvasSortingOrder = -100;

        public Camera TargetCamera { get; private set; }
        public RenderTexture Texture { get; private set; }
        public PixelGridResult Grid { get; private set; }

        private int _internalHeight = PixelGrid.DefaultInternalHeight;
        private int _builtW = -1, _builtH = -1;
        private bool _builtHigh;
        private Canvas _canvas;
        private Camera _screenCamera;
        private RawImage _background;
        private RawImage _image;

        private static readonly Vector3 DefaultLightDir = new Vector3(0.4f, 0.8f, -0.3f);

        public void Setup(Camera cam, int internalHeight = PixelGrid.DefaultInternalHeight)
        {
            TargetCamera = cam;
            _internalHeight = Mathf.Max(2, internalHeight);

            int lightId = Shader.PropertyToID("_ToonLightDir");
            if (Shader.GetGlobalVector(lightId).sqrMagnitude < 1e-6f)
                Shader.SetGlobalVector(lightId, DefaultLightDir.normalized);

            Rebuild(Screen.width, Screen.height);
        }

        /// <summary>Verilen ekran boyutu icin RT'yi ve gosterim Canvas'ini kurar.</summary>
        public void Rebuild(int screenW, int screenH)
        {
            if (TargetCamera == null) return;

            int target = QualityHigh ? PixelGrid.HighInternalHeight : _internalHeight;
            Grid = PixelGrid.Compute(screenW, screenH, target);
            _builtW = screenW;
            _builtH = screenH;
            _builtHigh = QualityHigh;

            ReleaseTexture();
            Texture = new RenderTexture(Grid.InternalWidth, Grid.InternalHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "PixelRendererRT",
                filterMode = FilterMode.Point,
                useMipMap = false,
                autoGenerateMips = false,
                antiAliasing = 1,
                wrapMode = TextureWrapMode.Clamp
            };
            Texture.Create();
            TargetCamera.targetTexture = Texture;

            EnsureScreenCamera();
            EnsureCanvas();
            _image.texture = Texture;
            RectTransform rt = _image.rectTransform;
            rt.anchoredPosition = new Vector2(Grid.Viewport.x, Grid.Viewport.y);
            rt.sizeDelta = new Vector2(Grid.Viewport.width, Grid.Viewport.height);
        }

        private void LateUpdate()
        {
            if (TargetCamera == null) return;
            if (Screen.width != _builtW || Screen.height != _builtH || QualityHigh != _builtHigh)
                Rebuild(Screen.width, Screen.height);
        }

        /// <summary>
        /// Ekrana (Display 1) cizen kucuk kamera: yalniz arka plan rengini temizler, hicbir katmani cizmez. Oyun goruntusu
        /// RenderTexture + Overlay Canvas ile geldigi icin ekrana cizen kamera yoktu ve Editor'un Game gorunumu
        /// "No cameras rendering" yaziyordu.
        /// </summary>
        private void EnsureScreenCamera()
        {
            if (_screenCamera != null) return;

            var go = new GameObject("PixelRendererScreenCamera");
            go.transform.SetParent(transform, false);
            _screenCamera = go.AddComponent<Camera>();
            _screenCamera.clearFlags = CameraClearFlags.SolidColor;
            _screenCamera.backgroundColor = Palette.SkyTop;
            _screenCamera.cullingMask = 0;
            _screenCamera.depth = -100f;
            _screenCamera.allowHDR = false;
            _screenCamera.allowMSAA = false;
            _screenCamera.useOcclusionCulling = false;
        }

        private void EnsureCanvas()
        {
            if (_canvas != null) return;

            var go = new GameObject("PixelRendererCanvas");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = CanvasSortingOrder;
            _canvas.pixelPerfect = true;

            // Yanlar: tam ekran duz renk (gok ust).
            _background = CreateImage("Background", go.transform);
            _background.color = Palette.SkyTop;
            RectTransform bg = _background.rectTransform;
            bg.anchorMin = Vector2.zero;
            bg.anchorMax = Vector2.one;
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;

            // Oyun goruntusu: piksel konumlu (Canvas olcekleyicisi yok: 1 birim = 1 ekran pikseli).
            _image = CreateImage("PixelView", go.transform);
            RectTransform img = _image.rectTransform;
            img.anchorMin = Vector2.zero;
            img.anchorMax = Vector2.zero;
            img.pivot = Vector2.zero;
        }

        private static RawImage CreateImage(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        private void ReleaseTexture()
        {
            if (Texture == null) return;
            if (TargetCamera != null && TargetCamera.targetTexture == Texture)
                TargetCamera.targetTexture = null;
            Texture.Release();
            DestroyObj(Texture);
            Texture = null;
        }

        private void OnDestroy()
        {
            ReleaseTexture();
            if (_canvas != null) DestroyObj(_canvas.gameObject);
            if (_screenCamera != null) DestroyObj(_screenCamera.gameObject);
        }

        private static void DestroyObj(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
