// IMPORTANT: This script must comply with GeurtsGameForgeDocumentation/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeDocumentation/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using Geurts.GameForge.God;
using UnityEngine.Scripting;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Registers the informational starter package without creating gameplay services or changing project content.</summary>
    [Brick, Preserve]
    public sealed class SaveLoadBrick : IBrick
    {
        /// <summary>The stable Unity Package Manager identity.</summary>
        public const string PackageId = "com.geurts.gameforge.saveload";
        /// <summary>The version shared by the package manifest and God registration.</summary>
        public const string PackageVersion = "0.1.0";
        /// <summary>The full name displayed in Game Forge God.</summary>
        public const string PackageName = "Geurts Game Forge Save and Load";

        /// <summary>The package identity used by God's lifecycle coordinator.</summary>
        public string Id => PackageId;
        /// <summary>The package's full display name.</summary>
        public string DisplayName => PackageName;
        /// <summary>The installed starter release version.</summary>
        public string Version => PackageVersion;
        /// <summary>God is the sole mandatory Geurts brick; planned peer integrations remain optional.</summary>
        public string[] Dependencies => new[] { BrickHost.GodId };

        /// <summary>Participates in God's lifecycle without starting the planned functionality or acquiring resources.</summary>
        /// <param name="context">The God-owned lifecycle context; this informational release does not retain or use it.</param>
        public void Start(BrickContext context) { }

        /// <summary>Completes shutdown safely, including repeated calls and shutdown before startup; no resources are owned.</summary>
        public void Stop() { }
    }
}
