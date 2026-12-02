using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>Hedef kare hizi: WebGL ve mobil oynaticida 60. Editor ve testlerde dokunulmaz (testler hizli kossun).</summary>
    public static class FrameRate
    {
        public const int Target = 60;

        public static void Apply()
        {
            if (Application.isEditor) return;
            if (Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer)
                Application.targetFrameRate = Target;
        }
    }
}
