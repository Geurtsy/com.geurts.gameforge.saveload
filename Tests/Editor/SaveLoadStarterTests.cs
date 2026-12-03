// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.SaveLoad.Editor;
using Geurts.GameForge.God;
using Geurts.GameForge.God.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Geurts.GameForge.SaveLoad.Tests
{
    /// <summary>Checks package discovery, capability cleanup and read-only window opening.</summary>
    public sealed class SaveLoadStarterTests
    {
        /// <summary>Checks the installed package identity, version, mandatory dependency, and stripping declarations.</summary>
        [Test]
        public void PackageContractMatchesManifestAndPreservation()
        {
            var brick = new SaveLoadBrick();
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SaveLoadBrick).Assembly);
            Assert.That(package, Is.Not.Null, "Run from an installed UPM package, not copied source files.");
            Assert.That(package.name, Is.EqualTo(brick.Id));
            Assert.That(package.version, Is.EqualTo(brick.Version));
            Assert.That(brick.Dependencies, Is.EqualTo(new[] { BrickHost.GodId }));
            Assert.That(package.dependencies.Count(dependency => dependency.name.StartsWith("com.geurts.", StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(package.dependencies.Single(dependency => dependency.name == BrickHost.GodId).version, Is.EqualTo("0.45.0"));
            Assert.That(typeof(SaveLoadBrick).GetCustomAttribute<BrickAttribute>(), Is.Not.Null);
            Assert.That(typeof(SaveLoadBrick).GetCustomAttribute<PreserveAttribute>(), Is.Not.Null);
            Assert.That(File.ReadAllText(Path.Combine(package.resolvedPath, "Runtime", "link.xml")), Does.Contain(typeof(SaveLoadBrick).FullName));
            MethodInfo opener = typeof(SaveLoadWindow).GetMethod(nameof(SaveLoadWindow.Open));
            Assert.That(opener.GetCustomAttribute<BrickEditorMenuAttribute>().PackageId, Is.EqualTo(brick.Id));
            Assert.That(opener.GetCustomAttribute<MenuItem>().menuItem, Is.EqualTo("Tools/Geurts Game Forge/Save and Load"));
        }

        /// <summary>Verifies one optional unscaled wait, with immediate cleanup during a busy operation, pause or disable.</summary>
        /// <returns>The isolated Play Mode autosave lifecycle checks.</returns>
        [UnityTest]
        public IEnumerator AutosaveWaitsOnlyWhileTheBindingCanSave()
        {
            bool previousReloadSetting = EditorSettings.enterPlayModeOptionsEnabled;
            var previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            try
            {
                yield return new EnterPlayMode(expectDomainReload: false);
                var registry = BrickHost.Current;
                registry.Unregister(SaveLoadBrick.PackageId);
                var provider = new AutosaveProbe();
                registry.Register(provider);
                var profile = ScriptableObject.CreateInstance<SaveProfile>();
                var owner = new GameObject("CTRL_AutosaveTimerFixture");
                var timer = typeof(SaveLoadBinding).GetField("_autosaveTimer", BindingFlags.Instance | BindingFlags.NonPublic);
                float previousTimeScale = Time.timeScale;
                const float Interval = 0.12f;
                try
                {
                    Time.timeScale = 0;
                    profile.Configure("autosave_fixture", new[] { "state" });
                    owner.SetActive(false);
                    var participant = owner.AddComponent<SavedValueParticipant>();
                    participant.Configure("state", SAVE_VALUE_KIND.INTEGER);
                    var binding = owner.AddComponent<SaveLoadBinding>();
                    binding.Configure(profile, "slot_1", new[] { participant });
                    owner.SetActive(true);
                    yield return new WaitForSecondsRealtime(Interval * 1.5f);
                    Assert.That(timer.GetValue(binding), Is.Null);
                    Assert.That(provider.Saves, Is.Zero);
                    binding.Save();
                    Assert.That(provider.Saves, Is.EqualTo(1));
                    Assert.That(timer.GetValue(binding), Is.Null);

                    binding.enabled = false;
                    using (var authored = new SerializedObject(binding))
                    {
                        authored.FindProperty("_autosaveSeconds").floatValue = Interval;
                        authored.ApplyModifiedPropertiesWithoutUndo();
                    }
                    var held = new TaskCompletionSource<SaveResult>();
                    provider.NextCompletion = held.Task;
                    binding.enabled = true;
                    Assert.That(timer.GetValue(binding), Is.Not.Null);
                    Assert.That(provider.Saves, Is.EqualTo(1));
                    yield return WaitForSaves(provider, 2);
                    Assert.That(timer.GetValue(binding), Is.Null);
                    yield return new WaitForSecondsRealtime(Interval * 1.5f);
                    Assert.That(provider.Saves, Is.EqualTo(2), "Busy time must never admit a second save.");

                    held.SetResult(new SaveResult(SAVE_STATUS.SUCCEEDED, "Completed fixture save."));
                    yield return WaitForSaves(provider, 3);
                    Assert.That(Time.timeScale, Is.Zero);
                    binding.Cancel();
                    Assert.That(binding.AutosavePaused, Is.True);
                    Assert.That(timer.GetValue(binding), Is.Null);
                    yield return new WaitForSecondsRealtime(Interval * 1.5f);
                    Assert.That(provider.Saves, Is.EqualTo(3));

                    provider.NextCompletion = Task.FromResult(new SaveResult(SAVE_STATUS.IO_FAILED, "Fixture write failure."));
                    binding.ResumeAutosave();
                    Assert.That(provider.Saves, Is.EqualTo(3), "Resume must start a full interval.");
                    yield return WaitForSaves(provider, 4);
                    Assert.That(binding.LastStatus, Is.EqualTo(SAVE_STATUS.IO_FAILED));
                    Assert.That(binding.AutosavePaused, Is.True);
                    Assert.That(timer.GetValue(binding), Is.Null);
                    yield return new WaitForSecondsRealtime(Interval * 1.5f);
                    Assert.That(provider.Saves, Is.EqualTo(4));

                    binding.ResumeAutosave();
                    yield return WaitForSaves(provider, 5);
                    Assert.That(binding.LastResult.Succeeded, Is.True);
                    binding.enabled = false;
                    Assert.That(timer.GetValue(binding), Is.Null);
                    yield return new WaitForSecondsRealtime(Interval * 1.5f);
                    Assert.That(provider.Saves, Is.EqualTo(5));
                }
                finally
                {
                    Time.timeScale = previousTimeScale;
                    UnityEngine.Object.DestroyImmediate(owner);
                    UnityEngine.Object.DestroyImmediate(profile);
                    BrickHost.Initialize();
                }
                yield return new ExitPlayMode();
            }
            finally
            {
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorSettings.enterPlayModeOptionsEnabled = previousReloadSetting;
            }
        }

        /// <summary>Waits for the expected admission count independently of gameplay time scale.</summary>
        /// <param name="provider">The isolated persistence receiver.</param>
        /// <param name="expected">Exact number of admitted saves at this boundary.</param>
        /// <returns>The bounded wait for Unity to execute the timer.</returns>
        private static IEnumerator WaitForSaves(AutosaveProbe provider, int expected)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (provider.Saves < expected && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(provider.Saves, Is.EqualTo(expected));
        }

        /// <summary>Supplies a controllable God-owned save receiver without opening files.</summary>
        private sealed class AutosaveProbe : IBrick, ISaveLoadService
        {
            public string Id => "com.geurts.gameforge.saveload.autosave-probe";
            public string DisplayName => "Autosave fixture";
            public string Version => "1.0.0";
            public string[] Dependencies => new[] { BrickHost.GodId };
            public bool Available => true;
            internal int Saves { get; private set; }
            internal Task<SaveResult> NextCompletion { get; set; }
            /// <summary>Supplies the controlled capability to the real registry.</summary>
            /// <param name="context">God's scope for the disposable provider.</param>
            public void Start(BrickContext context) => context.Provide<ISaveLoadService>(this);
            /// <summary>Leaves the controlled results with the test that created them.</summary>
            public void Stop() { }
            /// <summary>Counts one admitted save and consumes an optional controlled completion.</summary>
            /// <param name="profile">The fixture's authored profile.</param>
            /// <param name="slotId">The selected fixture slot.</param>
            /// <param name="participants">Explicit fixture state owners.</param>
            /// <param name="metadata">The binding's optional progress data.</param>
            /// <param name="cancellation">The binding's cancellation request.</param>
            /// <returns>The saved operation's configured completion.</returns>
            public Task<SaveResult> SaveAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, SaveMetadata metadata = null, CancellationToken cancellation = default)
            {
                Saves++;
                var result = NextCompletion;
                NextCompletion = null;
                return result ?? Task.FromResult(new SaveResult(SAVE_STATUS.SUCCEEDED, "Fixture save."));
            }
            /// <summary>Rejects restore calls outside this save-only fixture.</summary>
            public Task<SaveResult> LoadAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, SAVE_SOURCE source = SAVE_SOURCE.PRIMARY, CancellationToken cancellation = default)
                => throw new NotSupportedException();
            /// <summary>Rejects inventory calls outside this save-only fixture.</summary>
            public Task<SaveResult> ListAsync(SaveProfile profile, CancellationToken cancellation = default) => throw new NotSupportedException();
            /// <summary>Rejects migrations outside this save-only fixture.</summary>
            public IDisposable RegisterMigration(ISaveMigration migration) => throw new NotSupportedException();
            /// <summary>Leaves this fixture without session state.</summary>
            public void EndPersistenceSession() { }
        }

        /// <summary>Checks dependency waiting, repeated starts and stops without writing settings or creating gameplay objects.</summary>
        [Test]
        public void LifecycleWaitsForGodAndLeavesProjectContentUnchanged()
        {
            string storePath = Path.Combine(Path.GetTempPath(), "GeurtsStarterTests", Guid.NewGuid().ToString("N"));
            string[] beforeScenes = SceneState();
            ulong[] beforeObjects = SceneObjects();
            var brick = new SaveLoadBrick();
            brick.Stop();
            brick.Stop();
            using (var registry = new BrickRegistry(new BrickSettingsStore(storePath)))
            {
                Assert.That(registry.Register(brick), Is.True);
                Assert.That(registry.Find(brick.Id).Status, Is.EqualTo(BRICK_STATUS.WAITING_FOR_DEPENDENCY));
                registry.Register(new TestGod());
                Assert.That(registry.Find(brick.Id).Status, Is.EqualTo(BRICK_STATUS.RUNNING));
                Assert.That(registry.TryGet<ISaveLoadService>(out var service), Is.True); Assert.That(service.Available, Is.True);
                registry.Unregister(BrickHost.GodId);
                Assert.That(service.Available, Is.False); Assert.That(registry.TryGet<ISaveLoadService>(out _), Is.False);
                Assert.That(registry.Find(brick.Id).Status, Is.EqualTo(BRICK_STATUS.WAITING_FOR_DEPENDENCY));
                registry.Register(new TestGod());
                Assert.That(registry.Find(brick.Id).Status, Is.EqualTo(BRICK_STATUS.RUNNING));
            }
            Assert.That(Directory.Exists(storePath), Is.False, "Capability publication must not create settings.");
            Assert.That(SceneState(), Is.EqualTo(beforeScenes));
            Assert.That(SceneObjects(), Is.EqualTo(beforeObjects));
        }

        /// <summary>Checks menu reachability, truthful scope, theme reuse, and preservation of existing scene and settings state.</summary>
        [Test]
        public void PrimaryMenuIsTruthfulAndReadOnly()
        {
            SaveLoadWindow existing = Resources.FindObjectsOfTypeAll<SaveLoadWindow>().FirstOrDefault();
            string[] beforeScenes = SceneState();
            ulong[] beforeObjects = SceneObjects();
            string settingsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ProjectSettings", "GeurtsGameForge", SaveLoadBrick.PackageId + ".json"));
            byte[] beforeSettings = File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null;
            SaveLoadWindow window = null;
            try
            {
                SaveLoadWindow.Open();
                window = Resources.FindObjectsOfTypeAll<SaveLoadWindow>().Single();
                window.CreateGUI();
                VisualElement root = window.rootVisualElement;
                Assert.That(root.ClassListContains(ForgeEditorTheme.RootClass), Is.True);
                Assert.That(root.styleSheets.count, Is.GreaterThan(0));
                Assert.That(root.Q<TabView>("save-load-tabs"), Is.Not.Null);
                Assert.That(root.Query<Tab>().ToList().Count, Is.EqualTo(3));
                Assert.That(root.Q<Label>("release-scope").text, Does.Contain("Local saving").And.Contain("optional cloud").And.Contain(SaveLoadBrick.PackageVersion));
                Assert.That(root.Q<Button>("create-profile-button"), Is.Not.Null);
                Assert.That(root.Q<Label>("authoring-result").text, Is.EqualTo("No profile creation requested."));
                Assert.That(SceneState(), Is.EqualTo(beforeScenes));
                Assert.That(SceneObjects(), Is.EqualTo(beforeObjects));
                Assert.That(File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null, Is.EqualTo(beforeSettings));
            }
            finally
            {
                if (existing == null && window != null) window.Close();
            }
        }

        /// <summary>Verifies collapsed Starter Sections Retain Scope Icons And Read Only Controls.</summary>
        [Test]
        public void CollapsedStarterSectionsRetainScopeIconsAndReadOnlyControls()
        {
            string[] scenes = SceneState(); ulong[] objects = SceneObjects();
            var window = ScriptableObject.CreateInstance<SaveLoadWindow>();
            try
            {
                window.CreateGUI(); var root = window.rootVisualElement;
                Assert.That(root.Q<Label>("release-scope").GetFirstAncestorOfType<ScrollView>(), Is.Null);
                foreach (string name in new[] { "create-profile", "no-code-setup", "package-updates" })
                {
                    var section = root.Q<Foldout>(name); Assert.That(section, Is.Not.Null);
                    section.value = false; Assert.That(section.text, Is.Not.Empty);
                    section.value = true;
                }
                Assert.That(root.Q<Label>("release-scope").text, Does.Contain("Local saving").And.Contain("optional cloud").And.Contain(SaveLoadBrick.PackageVersion));
                Assert.That(root.Q<Button>("open-game-forge-god"), Is.Not.Null);
                Assert.That(root.Q<Button>("open-repository"), Is.Not.Null);
                Assert.That(SceneState(), Is.EqualTo(scenes)); Assert.That(SceneObjects(), Is.EqualTo(objects));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        /// <summary>Verifies independent Embedded Rebuild Suppresses Package Actions Without Changing Standalone.</summary>
        [Test]
        public void IndependentEmbeddedRebuildSuppressesPackageActionsWithoutChangingStandalone()
        {
            var embedded = ScriptableObject.CreateInstance<SaveLoadWindow>();
            var standalone = ScriptableObject.CreateInstance<SaveLoadWindow>();
            try
            {
                embedded.hideFlags = HideFlags.HideAndDontSave; standalone.CreateGUI();
                embedded.CreateGUI(); embedded.CreateGUI();
                Assert.That(embedded.rootVisualElement.Q<Button>("open-game-forge-god"), Is.Null);
                Assert.That(embedded.rootVisualElement.Q<VisualElement>(className: "forge-package-management"), Is.Null);
                Assert.That(embedded.rootVisualElement.Q<Label>("release-scope").text, Does.Contain("Local saving").And.Contain("optional cloud").And.Contain(SaveLoadBrick.PackageVersion));
                Assert.That(standalone.rootVisualElement.Q<Button>("open-game-forge-god"), Is.Not.Null);
                Assert.That(standalone.rootVisualElement.Q<Button>("open-repository"), Is.Not.Null);
            }
            finally { UnityEngine.Object.DestroyImmediate(embedded); UnityEngine.Object.DestroyImmediate(standalone); }
        }

        /// <summary>Verifies a burst of invalidations updates the tab and collapsed profile section once with current findings.</summary>
        [UnityTest]
        public IEnumerator ProfileValidationCoalescesAndUpdatesCollapsedFindings()
        {
            var profile = ScriptableObject.CreateInstance<SaveProfile>();
            var window = ScriptableObject.CreateInstance<SaveLoadWindow>();
            try
            {
                profile.Configure("main", new[] { "state" });
                using (var settings = new SerializedObject(window))
                {
                    settings.FindProperty("_profile").objectReferenceValue = profile;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                window.CreateGUI();
                var selection = window.rootVisualElement.Q<ObjectField>("selected-profile");
                var tab = selection.GetFirstAncestorOfType<Tab>();
                var foldout = selection.GetFirstAncestorOfType<Foldout>();
                foldout.value = false;
                string initialLabel = tab.label;
                Assert.That(initialLabel, Does.Contain("Checked · clear"));
                var validation = (ForgeAuthoringValidation)typeof(SaveLoadWindow)
                    .GetField("_validation", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
                int invalidations = 0;
                validation.Invalidated += () => invalidations++;
                using (var settings = new SerializedObject(profile))
                {
                    settings.FindProperty("_profileId").stringValue = "Invalid ID";
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }

                for (int index = 0; index < 64; index++) validation.Invalidate();
                Assert.That(invalidations, Is.EqualTo(1));
                Assert.That(tab.label, Is.EqualTo(initialLabel));
                double deadline = EditorApplication.timeSinceStartup + 5;
                while (tab.label == initialLabel && EditorApplication.timeSinceStartup < deadline) yield return null;
                Assert.That(tab.label, Does.Contain("Error · 1 finding"));
                Assert.That(foldout.text, Does.Contain("Error · 1 finding"));
                Assert.That(foldout.value, Is.False);

                profile.Configure("main", new[] { "state" });
                validation.Invalidate();
                window.CreateGUI();
                Assert.That(window.rootVisualElement.Q<ObjectField>("selected-profile").GetFirstAncestorOfType<Tab>().label,
                    Does.Contain("Checked · clear"));
                yield return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        /// <summary>Captures scene identity, activation and dirty state before and after a read-only operation.</summary>
        /// <returns>One comparison record for each loaded scene entry.</returns>
        private static string[] SceneState()
        {
            return Enumerable.Range(0, SceneManager.sceneCount).Select(index =>
            {
                Scene scene = SceneManager.GetSceneAt(index);
                return scene.handle + "|" + scene.path + "|" + scene.isLoaded + "|" + scene.isDirty + "|" + (scene == SceneManager.GetActiveScene());
            }).ToArray();
        }
        /// <summary>Confirms source findings carry stable owner/rule identity and creation rejects occupied/outside destinations.</summary>
        [Test] public void SharedSourceRulesAndExplicitCreationPreserveScope()
        {
            var profile = ScriptableObject.CreateInstance<SaveProfile>();
            try
            {
                using (var data = new SerializedObject(profile)) { data.FindProperty("_profileId").stringValue = "Invalid ID"; data.ApplyModifiedPropertiesWithoutUndo(); }
                var result = SaveLoadAuthoringRules.Inspect(profile); Assert.That(result.OwnerPackageId, Is.EqualTo(SaveLoadBrick.PackageId));
                Assert.That(result.Findings.Single().RuleId, Is.EqualTo("saveload_configuration")); Assert.That(result.Findings.Single().OwnerPackageId, Is.EqualTo(SaveLoadBrick.PackageId)); Assert.That(result.Findings.Single().Target.PropertyState, Is.EqualTo("unknown"));
                Assert.That(SaveLoadAuthoring.InspectDestination(new SaveProfileDraft("Assets/SO_SaveLoad_Unsafe.asset")), Is.Not.Null);
                Assert.That(SaveLoadAuthoring.InspectDestination(new SaveProfileDraft("Packages/Unsafe.asset")), Is.Not.Null);
                string fixtureFolder = "Assets/_Project/Tests/SaveLoad_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                Directory.CreateDirectory(fixtureFolder);
                AssetDatabase.Refresh();
                string destination = fixtureFolder + "/SO_SaveLoad_Explicit.asset";
                var operation = new SaveLoadAutomationProvider().Operations().Single(item => item.Id == "create_profile");
                var request = new ForgeOperationRequest(SaveLoadBrick.PackageId, "create_profile", payload: new SaveProfileDraft(destination));
                var inspected = operation.Inspect(request); Assert.That(inspected.Status, Is.EqualTo(FORGE_OPERATION_STATUS.SUCCEEDED), inspected.Detail); Assert.That(AssetDatabase.LoadAssetAtPath<SaveProfile>(destination), Is.Null);
                try
                {
                    var created = operation.Execute(request); Assert.That(created.Status, Is.EqualTo(FORGE_OPERATION_STATUS.SUCCEEDED), created.Detail); Assert.That(created.Verification, Is.EqualTo(FORGE_VERIFICATION.VERIFIED));
                    var asset = AssetDatabase.LoadAssetAtPath<SaveProfile>(destination); Assert.That(asset, Is.Not.Null); string guid = AssetDatabase.AssetPathToGUID(destination);
                    Assert.That(operation.Execute(request).Status, Is.EqualTo(FORGE_OPERATION_STATUS.BLOCKED)); Assert.That(AssetDatabase.AssetPathToGUID(destination), Is.EqualTo(guid));
                }
                finally { AssetDatabase.DeleteAsset(fixtureFolder); }
            }
            finally { UnityEngine.Object.DestroyImmediate(profile); }
        }

        /// <summary>Captures existing scene object IDs without including non-scene editor assets.</summary>
        /// <returns>Sorted entity IDs for scene-scope comparisons.</returns>
        private static ulong[] SceneObjects()
        {
            return Resources.FindObjectsOfTypeAll<GameObject>()
                .Where(item => item.scene.IsValid())
                .Select(item => EntityId.ToULong(item.GetEntityId())).OrderBy(id => id).ToArray();
        }

        /// <summary>Satisfies the package lifecycle dependency without starting God's project integrations.</summary>
        private sealed class TestGod : IBrick
        {
            public string Id => BrickHost.GodId;
            public string DisplayName => "Test God";
            public string Version => "0.45.0";
            public string[] Dependencies => Array.Empty<string>();
            /// <summary>Starts the isolated dependency stub without project integration.</summary>
            public void Start(BrickContext context) { }
            /// <summary>Stops the isolated dependency stub without side effects.</summary>
            public void Stop() { }
        }
    }
}
