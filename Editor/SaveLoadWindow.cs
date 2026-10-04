// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using Geurts.GameForge.God.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Geurts.GameForge.SaveLoad.Editor
{
    /// <summary>Shows the package's planned purpose and routes explicit package management to Game Forge God.</summary>
    public sealed class SaveLoadWindow : EditorWindow
    {
        private const string RepositoryUrl = "https://github.com/Geurtsy/com.geurts.gameforge.saveload";

        /// <summary>Opens the read-only primary menu; opening it never installs packages or modifies scenes or settings.</summary>
        [MenuItem("Tools/Geurts Game Forge/Save and Load")]
        [BrickEditorMenu(SaveLoadBrick.PackageId)]
        public static void Open()
        {
            ForgeEditorTheme.OpenWindow<SaveLoadWindow>(new Vector2(360f, 300f), "Save and Load");
        }

        /// <summary>Builds the information page using God's shared theme and a scrollable layout.</summary>
        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            ForgeEditorTheme.ApplyToolkit(root);

            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "starter-content" };
            scroll.style.flexGrow = 1;
            root.Add(scroll);

            var header = new VisualElement();
            header.AddToClassList("forge-header");
            header.Add(Text("Geurts Game Forge", "forge-eyebrow"));
            header.Add(Text("Save and Load", "forge-title"));
            header.Add(Text("Starter package · " + SaveLoadBrick.PackageVersion, name: "starter-status"));
            root.Insert(0, header);

            var plan = Section("What will be made", "starter-purpose", true);
            plan.Add(Text("This brick will provide reusable support for saving and loading game data, with clear entry points for games to supply their own data and storage needs. Future work will define explicit save and load operations and useful result reporting, while keeping integrations with other bricks optional.", name: "planned-purpose"));
            scroll.Add(plan);

            var release = Section("Available in this release", "starter-release", true);
            release.Add(Text("This release provides this information menu and a registered package identity for future updates. The planned functionality is not implemented yet.", name: "release-scope"));
            release.Add(Text("God may show the package lifecycle as Running. That means registration is active; it does not mean the planned system is available.", "forge-secondary"));
            scroll.Add(release);

            // God's independent hidden owner must not recreate package actions on a late rebuild.
            if ((hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave) return;

            var updates = Section("Install and update", "starter-updates", false);
            updates.AddToClassList("forge-package-management");
            updates.Add(Text("Open Game Forge God, refresh the catalogue, then check this brick for updates. Installation and updates use God's existing explicit package actions."));
            var manager = new Button(BrickManagerWindow.Open)
            {
                name = "open-game-forge-god",
                text = "Open Game Forge God",
                tooltip = "Open package management to check for updates."
            };
            manager.AddToClassList("forge-primary");
            updates.Add(manager);
            updates.Add(new Button(() => Application.OpenURL(RepositoryUrl))
            {
                name = "open-repository",
                text = "Open repository",
                tooltip = RepositoryUrl
            });
            updates.Add(Text(SaveLoadBrick.PackageId, "forge-secondary"));
            scroll.Add(updates);
        }

        // There are no authoring values or save/load operations to validate in this starter.
        // Static scope information stays visible in each native collapsed header with its icon.
        private static Foldout Section(string title, string name, bool expanded)
        {
            var section = new Foldout { text = title + " · Information", name = name,
                value = expanded, viewDataKey = SaveLoadBrick.PackageId + "." + name };
            section.AddToClassList("forge-card");
            var toggle = section.Q<Toggle>();
            var icon = new Image { image = ForgeAuthoringPresentation.Icon(FORGE_AUTHORING_SEVERITY.INFORMATION) };
            icon.style.width = 20; icon.style.height = 20; icon.style.marginRight = 6; toggle.Add(icon);
            var label = toggle.Q<Label>(); if (label != null) { label.style.whiteSpace = WhiteSpace.Normal; label.style.flexShrink = 1; }
            return section;
        }

        private static Label Text(string value, string className = null, string name = null)
        {
            var label = new Label(value) { name = name };
            label.style.whiteSpace = WhiteSpace.Normal;
            if (className != null) label.AddToClassList(className);
            return label;
        }
    }
}
