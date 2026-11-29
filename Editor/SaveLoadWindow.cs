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
        private bool _validationRefreshQueued;
        /// <summary>Opens the primary menu without creating assets, writing saves or changing scenes.</summary>
        [MenuItem("Tools/Geurts Game Forge/Save and Load"), BrickEditorMenu(SaveLoadBrick.PackageId)]
        public static void Open() => ForgeEditorTheme.OpenWindow<SaveLoadWindow>(new Vector2(420f, 320f), "Save and Load");
        /// <summary>Builds native tabs, shared cached validation and explicit controls using the canonical theme.</summary>
        public void CreateGUI()
        {
            ReleaseViews(); var root = rootVisualElement; root.Clear(); ForgeEditorTheme.ApplyToolkit(root); root.AddToClassList("forge-spacious");
            var header = new VisualElement(); header.AddToClassList("forge-header"); header.Add(Text("Geurts Game Forge", "forge-eyebrow")); header.Add(Text("Save and Load", "forge-title"));
            header.Add(Text("Local saving + optional cloud · " + SaveLoadBrick.PackageVersion + " · explicit gameplay operations", name: "release-scope")); root.Add(header);
            var tabs = new TabView { viewDataKey = "save-load-tabs", name = "save-load-tabs" }; tabs.style.flexGrow = 1; root.Add(tabs);
            var authoring = new Tab("Profiles"); _profileTab = authoring; tabs.Add(authoring); var authorScroll = Scroll(authoring);
            _validation = new ForgeAuthoringValidation(() => new[] { SaveLoadAuthoringRules.Inspect(_profile) });
            _validation.Invalidated += QueueValidationRefresh;
            _section = new ForgeAuthoringSection("Selected profile", null, _validation, true, "save-load-profile"); authorScroll.Add(_section.Root);
            RefreshValidation();
            var selection = new ObjectField("Save Profile") { objectType = typeof(SaveProfile), allowSceneObjects = false, value = _profile, name = "selected-profile" };
            selection.RegisterValueChangedCallback(evt => SelectProfile(evt.newValue as SaveProfile)); _section.Controls.Add(selection);
            _section.Controls.Add(Text("Source inspection checks authored inputs. Inspectors provide Odin configuration and Help. Slots and gameplay are checked only by explicit runtime operations.", "forge-secondary"));
            var create = Section("Create profile — explicit new asset", "create-profile"); authorScroll.Add(create);
            var path = new TextField("New asset path") { value = _assetPath, name = "profile-path" }; path.RegisterValueChangedCallback(evt => _assetPath = evt.newValue); create.Add(path);
            create.Add(Text("Select an existing first-party folder below Assets/_Project. Use SO_Category_Description.asset. Existing assets are preserved; this action creates no folders."));
            var result = Text("No profile creation requested.", name: "authoring-result");
            create.Add(new Button(() =>
            {
                try
                {
                    var profile = SaveLoadAuthoring.CreateProfile(new SaveProfileDraft(_assetPath));
                    selection.SetValueWithoutNotify(profile);
                    Selection.activeObject = profile;
                    SelectProfile(profile);
                    result.text = "Created and verified " + _assetPath + ". Configure it in the Inspector.";
                }
                catch (Exception error) { result.text = error.Message; }
            }) { text = "Create profile", name = "create-profile-button" }); create.Add(result);
            var workflow = new Tab("Gameplay controls"); tabs.Add(workflow); var flow = Scroll(workflow);
            var setup = Section("No-code setup", "no-code-setup"); flow.Add(setup);
            setup.Add(Text("1. Configure a Save Profile with stable participant IDs.\n2. Add Saved Transform and/or Saved Value to existing game objects. Assign exact IDs and references.\n3. Add Save Load Binding with the profile, slot and exact provider components.\n4. Wire Save, Load, LoadBackup and Cancel to gameplay UnityEvents. Check Last Status/Message and result events.\n5. Choose interval autosave deliberately; zero disables it. Failures pause it until ResumeAutosave or explicit enablement."));
            var cloudHelp = Section("Optional Steam Cloud - off by default", "cloud-help"); flow.Add(cloudHelp);
            cloudHelp.Add(Text("Add Cloud Save Binding and assign your existing Save Load Binding. Enable Cloud Enabled deliberately. Wire SelectCurrentAccount to a deliberate account-selection control, or supply SelectAccount from the game's account-selection flow. Wire Review to a control, present Review Summary with both copies and the selected account, then offer separate UploadReviewed / ImportReviewed choices. Never automatically accept a review. Imported slots use normal Load afterwards. No-code and ISaveCloudService share the same guards.\n\nSteam and its cloud setting are optional; unavailable or offline cloud leaves local saving usable. Transfers use the Steam provider's Remote Storage cache; server upload and another-device visibility remain unverified. Keep Auto-Cloud away from the same file scope. See the package's CloudSaving guide."));
            var recovery = Section("Versioning and recovery", "recovery"); flow.Add(recovery);
            recovery.Add(Text("All participants validate before restore. Failed applications attempt rollback; rollback failure returns Partial and needs game-owned recovery. The checksum detects accidental corruption; it is not authentication or encryption. Corrupt/newer files are retained. Backup load is explicit and preserves the primary. Registered game-owned migrations run in memory without resetting files. Configure the game's loaded target scenes before restoring."));
            var help = new Tab("Help and APIs"); tabs.Add(help); var helpScroll = Scroll(help); var localHelp = Section("Help", "local-help"); helpScroll.Add(localHelp);
            localHelp.Add(Text("Storage: Application.persistentDataPath/GeurtsGameForge/SaveLoad/<profile>/<slot>.save; previous successful primary: <slot>.backup. Separate from God module configuration and Settings preferences.\n\nAPIs: resolve ISaveLoadService from BrickHost.Current. SaveAsync, LoadAsync and ListAsync require explicit profiles/providers. Implement ISaveParticipant and reversible ISaveRestoreStep for custom state. Register forward ISaveMigration instances until their owner stops. No arbitrary graph serialization or inferred scene/session transitions.\n\nDiagnostics: optional capture retains cheat provenance. Loads never begin/end sessions. A cheated load into an active session enables sticky cheats under that session's actual policy; Forbidden profiles reject it. Loaded provenance stays conservative until the game explicitly ends the session and calls EndPersistenceSession. Multiplayer profiles require game-owned host/server authority; no networking adapter is installed."));
            if ((hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave)
            {
                var updates = Section("Install and update", "package-updates"); updates.AddToClassList("forge-package-management"); helpScroll.Add(updates);
                updates.Add(new Button(BrickManagerWindow.Open) { text = "Open Game Forge God", name = "open-game-forge-god" });
                updates.Add(new Button(() => Application.OpenURL("https://github.com/Geurtsy/com.geurts.gameforge.saveload")) { text = "Open package documentation", name = "open-repository" });
            }
        }
        /// <summary>Releases authoring callbacks and pending work when the host closes.</summary>
        private void OnDisable() => ReleaseViews();

        /// <summary>Updates findings immediately when the user explicitly selects or creates a profile.</summary>
        /// <param name="profile">The selected profile, or null when the selection is cleared.</param>
        private void SelectProfile(SaveProfile profile)
        {
            _profile = profile;
            _validation.Invalidate();
            RefreshValidation();
        }

        /// <summary>Coalesces background authoring invalidations before reading the active profile again.</summary>
        private void QueueValidationRefresh()
        {
            if (_validationRefreshQueued) return;
            _validationRefreshQueued = true;
            EditorApplication.delayCall += RefreshValidation;
        }

        /// <summary>Refreshes the tab indicator and foldout from the same current validation snapshot.</summary>
        private void RefreshValidation()
        {
            CancelValidationRefresh();
            if (_validation == null) return;
            _profileTab.label = "Profiles · " + _validation.Summary().Text;
            _section?.Refresh();
        }

        /// <summary>Clears a queued callback after an immediate refresh or host teardown.</summary>
        private void CancelValidationRefresh()
        {
            if (!_validationRefreshQueued) return;
            _validationRefreshQueued = false;
            EditorApplication.delayCall -= RefreshValidation;
        }

        /// <summary>Disposes the old view and validation state before rebuilding or closing.</summary>
        private void ReleaseViews()
        {
            CancelValidationRefresh();
            _section?.Dispose();
            _section = null;
            if (_validation != null)
            {
                _validation.Invalidated -= QueueValidationRefresh;
                _validation.Dispose();
                _validation = null;
            }
            _profileTab = null;
        }

        /// <summary>Adds a vertically scrolling content area to the selected tab.</summary>
        /// <param name="parent">The tab that owns the scroll view.</param>
        /// <returns>The scroll view to populate with the tab's controls.</returns>
        private static ScrollView Scroll(VisualElement parent) { var scroll = new ScrollView(ScrollViewMode.Vertical); scroll.style.flexGrow = 1; parent.Add(scroll); return scroll; }

        /// <summary>Creates a themed disclosure group with an informational header icon.</summary>
        /// <param name="title">The visible section title.</param>
        /// <param name="name">The shared control and view-state identifier.</param>
        /// <returns>An expanded foldout ready to receive its content.</returns>
        private static Foldout Section(string title, string name)
        {
            var value = new Foldout { text = title + " — Information", value = true, name = name, viewDataKey = name }; value.AddToClassList("forge-card");
            var toggle = value.Q<Toggle>(); var icon = new Image { image = ForgeAuthoringPresentation.Icon(FORGE_AUTHORING_SEVERITY.INFORMATION) };
            icon.style.width = 20; icon.style.height = 20; icon.style.marginRight = 6; toggle.Add(icon);
            var label = toggle.Q<Label>(); if (label != null) { label.style.whiteSpace = WhiteSpace.Normal; label.style.flexShrink = 1; }
            return value;
        }
        /// <summary>Creates a wrapping label for status, guidance or section text.</summary>
        /// <param name="value">The text to display.</param>
        /// <param name="className">The optional shared theme class.</param>
        /// <param name="name">The optional native element identifier.</param>
        /// <returns>A label unattached to a parent view.</returns>
        private static Label Text(string value, string className = null, string name = null) { var label = new Label(value) { name = name }; label.style.whiteSpace = WhiteSpace.Normal; if (className != null) label.AddToClassList(className); return label; }
    }
}
