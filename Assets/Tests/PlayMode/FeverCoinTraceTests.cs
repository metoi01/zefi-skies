using System.Collections;
using System.IO;
using System.Text;
using Bendrunner.Tests.Variety;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Fever
{
    /// <summary>
    /// Denge ayari icin coin zaman dizisi (teshis): gercek Level, VarietyBot, Fever'in oyuncu etkisi kapali (olumler gercekci),
    /// 300 sn oyun zamani; her coin alimi (CollisionDetection.CollidedCoin = Flow girdisi) ve her yeniden baslama saniyesi
    /// FEVER_TRACE klasorune (varsayilan Logs/fever-trace) coins-&lt;tohum&gt;.txt olarak yazilir. FlowMeter parametreleri bu
    /// dizilerle Unity disinda benzetilir; sonuc FeverBalanceTests ile gercek oyunda dogrulanir. Yalniz elle/filtreyle.
    /// </summary>
    [Explicit("Teshis: coin zaman dizisi")]
    [Category("Diag")]
    public class FeverCoinTraceTests
    {
        private float _now;
        private StringBuilder _sb;
        private System.Action<GameObject> _onCoin;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_onCoin != null) CollisionDetection.CollidedCoin -= _onCoin;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest, Timeout(1800000)] public IEnumerator Seed31337() { return Trace(31337); }
        [UnityTest, Timeout(1800000)] public IEnumerator Seed4242() { return Trace(4242); }
        [UnityTest, Timeout(1800000)] public IEnumerator Seed9001() { return Trace(9001); }

        private IEnumerator Trace(int seed)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            _sb = new StringBuilder();
            _onCoin = go => _sb.Append("c ").Append(_now.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            DisableFeverBoost(w);
            CollisionDetection.CollidedCoin += _onCoin;
            yield return Frames(10);
            w.World.Begin(seed);
            yield return null;
            var bot = new VarietyBot(w.World, w.Player);
            const int total = 300 * 60;
            for (int f = 0; f < total; f++)
            {
                _now = f * Dt;
                bot.Step();
                yield return null;
                if (GameLogic._gameState == GameLogic.GameState.RestartingHold)
                {
                    _sb.Append("r ").Append(_now.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                    GameLogic.RestartRun();
                    yield return Frames(3);
                    bot.Reset();
                }
            }
            string dir = System.Environment.GetEnvironmentVariable("FEVER_TRACE");
            if (string.IsNullOrEmpty(dir)) dir = "Logs/fever-trace";
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "coins-" + seed + ".txt"), _sb.ToString());
            Assert.Greater(_sb.Length, 0);
        }
    }
}
