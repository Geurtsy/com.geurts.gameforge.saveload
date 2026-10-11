using System;
using System.IO;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using Geurts.GameForge.SaveLoad;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Explicit isolated Windows-player probe; compiled into a private fixture only, never installed as consumer runtime.</summary>
public sealed class SaveLoadPlayerProbe : MonoBehaviour
{
    private async void Start()
    {
        string phase = Environment.GetEnvironmentVariable("GGF_SAVELOAD_PLAYER_PHASE") ?? "single";
        var report = new Report { unityVersion = Application.unityVersion, packageVersion = SaveLoadBrick.PackageVersion, phase = phase };
        string profileId = phase == "write" || phase == "read" ? "validation_cold" : "validation_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string owned = Path.Combine(Application.persistentDataPath, "GeurtsGameForge", "SaveLoad", profileId);
        SaveProfile profile = null;
        try
        {
            Require(SceneManager.GetSceneByName("SCN_BigBang").isLoaded && gameObject.scene.name == "SCN_DevPlayground", "Ordinary bootstrap and additive content scenes", report);
            Require(BrickHost.Current != null && BrickHost.Current.TryGet<ISaveLoadService>(out _), "Actual God capability discovery", report);
            BrickHost.Current.TryGet<ISaveLoadService>(out var service);
            profile = ScriptableObject.CreateInstance<SaveProfile>(); profile.Configure(profileId, new[] { "player_transform", "coins" });
            var transform = gameObject.AddComponent<SavedTransformParticipant>(); transform.Configure("player_transform", gameObject.transform); gameObject.transform.localPosition = new Vector3(1, 2, 3);
            var coins = gameObject.AddComponent<SavedValueParticipant>(); coins.Configure("coins", SAVE_VALUE_KIND.INTEGER); coins.SetInteger(12);
            var binding = gameObject.AddComponent<SaveLoadBinding>(); binding.Configure(profile, "slot_1", new MonoBehaviour[] { transform, coins }); binding.SetProgress("Windows player");
            if (phase == "read")
            {
                coins.SetInteger(99); gameObject.transform.localPosition = Vector3.zero;
                binding.Load(); await Complete(binding);
                Require(binding.LastResult.Succeeded && coins.Integer == 13 && gameObject.transform.localPosition == new Vector3(1, 2, 3), "Fresh Windows process restores previous process data: " + binding.LastStatus + " / " + binding.LastMessage, report);
                report.success = true; return;
            }
            binding.Save(); await Complete(binding);
            Require(binding.LastResult.Succeeded, "Standard no-code Save control commits: " + binding.LastStatus + " / " + binding.LastMessage, report);
            coins.SetInteger(99); gameObject.transform.localPosition = Vector3.zero; var prior = binding.LastResult;
            binding.Load(); await Complete(binding, prior);
            Require(binding.LastResult.Succeeded && coins.Integer == 12 && gameObject.transform.localPosition == new Vector3(1, 2, 3), "Standard no-code Load restores authored providers", report);
            coins.SetInteger(13); prior = binding.LastResult; binding.Save(); await Complete(binding, prior);
            coins.SetInteger(99); prior = binding.LastResult; binding.LoadBackup(); await Complete(binding, prior);
            Require(binding.LastResult.Succeeded && coins.Integer == 12, "Explicit backup control restores previous primary", report);
            Require((await service.ListAsync(profile)).Slots.Count == 1, "Runtime slot metadata discovery", report);
            BrickHost.Current.SetEnabled(SaveLoadBrick.PackageId, false);
            Require(!service.Available && !BrickHost.Current.TryGet<ISaveLoadService>(out _), "Disable withdraws actual capability", report);
            BrickHost.Current.SetEnabled(SaveLoadBrick.PackageId, true); BrickHost.Current.TryGet<ISaveLoadService>(out var restarted);
            coins.SetInteger(99);
            var restored = await restarted.LoadAsync(profile, "slot_1", new ISaveParticipant[] { transform, coins });
            Require(restored.Succeeded && coins.Integer == 13 && !ReferenceEquals(service, restarted), "Restart reads retained local data through a fresh capability", report);
            Require(SceneManager.GetSceneByName("SCN_BigBang").isLoaded && gameObject.scene.name == "SCN_DevPlayground", "Persistence preserves scene ownership and content", report);
            binding.Cancel(); binding.enabled = false;
            Require(binding.AutosavePaused && binding.LastStatus == SAVE_STATUS.CANCELLED, "Binding cancellation/disable pauses work", report);
            report.success = true;
        }
        catch (Exception error) { report.error = error.ToString(); }
        finally
        {
            if (profile) Destroy(profile);
            if (phase != "write" && Directory.Exists(owned))
            {
                string expected = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "GeurtsGameForge", "SaveLoad")) + Path.DirectorySeparatorChar;
                if (Path.GetFullPath(owned).StartsWith(expected, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(owned) == profileId && (File.GetAttributes(owned) & FileAttributes.ReparsePoint) == 0) Directory.Delete(owned, true);
            }
            string target = Environment.GetEnvironmentVariable("GGF_SAVELOAD_PLAYER_REPORT");
            if (!string.IsNullOrEmpty(target)) File.WriteAllText(target, JsonUtility.ToJson(report, true));
            Application.Quit(report.success ? 0 : 1);
        }
    }
    private static async Task Complete(SaveLoadBinding binding, SaveResult prior = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (ReferenceEquals(binding.LastResult, prior)) { if (DateTime.UtcNow > deadline) throw new TimeoutException("Standard binding did not complete."); await Task.Delay(10); }
    }
    private static void Require(bool condition, string scope, Report report)
    { if (!condition) throw new InvalidOperationException(scope + " failed."); report.passed++; }
    [Serializable] private sealed class Report { public bool success; public int passed; public string unityVersion, packageVersion, phase, error; }
}
