// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using Geurts.GameForge.God;
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Scripting;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Publishes local gameplay persistence without touching storage until an explicit operation.</summary>
    [Brick, Preserve]
    public sealed class SaveLoadBrick : IBrick
    {
        /// <summary>The stable Unity Package Manager identity.</summary>
        public const string PackageId = "com.geurts.gameforge.saveload";
        /// <summary>The version shared by the package manifest and God registration.</summary>
        public const string PackageVersion = "0.5.0";
        private SaveLoadService _service;
        private SaveCloudService _cloud;
        /// <summary>The full name displayed in Game Forge God.</summary>
        public const string PackageName = "Geurts Game Forge Save and Load";

        /// <summary>The package identity used by God's lifecycle coordinator.</summary>
        public string Id => PackageId;
        /// <summary>The package's full display name.</summary>
        public string DisplayName => PackageName;
        /// <summary>The installed local-persistence release version.</summary>
        public string Version => PackageVersion;
        /// <summary>God is the sole mandatory Geurts brick; planned peer integrations remain optional.</summary>
        public string[] Dependencies => new[] { BrickHost.GodId };

        /// <summary>Publishes the capability; no scene object, directory, settings file or save is created.</summary>
        /// <param name="context">God-owned capability and optional gameplay-session discovery.</param>
        public void Start(BrickContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (_service != null) throw new InvalidOperationException("Save and Load is already started.");
            var service = new SaveLoadService(Path.Combine(Application.persistentDataPath, "GeurtsGameForge", "SaveLoad"),
                () => context.TryGet<IForgeGameplaySession>(out var session) ? session : null);
            _service = service;
            context.Own(service);
            context.Provide<ISaveLoadService>(service);
            var cloud = new SaveCloudService(service, () => context.TryGet<IForgeAccountCloudStorage>(out var provider) ? provider : null);
            _cloud = cloud;
            context.Own(cloud);
            context.Provide<ISaveCloudService>(cloud);
        }

        /// <summary>Cancels and drains owned file work. Repeated calls and partial startup are safe.</summary>
        public void Stop() { _cloud?.Dispose(); _cloud = null; _service?.Dispose(); _service = null; }
    }
}
