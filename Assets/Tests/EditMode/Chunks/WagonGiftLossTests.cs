using System;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Hediye kaybi sayimi: ZoneEventSchedule'in hediye verdigi parcada vagon guvertesi hediye yuvasini
    /// (z 18) kapliyorsa SkyDropDirector hediyeyi atlar (DeckCoversSlot). Kalip basina sayi TestContext'e yazilir.
    /// </summary>
    public class WagonGiftLossTests
    {
        [Test]
        public void GiftsLostToWagonChunks_CountedPerPattern()
        {
            int gifts = 0, lost = 0, lostTutorial = 0, lostClimb = 0, lostOther = 0, chunks = 0, wagonChunks = 0;
            const int Seeds = 200, ChunksPerRun = 200;
            for (int seed = 0; seed < Seeds; seed++)
            {
                var c = new PatternComposer(seed, true, 0f);
                c.WagonsEnabled = true;
                for (int i = 0; i < ChunksPerRun; i++)
                {
                    float k = Math.Min(1f, i / 150f);
                    ChunkMeta m = c.Next(12f + 12f * k, k);
                    chunks++;
                    if (m.Decks.Count > 0) wagonChunks++;
                    if (!c.LastEvents.Gift) continue;
                    gifts++;
                    bool covered = false;
                    for (int d = 0; d < m.Decks.Count; d++)
                        if (PowerUpSchedule.SlotZ >= m.Decks[d].ZStart && PowerUpSchedule.SlotZ <= m.Decks[d].ZEnd) covered = true;
                    if (!covered) continue;
                    lost++;
                    if (m.PatternId.StartsWith(PatternLibrary.WagonTutorial.Id, StringComparison.Ordinal)) lostTutorial++;
                    else if (m.PatternId.StartsWith("W_ClimbOrDodge", StringComparison.Ordinal)) lostClimb++;
                    else lostOther++;
                }
            }
            string line = "[HEDIYE] " + Seeds + " tohum x " + ChunksPerRun + " parca (hiz 12->24): parca " + chunks + ", vagonlu parca " + wagonChunks
                          + ", hediye " + gifts + ", vagon yuzunden atlanan " + lost + " (%" + (100.0 * lost / Math.Max(1, gifts)).ToString("0.0")
                          + "; ogretici " + lostTutorial + ", W_ClimbOrDodge " + lostClimb + ", diger " + lostOther + ")";
            TestContext.Out.WriteLine(line);
            UnityEngine.Debug.Log(line);
            Assert.Greater(gifts, 0, "hediye uretildi");
            Assert.AreEqual(0, lostOther, "yalniz iki vagon kalibi var");
        }
    }
}
