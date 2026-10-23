// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.IO;
using System.Threading.Tasks;
using Geurts.GameForge.SaveLoad;
using NUnit.Framework;
using UnityEngine;

namespace Geurts.GameForge.Examples.Tests
{
    /// <summary>Runs the published score recipe against real isolated files, including failed restore and service withdrawal.</summary>
    public sealed class SaveLoadIntegrationRecipeTests
    {
        /// <summary>Verifies score round-trip, missing-slot preservation, disposed-service refusal and owned storage cleanup.</summary>
        /// <returns>The completed real file workflow on Unity's main thread.</returns>
        [Test] public async Task ScoreRoundTripFailureAndCleanup()
        {
            string parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "GGFRecipes"));
            string root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            Assert.That(root.Length + 100, Is.LessThan(260), "Use a shorter temporary root before running this fixture.");
            var profile = ScriptableObject.CreateInstance<SaveProfile>();
            var service = new SaveLoadService(root);
            try
            {
                profile.Configure("recipe", new[] { "score" });
                var score = new GeurtsGameForgeSaveLoadGameplayExample.ScoreParticipant { Value = 41 };
                var saved = await GeurtsGameForgeSaveLoadGameplayExample.SaveAsync(service, profile, "slot_0", score);
                Assert.That(saved.Succeeded, Is.True, saved.Message);
                string primary = Path.Combine(root, "recipe", "slot_0.save");
                byte[] committed = File.ReadAllBytes(primary);
                score.Value = 99;
                var loaded = await GeurtsGameForgeSaveLoadGameplayExample.LoadAsync(service, profile, "slot_0", score);
                Assert.That(loaded.Succeeded, Is.True, loaded.Message);
                Assert.That(score.Value, Is.EqualTo(41));
                score.Value = 73;
                var missing = await GeurtsGameForgeSaveLoadGameplayExample.LoadAsync(service, profile, "missing_slot", score);
                Assert.That(missing.Status, Is.EqualTo(SAVE_STATUS.NOT_FOUND));
                Assert.That(score.Value, Is.EqualTo(73), "Failure must not reset game state.");
                Assert.That(File.ReadAllBytes(primary), Is.EqualTo(committed));
                service.Dispose();
                var withdrawn = await GeurtsGameForgeSaveLoadGameplayExample.SaveAsync(service, profile, "slot_0", score);
                Assert.That(withdrawn.Status, Is.EqualTo(SAVE_STATUS.UNAVAILABLE));
                Assert.That(File.ReadAllBytes(primary), Is.EqualTo(committed));
            }
            finally
            {
                // Remove only this invocation's unique storage; no player-save or module-settings directory is used.
                service.Dispose(); UnityEngine.Object.DestroyImmediate(profile);
                Assert.That(Path.GetDirectoryName(Path.GetFullPath(root)), Is.EqualTo(parent));
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            Assert.That(Directory.Exists(root), Is.False);
        }
    }
}
