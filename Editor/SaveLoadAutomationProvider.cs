// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Collections.Generic;
using System.Linq;
using Geurts.GameForge.God;
using Geurts.GameForge.God.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
namespace Geurts.GameForge.SaveLoad.Editor
{
    /// <summary>Installed owner automation over existing source rules and explicit authoring services.</summary>
    public sealed class SaveLoadAutomationProvider : ForgeAutomationProvider
    {
        public override string OwnerPackageId => SaveLoadBrick.PackageId;
        /// <summary>Reports the actual starter limit; no gameplay storage or persistence API is implied.</summary>
        /// <param name="targets">Caller-supplied IEnumerable&lt;Object&gt; input selecting the targets for this operation.</param>
        /// <returns>The IEnumerable&lt;ForgeAuthoringObjectResult&gt; result of the operation described above; absence and failures retain this owner&apos;s documented contract.</returns>
        public override IEnumerable<ForgeAuthoringObjectResult> Inspect(IEnumerable<Object> targets)
        {
            yield return new ForgeAuthoringObjectResult("Save and Load starter", FORGE_AUTHORING_STATE.NOT_CHECKED, detail: "Informational starter only. Gameplay save/load, slots and migrations are planned and unavailable.");
        }
    }
}
