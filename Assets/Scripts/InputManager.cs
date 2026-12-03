using System;
using Bendrunner.Core.Input;
using UnityEngine;

/// <summary>
/// Ham Input'u okuyan TEK yer. Fare/dokunma -> PointerSample -> SwipeRecognizer; klavye -> KeyboardMapper.
/// Komutlar CommandIssued ile yayilir; eski statik olaylar (geriye uyum) ayni komuttan turetilir.
/// Oyun disi durumlarda (ReadyToStart, RestartingHold) yalniz Tap, Space ve Enter onemlidir.
/// Cift dokunma (DoubleTapRecognizer) ve E tusu InputCommand.UsePowerUp verir; yalniz kosu surerken (duraklatilmamis, arayuz
/// uzerinde degil). Ilk Tap hic gecikmez: Tap her zaman hemen yayilir, UsePowerUp ikinci dokunusun ARDINDAN eklenir.
/// Calisma sirasi -50: girdi, PlayerController.Update'ten (0) ONCE okunur; komut ayni karede hareket eder.
/// Parmak yatay kayarken esige varmadan PlayerEvents.LaneIntent (yalniz gorsel niyet) yayilir.
/// </summary>
[DefaultExecutionOrder(InputManager.ExecutionOrder)]
public class InputManager : MonoBehaviour
{
    /// <summary>PlayerController'dan (0) once: ayni kare yaniti.</summary>
    public const int ExecutionOrder = -50;

    // Eski olaylar (PlayerController ve GameLogic abone): davranis ayni kaldi.
    public static Action OnMouseClicked;      // Tap
    public static Action<int> ArrowClicked;   // -1 sol, +1 sag
    public static Action OnJumpTriggered;
    public static Action OnSlideTriggered;

    /// <summary>Tum komutlar tek yerden; yeni kod buna abone olur.</summary>
    public static event Action<InputCommand> CommandIssued;

    private static readonly KeyCode[] GameplayKeys =
    {
        KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.UpArrow, KeyCode.DownArrow,
        KeyCode.A, KeyCode.D, KeyCode.W, KeyCode.S, KeyCode.Space, KeyCode.E
    };

    private static readonly KeyCode[] JumpHoldKeys = { KeyCode.UpArrow, KeyCode.W, KeyCode.Space };

    private readonly SwipeRecognizer _swipe = new SwipeRecognizer();
    private readonly DoubleTapRecognizer _doubleTap = new DoubleTapRecognizer();
    private bool _doubleTapFired;
    private readonly LaneIntentTracker _intent = new LaneIntentTracker();
    private bool _mouseDragging;
    private bool _pointerFromTouch;
    private int _touchFingerId;

    // Basili tutma (Puf suzulme). Gercek girdi Update'te yazilir; Inject* testler/sahte girdi icin ayri tutulur.
    private static bool _keyHeld, _pointerJumpHeld, _injectedJumpHeld, _injectedPointerHeld;

    /// <summary>Ziplama tusu (Yukari/W/Bosluk) su an basili (yalniz Playing'de okunur).</summary>
    public static bool IsJumpHeld => _keyHeld || _injectedJumpHeld;

    /// <summary>
    /// Parmak/fare YUKARI kaydirmayla Jump verdi ve hala ekranda. Kisa kaydirip birakmak tutma sayilmaz
    /// (birakinca false); yatay/asagi kaydirma ya da dokunma hic sayilmaz.
    /// </summary>
    public static bool IsPointerHeld => _pointerJumpHeld || _injectedPointerHeld;

    /// <summary>Suzulme icin "basili" (tus ya da parmak).</summary>
    public static bool IsGlideHeld => IsJumpHeld || IsPointerHeld;

    /// <summary>Test/sahte girdi: ziplama tusu basili durumunu zorlar (gercek girdiye eklenir).</summary>
    public static void InjectJumpHeld(bool held) { _injectedJumpHeld = held; }

    /// <summary>Test/sahte girdi: yukari kaydirma sonrasi parmagin ekranda kalmasini zorlar.</summary>
    public static void InjectPointerHeld(bool held) { _injectedPointerHeld = held; }

    private void OnDisable()
    {
        // Sahne degisince basili durum asili kalmasin.
        _keyHeld = false;
        _pointerJumpHeld = false;
    }

    /// <summary>
    /// Komutu yayar (CommandIssued + eski olaylar). Update'in durum suzgecinden GECMEZ;
    /// testler ve sahte girdi icin acik. Oyun mantigi kendi durumunu zaten kontrol eder.
    /// </summary>
    public static void Inject(InputCommand command)
    {
        if (command == InputCommand.None) return;

        CommandIssued?.Invoke(command);
        switch (command)
        {
            case InputCommand.LaneLeft:
                ArrowClicked?.Invoke(-1);
                break;
            case InputCommand.LaneRight:
                ArrowClicked?.Invoke(1);
                break;
            case InputCommand.Jump:
                OnJumpTriggered?.Invoke();
                break;
            case InputCommand.Slide:
                OnSlideTriggered?.Invoke();
                break;
            case InputCommand.Tap:
                OnMouseClicked?.Invoke();
                break;
        }
    }

    void Update()
    {
        bool playing = GameLogic._gameState == GameLogic.GameState.Playing;

        // Isaretci her karede beslenir (tanima durumu tutarli kalsin); oyun disinda yalniz Tap gecer.
        InputCommand pointerCommand = ReadPointer();
        if (pointerCommand != InputCommand.None && (playing || pointerCommand == InputCommand.Tap))
        {
            Inject(pointerCommand);
        }
        if (_doubleTapFired)
        {
            _doubleTapFired = false;
            if (playing) Inject(InputCommand.UsePowerUp);
        }

        _keyHeld = false;
        if (playing)
        {
            for (int i = 0; i < JumpHoldKeys.Length; i++)
                if (Input.GetKey(JumpHoldKeys[i])) { _keyHeld = true; break; }

            for (int i = 0; i < GameplayKeys.Length; i++)
            {
                if (Input.GetKeyDown(GameplayKeys[i]))
                {
                    Inject(KeyboardMapper.Map(GameplayKeys[i]));
                }
            }
        }
        else if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) ||
                 Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Inject(InputCommand.Tap);
        }
    }

    private InputCommand ReadPointer()
    {
        PointerSample sample;
        bool have = Input.touchCount > 0 ? TryReadTouch(out sample) : TryReadMouse(out sample);
        if (!have)
        {
            if (Input.touchCount == 0 && !Input.GetMouseButton(0)) _pointerJumpHeld = false;
            return InputCommand.None;
        }

        InputCommand command = _swipe.Feed(sample, Screen.width, Screen.height);

        // Niyet (gorsel on-yatis): yalniz oyunda yayilir; sifira donus her zaman yayilir (asili kalmasin).
        if (_intent.Feed(sample, Screen.width, Screen.height, command != InputCommand.None) &&
            (GameLogic._gameState == GameLogic.GameState.Playing || _intent.Dir == 0))
        {
            Bendrunner.PlayerEvents.RaiseLaneIntent(_intent.Dir, _intent.Amount01);
        }

        // Basili tutma: bu parmak hareketi Jump verdiyse parmak kalkana dek "basili".
        if (sample.Phase == PointerPhase.Began || sample.Phase == PointerPhase.Ended || sample.Phase == PointerPhase.Canceled)
            _pointerJumpHeld = false;
        else if (command == InputCommand.Jump)
            _pointerJumpHeld = true;

        // Cift dokunma: yalniz kosu surerken (duraklatma timeScale 0'dir, oyun durumu Playing kalir) ve dokunus arayuzde
        // degilken (HUD rozeti/duraklat dugmesi). Kosu disinda hicbir sey hatirlanmaz: "baslat" dokunusu ikinciyle birlesmez.
        bool armed = GameLogic._gameState == GameLogic.GameState.Playing && Time.timeScale > 0f
                     && !(command == InputCommand.Tap && IsPointerOverUi());
        if (_doubleTap.Feed(sample, command, armed)) _doubleTapFired = true;

        // Oyun sonu panelindeki dugmeye dokunmak "yeniden basla" Tap'i sayilmasin
        // (dugme zaten kendi akisini calistirir; cift yeniden baslama olur).
        if (command == InputCommand.Tap &&
            GameLogic._gameState == GameLogic.GameState.RestartingHold &&
            IsPointerOverUi())
        {
            return InputCommand.None;
        }
        return command;
    }

    // Tek parmak izlenir (ilk dokunus); sonraki parmaklar yok sayilir.
    private bool TryReadTouch(out PointerSample sample)
    {
        Touch t = Input.GetTouch(0);
        _mouseDragging = false;
        _pointerFromTouch = true;
        _touchFingerId = t.fingerId;

        PointerPhase phase;
        switch (t.phase)
        {
            case TouchPhase.Began: phase = PointerPhase.Began; break;
            case TouchPhase.Ended: phase = PointerPhase.Ended; break;
            case TouchPhase.Canceled: phase = PointerPhase.Canceled; break;
            default: phase = PointerPhase.Moved; break; // Moved, Stationary
        }
        sample = new PointerSample(phase, t.position.x, t.position.y, Time.realtimeSinceStartupAsDouble);
        return true;
    }

    private bool TryReadMouse(out PointerSample sample)
    {
        sample = default;
        // Dokunma varken (simulateMouseWithTouches) fare ornekleri atilir; cift tetik olmaz.
        if (!PointerArbiter.Accept(false, Input.touchCount)) return false;

        _pointerFromTouch = false;
        Vector3 p = Input.mousePosition;
        double now = Time.realtimeSinceStartupAsDouble;

        if (Input.GetMouseButtonDown(0))
        {
            _mouseDragging = true;
            sample = new PointerSample(PointerPhase.Began, p.x, p.y, now);
            return true;
        }
        if (Input.GetMouseButtonUp(0))
        {
            _mouseDragging = false;
            sample = new PointerSample(PointerPhase.Ended, p.x, p.y, now);
            return true;
        }
        if (_mouseDragging && Input.GetMouseButton(0))
        {
            sample = new PointerSample(PointerPhase.Moved, p.x, p.y, now);
            return true;
        }
        return false;
    }

    private bool IsPointerOverUi()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null) return false;
        return _pointerFromTouch ? es.IsPointerOverGameObject(_touchFingerId) : es.IsPointerOverGameObject();
    }
}
