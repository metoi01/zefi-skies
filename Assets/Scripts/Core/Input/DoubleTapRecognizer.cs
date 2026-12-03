namespace Bendrunner.Core.Input
{
    /// <summary>
    /// Cift dokunma tanıyıcı (saf, zaman disaridan: PointerSample.Time). SwipeRecognizer'in YANINDA calisir, onun yerine degil:
    /// ayni ornek ve onun urettigi komutla beslenir; Tap komutu InputManager'a hic gecikmeden gecer (bu sinif komut
    /// tutmaz, yalniz "bu Tap ikinci mi" sorusunu yanitlar).
    ///
    /// Kurallar:
    ///  - Ikinci Tap, ilkinden en cok InputTuning.DoubleTapMaxGapSeconds sonra ve en cok DoubleTapSlopPixels uzakta ise
    ///    cift dokunmadir (true doner). Tetikten sonra durum sifirlanir: ucuncu dokunus yeni bir "ilk" Tap olur,
    ///    yani ust uste uc dokunus TEK tetik uretir (dort dokunus iki).
    ///  - Aradaki kaydirma (Lane/Jump/Slide komutu) ya da Tap olmayan bir birakis (uzun basma, esik alti surukleme,
    ///    iptal) bekleyen ilk Tap'i siler: kaydirma sonrasi dokunus cift sayilmaz.
    ///  - armed = false (kosu disi, duraklatma, arayuz uzerinde dokunus): hicbir sey hatirlanmaz, false doner;
    ///    menu/oyun sonu Tap'i boylece hic etkilenmez ve "baslat" dokunusu ikinci dokunusla birlesip tetik uretmez.
    /// </summary>
    public sealed class DoubleTapRecognizer
    {
        bool _hasTap;
        float _tapX;
        float _tapY;
        double _tapTime;

        /// <summary>Bekleyen (ilk) Tap var mi (test gozlemi).</summary>
        public bool HasPendingTap { get { return _hasTap; } }

        public void Reset()
        {
            _hasTap = false;
        }

        /// <summary>
        /// Ornegi ve SwipeRecognizer'in o ornek icin urettigi komutu besler. true: bu ornek cift dokunmayi tamamladi.
        /// </summary>
        public bool Feed(PointerSample s, InputCommand command, bool armed)
        {
            if (!armed)
            {
                _hasTap = false;
                return false;
            }

            if (IsSwipe(command))
            {
                _hasTap = false;
                return false;
            }

            switch (s.Phase)
            {
                case PointerPhase.Ended:
                    if (command != InputCommand.Tap)
                    {
                        _hasTap = false;
                        return false;
                    }
                    return RegisterTap(s);

                case PointerPhase.Canceled:
                    _hasTap = false;
                    return false;

                default: // Began, Moved: durum degismez (ikinci parmak inisi ilk Tap'i silmez)
                    return false;
            }
        }

        bool RegisterTap(PointerSample s)
        {
            if (_hasTap)
            {
                double gap = s.Time - _tapTime;
                float dx = s.X - _tapX;
                float dy = s.Y - _tapY;
                float slop = InputTuning.DoubleTapSlopPixels;
                if (gap >= 0.0 && gap <= InputTuning.DoubleTapMaxGapSeconds && dx * dx + dy * dy <= slop * slop)
                {
                    _hasTap = false;
                    return true;
                }
            }

            _hasTap = true;
            _tapX = s.X;
            _tapY = s.Y;
            _tapTime = s.Time;
            return false;
        }

        static bool IsSwipe(InputCommand c)
        {
            return c == InputCommand.LaneLeft || c == InputCommand.LaneRight
                || c == InputCommand.Jump || c == InputCommand.Slide;
        }
    }
}
