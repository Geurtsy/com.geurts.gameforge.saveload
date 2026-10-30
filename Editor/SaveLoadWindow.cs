// IMPORTANT: Follow the active Geurts technical, authoring, appearance, theme and folder techniques.
using System;
using Geurts.GameForge.God.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Geurts.GameForge.SaveLoad.Editor
{
    /// <summary>Read-only opening, guarded profile creation and no-code/API workflow guidance.</summary>
    public sealed class SaveLoadWindow : EditorWindow
    {
        [SerializeField, Tooltip("Profile explicitly selected for source inspection; opening never loads gameplay.")]
        private SaveProfile _profile;
        [SerializeField, Tooltip("Exact new asset path in an existing first-party folder; creation is explicit.")]
        private string _assetPath = "Assets/_Project/Data/SO_SaveLoad_Main.asset";
        private ForgeAuthoringValidation _validation;
        private ForgeAuthoringSection _section;
        private Tab _profileTab;
        private SaveCloudBinding _cloudBinding;
        private IVisualElementScheduledItem _cloudRefresh;
        /// <summary>Opens the primary menu without creating assets, writing saves or changing scenes.</summary>
        [MenuItem("Tools/Geurts Game Forge/Save and Load"), BrickEditorMenu(SaveLoadBrick.PackageId)]
        public static void Open() => ForgeEditorTheme.OpenWindow<SaveLoadWindow>(new Vector2(420f, 320f), "Save and Load");
        /// <summary>Builds native tabs, shared cached validation and explicit controls using the canonical theme.</summary>
        public void CreateGUI()
        {
            ReleaseViews(); var root = rootVisualElement; root.Clear(); ForgeEditorTheme.ApplyToolkit(root); root.AddToClassList("forge-spacious");
            var header = new VisualElement(); header.AddToClassList("forge-header"); header.Add(Text("Geurts Game Forge", "forge-eyebrow")); header.Add(Text("Save and Load", "forge-title"));
            header.Add(Text("Local persistence Â· " + SaveLoadBrick.PackageVersion + " Â· explicit gameplay operations", name: "release-scope")); root.Add(header);
            var tabs = new TabView { viewDataKey = "save-load-tabs", name = "save-load-tabs" }; tabs.style.flexGrow = 1; root.Add(tabs);
            var authoring = new Tab("Profiles"); _profileTab = authoring; tabs.Add(authoring); var authorScroll = Scroll(authoring);
            _validation = new ForgeAuthoringValidation(() => new[] { SaveLoadAuthoringRules.Inspect(_profile) });
            _validation.Invalidated += RefreshTab; RefreshTab();
            _section = new ForgeAuthoringSection("Selected profile", null, _validation, true, "save-load-profile"); authorScroll.Add(_section.Root);
            var selection = new ObjectField("Save Profile") { objectType = typeof(SaveProfile), allowSceneObjects = false, value = _profile, name = "selected-profile" };
            selection.RegisterValueChangedCallback(evt => { _profile = evt.newValue as SaveProfile; _validation.Invalidate(); _section.Refresh(); }); _section.Controls.Add(selection);
            _section.Controls.Add(Text("Source inspection checks authored inputs. Inspectors provide Odin configuration and Help. Slots and gameplay are checked only by explicit runtime operations.", "forge-secondary"));
            var create = Section("Create profile â€” explicit new asset", "create-profile"); authorScroll.Add(create);
            var path = new TextField("New asset path") { value = _assetPath, name = "profile-path" }; path.RegisterValueChangedCallback(evt => _assetPath = evt.newValue); create.Add(path);
            create.Add(Text("Select an existing first-party folder below Assets/_Project. Use SO_Category_Description.asset. Existing assets are preserved; this action creates no folders."));
            var result = Text("No profile creation requested.", name: "authoring-result");
            create.Add(new Button(() =>
            {
                try { var value = SaveLoadAuthoring.CreateProfile(new SaveProfileDraft(_assetPath)); _profile = value; selection.SetValueWithoutNotify(value); Selection.activeObject = value; _validation.Invalidate(); _section.Refresh(); result.text = "Created and verified " + _assetPath + ". Configure it in the Inspector."; }
                catch (Exception error) { result.text = error.Message; }
            }) { text = "Create profile", name = "create-profile-button" }); create.Add(result);
            var workflow = new Tab("Gameplay controls"); tabs.Add(workflow); var flow = Scroll(workflow);
            var setup = Section("No-code setup", "no-code-setup"); flow.Add(setup);
            setup.Add(Text("1. Configure a Save Profile with stable participant IDs.\n2. Add Saved Transform and/or Saved Value to existing game objects. Assign exact IDs and references.\n3. Add Save Load Binding with the profile, slot and exact provider components.\n4. Wire Save, Load, LoadBackup and Cancel to gameplay UnityEvents. Check Last Status/Message and result events.\n5. Choose interval autosave deliberately; zero disables it. Failures pause it until ResumeAutosave or explicit enablement."));
            var recovery = Section("Versioning and recovery", "recovery"); flow.Add(recovery);
            recovery.Add(Text("All participants validate before restore. Failed applications attempt rollback; rollback failure returns Partial and needs game-owned recovery. The checksum detects accidental corruption; it is not authentication or encryption. Corrupt/newer files are retained. Backup load is explicit and preserves the primary. Registered game-owned migrations run in memory without resetting files. Configure the game's loaded target scenes before restoring."));
            var cloudTab = new Tab("Optional Steam cloud"); tabs.Add(cloudTab); var cloudScroll = Scroll(cloudTab);
            var cloud = Section("Cloud controls for one local slot", "steam_cloud_controls"); cloudScroll.Add(cloud);
            cloud.Add(Text("Add Optional Steam Cloud to an existing game object and assign its Save Load Binding in the Inspector. Select that component here. Controls run during Play only. Enabling uploads nothing; ordinary local saves remain independent. Avoid overlapping Steam Auto-Cloud for this scope."));
            var cloudSelection = new ObjectField("Optional Steam Cloud") { objectType = typeof(SaveCloudBinding), allowSceneObjects = true, value = _cloudBinding, name = "steam_cloud_binding" };
            cloudSelection.RegisterValueChangedCallback(change => _cloudBinding = change.newValue as SaveCloudBinding); cloud.Add(cloudSelection);
            var cloudStatus = Text("Select a cloud control to inspect its current status.", name: "steam_cloud_status"); cloud.Add(cloudStatus);
            var cloudReview = Text("No reviewed copies.", name: "steam_cloud_review"); cloud.Add(cloudReview);
            var cloudActions = new VisualElement(); cloud.Add(cloudActions);
            cloudActions.Add(new Button(() => { if (_cloudBinding) _cloudBinding.EnableSteamCloud(); }) { text = "Enable Steam cloud for this slot", name = "enable_steam_cloud" });
            cloudActions.SetEnabled(false);
            cloudActions.Add(new Button(() => { if (_cloudBinding) _cloudBinding.DisableCloud(); }) { text = "Disable Steam cloud", name = "disable_steam_cloud" });
            cloudActions.Add(new Button(() => { if (_cloudBinding) _cloudBinding.ReviewCopies(); }) { text = "Review local and cloud copies", name = "review_steam_cloud" });
            cloudActions.Add(new Button(() => { if (!_cloudBinding) return; if (EditorUtility.DisplayDialog("Keep local copy in Steam cloud?", _cloudBinding.ReviewSummary + "\n\nThis explicitly replaces the reviewed cloud copy. Server synchronization remains unverified.", "Keep local copy", "Cancel")) _cloudBinding.UploadReviewedLocal(); }) { text = "Keep reviewed LOCAL copy in cloudâ€¦", name = "upload_reviewed_local" });
            cloudActions.Add(new Button(() => { if (!_cloudBinding) return; if (EditorUtility.DisplayDialog("Keep cloud copy locally?", _cloudBinding.ReviewSummary + "\n\nThis explicitly replaces the reviewed local primary and retains it as backup. Gameplay is not restored.", "Import cloud copy", "Cancel")) _cloudBinding.ImportReviewedCloud(); }) { text = "Keep reviewed CLOUD copy locallyâ€¦", name = "import_reviewed_cloud" });
            _cloudRefresh = cloud.schedule.Execute(() =>
            {
                bool usable = EditorApplication.isPlaying && _cloudBinding && _cloudBinding.isActiveAndEnabled;
                cloudActions.SetEnabled(usable);
                cloudStatus.text = !usable ? "Unavailable: select an active Optional Steam Cloud component during Play. Local saving is independent." : _cloudBinding.LastMessage;
                cloudReview.text = _cloudBinding ? _cloudBinding.ReviewSummary : "No reviewed copies.";
            }).Every(250);
            var help = new Tab("Help and APIs"); tabs.Add(help); var helpScroll = Scroll(help); var localHelp = Section("Help", "local-help"); helpScroll.Add(localHelp);
            localHelp.Add(Text("Storage: Application.persistentDataPath/GeurtsGameForge/SaveLoad/<profile>/<slot>.save; previous successful primary: <slot>.backup. Separate from God module configuration and Settings preferences.\n\nAPIs: resolve ISaveLoadService from BrickHost.Current. SaveAsync, LoadAsync and ListAsync require explicit profiles/providers. Implement ISaveParticipant and reversible ISaveRestoreStep for custom state. Register forward ISaveMigration instances until their owner stops. No arbitrary graph serialization or inferred scene/session transitions.\n\nDiagnostics: optional capture retains cheat provenance. Loads never begin/end sessions. A cheated load into an active session enables sticky cheats under that session's actual policy; Forbidden profiles reject it. Loaded provenance stays conservative until the game explicitly ends the session and calls EndPersistenceSession. Multiplayer profiles require game-owned host/server authority; no networking adapter is installed."));
            if ((hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave)
            {
                var updates = Section("Install and update", "package-updates"); updates.AddToClassList("forge-package-management"); helpScroll.Add(updates);
                updates.Add(new Button(BrickManagerWindow.Open) { text = "Open Game Forge God", name = "open-game-forge-god" });
                updates.Add(new Button(() => Application.OpenURL("https://github.com/Geurtsy/com.geurts.gameforge.saveload")) { text = "Open package documentation", name = "open-repository" });
            }
        }
        private void OnDisable() => ReleaseViews();
        private void RefreshTab() { if (_profileTab != null && _validation != null) _profileTab.label = "Profiles Â· " + _validation.Summary().Text; }
        private void ReleaseViews() { _cloudRefresh?.Pause(); _cloudRefresh = null; _section?.Dispose(); _section = null; if (_validation != null) _validation.Invalidated -= RefreshTab; _validation?.Dispose(); _validation = null; _profileTab = null; }
        private static ScrollView Scroll(VisualElement parent) { var scroll = new ScrollView(ScrollViewMode.Vertical); scroll.style.flexGrow = 1; parent.Add(scroll); return scroll; }
        private static Foldout Section(string title, string name)
        {
            var value = new Foldout { text = title + " â€” Information", value = true, name = name, viewDataKey = name }; value.AddToClassList("forge-card");
            var toggle = value.Q<Toggle>(); var icon = new Image { image = ForgeAuthoringPresentation.Icon(FORGE_AUTHORING_SEVERITY.INFORMATION) };
            icon.style.width = 20; icon.style.height = 20; icon.style.marginRight = 6; toggle.Add(icon);
            var label = toggle.Q<Label>(); if (label != null) { label.style.whiteSpace = WhiteSpace.Normal; label.style.flexShrink = 1; }
            return value;
        }
        private static Label Text(string value, string className = null, string name = null) { var label = new Label(value) { name = name }; label.style.whiteSpace = WhiteSpace.Normal; if (className != null) label.AddToClassList(className); return label; }
    }
}
