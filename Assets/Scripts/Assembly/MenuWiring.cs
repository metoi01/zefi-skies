using Bendrunner.Audio;
using Bendrunner.Pufo;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.UI;
using Bendrunner.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Menu sahnesinin baglayicisi: piksel boru hatti, gokyuzu + bulutlar, kisa bir seker yol parcasi
    /// ustunde yerinde kosan Pufo, UiRoot menu paneli. Oyna -> ses kilidi + tik sesi + Level.
    /// Yol egrilmesi menude kapali (kuresel _CurveStrength/_CurveX sahneler arasi kalir: burada 0 yazilir).
    /// </summary>
    public sealed class MenuWiring : MonoBehaviour
    {
        public Camera MenuCamera;
        public PixelRenderer Pixel;
        public SkyController Sky;
        public CloudField Clouds;
        public PufoRig Pufo;
        public MeshFilter RoadPiece;
        public AudioDirector Audio;
        public int InternalHeight = 320;
        public float RoadLength = 8f;

        /// <summary>Menude bulutlarin ileri akis hizi (m/sn). 0: yalniz yana suruklenme (Pufo kameraya bakar, gok arkasinda).</summary>
        public float CloudSpeed = 0f;
        public float PufoRun01 = 0.35f;

        public UiRoot Ui { get; private set; }

        private static readonly int CurveStrengthId = Shader.PropertyToID("_CurveStrength");
        private static readonly int CurveXId = Shader.PropertyToID("_CurveX");

        private Mesh _roadMesh;
        private bool _appliedReduced;
        private bool _reducedInit;

        private void Awake()
        {
            FrameRate.Apply();
            Shader.SetGlobalFloat(CurveStrengthId, 0f);
            Shader.SetGlobalFloat(CurveXId, 0f);

            Ui = UiRoot.Build();
            Ui.PlayRequested += HandlePlay;

            if (Pixel != null && MenuCamera != null)
            {
                Pixel.Setup(MenuCamera, InternalHeight);
                if (Sky != null)
                    Sky.InternalResolution = new Vector2Int(Pixel.Grid.InternalWidth, Pixel.Grid.InternalHeight);
            }
            PufoLook.ApplyLight();
            PufoLook.ApplyScale(Pufo, PufoTuning.MenuVisualScale);

            if (RoadPiece != null)
            {
                // Sabah profili (oyundaki ilk biyomun yolu; eski 960 koseli Build(length) artik kullanilmaz). Kendi mesh'i:
                // RoadProfiles onbellegine ve Level'in tema durumuna bagli degil, OnDestroy'da yok edilir.
                _roadMesh = RoadMeshBuilder.Build(RoadProfiles.CandyRibbon, RoadLength, 0f, ThemeData.Morning);
                RoadPiece.sharedMesh = _roadMesh;
                MeshRenderer mr = RoadPiece.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = WorldMaterials.Plain;
            }
        }

        private void OnEnable()
        {
            UiRoot.SoundEnabledChanged += HandleSoundChanged;
        }

        private void OnDisable()
        {
            UiRoot.SoundEnabledChanged -= HandleSoundChanged;
        }

        private void OnDestroy()
        {
            if (Ui != null) Ui.PlayRequested -= HandlePlay;
            if (_roadMesh != null) Destroy(_roadMesh);
        }

        private void Start()
        {
            if (Audio != null)
            {
                Audio.SetEnabled(Ui.SoundEnabled);
                AudioUnlockGate.ApplyTo(Audio);
            }
            if (Pufo != null) Pufo.SetState(PufoState.Run);
            PufoLook.ApplyEgg(Pufo);
            ApplyMotion(true);
        }

        private void Update()
        {
            if (Clouds != null) Clouds.Speed = CloudSpeed;
            if (Pufo != null) Pufo.RunSpeed01 = PufoRun01;
            ApplyMotion(false);
        }

        private void ApplyMotion(bool force)
        {
            bool rm = MotionSettings.ReducedMotion;
            if (!force && _reducedInit && rm == _appliedReduced) return;
            _reducedInit = true;
            _appliedReduced = rm;
            if (Pufo != null) Pufo.ReducedMotion = rm;
            if (Clouds != null) Clouds.ReducedMotion = rm;
            if (Sky != null) Sky.ReducedMotion = rm;
            if (Ui != null) Ui.ReducedMotion = rm;
        }

        private void HandlePlay()
        {
            AudioUnlockGate.Notify(Audio);
            if (Audio != null) Audio.PlayClick();
            SceneManager.LoadScene(UiRoot.LevelScene);
        }

        private void HandleSoundChanged(bool on)
        {
            if (Audio != null) Audio.SetEnabled(on);
        }
    }
}
