// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System.Collections.Generic;
using Geurts.GameForge.God.Editor;
using UnityEditor;

namespace Geurts.GameForge.SaveLoad.Editor
{
    /// <summary>Themed Odin cloud controls with inline authored-reference findings and local Help.</summary>
    [CustomEditor(typeof(SaveCloudBinding))]
    internal sealed class SaveCloudInspector : ForgeThemedEditor
    {
        protected override string Help => "Optional Steam cloud keeps ordinary local saves independent. Add this component beside your Save Load Binding and assign that control. Configure the optional Steam brick for a deliberate native session and Remote Storage, with a payload limit at least as large as your save. Do not map the same files with Steam Auto-Cloud.\n\nDuring Play/player use: Enable Steam cloud binds the current account and this exact slot; it uploads nothing. Save locally as usual. Review both copies, read the account, timestamps, checksums and conflict warning, then explicitly keep LOCAL in cloud or CLOUD locally. Import retains the old local primary as backup and never applies gameplay; use the ordinary Load control only after game-owned targets are ready.\n\nDisable cloud leaves local saving and both copies intact. Account/provider/scope changes require fresh enablement and review. Offline, quota, corruption, newer schemas, cancellation and uncertain results remain visible. A Steam cache acknowledgement is not server or another-device verification.\n\nCode: resolve ISaveCloudService from the current God host, CreateSession(profile, slot), explicitly Enable, await ReviewAsync, then pass that exact Review to UploadReviewedAsync or ImportReviewedAsync. Dispose the session with its owner. No game-specific conflict merge or restore policy is inferred.";
        /// <summary>Checks references without opening save files or contacting a provider.</summary>
        protected override IEnumerable<ForgeAuthoringObjectResult> EvaluateAuthoring()
        {
            foreach (var item in targets)
            {
                var binding = (SaveCloudBinding)item; string issue = binding.ConfigurationIssue();
                yield return ForgeAuthoringObjectResult.Checked(binding, issue == null ? new ForgeAuthoringFinding[0] : new[]
                { ForgeAuthoringFinding.Detailed("Cloud scope", "Local save control", issue, ruleId: "saveload_cloud_scope", ownerPackageId: SaveLoadBrick.PackageId, remedy: "Assign the existing local save control and a valid profile/slot.").ForObject(binding, "_saving") });
            }
        }
    }
}
