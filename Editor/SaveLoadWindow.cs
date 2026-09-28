// IMPORTANT: This script must comply with GeurtsGameForgeDocumentation/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeDocumentation/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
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
            scroll.Add(header);

            var plan = new VisualElement();
            plan.AddToClassList("forge-card");
            plan.Add(Text("What will be made", "forge-eyebrow"));
            plan.Add(Text("This brick will provide reusable support for saving and loading game data, with clear entry points for games to supply their own data and storage needs. Future work will define explicit save and load operations and useful result reporting, while keeping integrations with other bricks optional.", name: "planned-purpose"));
            scroll.Add(plan);

            var release = new VisualElement();
            release.AddToClassList("forge-card");
            release.Add(Text("Available in this release", "forge-eyebrow"));
            release.Add(Text("This release provides this information menu and a registered package identity for future updates. The planned functionality is not implemented yet.", name: "release-scope"));
            release.Add(Text("God may show the package lifecycle as Running. That means registration is active; it does not mean the planned system is available.", "forge-secondary"));
            scroll.Add(release);

            var updates = new VisualElement();
            updates.AddToClassList("forge-card");
            updates.Add(Text("Install and update", "forge-eyebrow"));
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

        private static Label Text(string value, string className = null, string name = null)
        {
            var label = new Label(value) { name = name };
            label.style.whiteSpace = WhiteSpace.Normal;
            if (className != null) label.AddToClassList(className);
            return label;
        }
    }
}
