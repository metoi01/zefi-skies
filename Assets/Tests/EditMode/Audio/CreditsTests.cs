using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Audio
{
    // Assets/Audio altindaki her ses dosyasi CREDITS.md'de adiyla, CC0 ve kaynak baglantisiyla gecmeli.
    public class CreditsTests
    {
        private static readonly string[] AudioExtensions = { ".wav", ".ogg", ".mp3" };

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private static string[] AudioFileNames()
        {
            string dir = Path.Combine(Application.dataPath, "Audio");
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(Path.GetFileName)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
        }

        [Test]
        public void ThereAreAudioFilesToCheck()
        {
            Assert.GreaterOrEqual(AudioFileNames().Length, 10);
        }

        [TestCaseSource(nameof(AudioFileNames))]
        public void CreditsMentionsFile_WithCc0AndSourceUrl(string fileName)
        {
            string[] lines = File.ReadAllLines(Path.Combine(ProjectRoot, "CREDITS.md"));
            string line = lines.FirstOrDefault(l => l.Contains(fileName));
            Assert.IsNotNull(line, fileName + " CREDITS.md'de gecmiyor");
            StringAssert.Contains("CC0", line, fileName + " satirinda lisans yok");
            StringAssert.Contains("https://", line, fileName + " satirinda kaynak baglantisi yok");
        }
    }
}
