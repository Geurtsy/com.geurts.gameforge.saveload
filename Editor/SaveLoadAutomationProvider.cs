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
        /// <summary>Inspects owner profiles, providers and binding sources without reading saves or mutating gameplay.</summary>
        /// <param name="targets">Caller-supplied IEnumerable&lt;Object&gt; input selecting the targets for this operation.</param>
        /// <returns>The IEnumerable&lt;ForgeAuthoringObjectResult&gt; result of the operation described above; absence and failures retain this owner&apos;s documented contract.</returns>
        public override IEnumerable<ForgeAuthoringObjectResult> Inspect(IEnumerable<Object> targets)
        {
            foreach (var item in ForgeAutomationUtility.Targets<SaveProfile>(targets)) yield return SaveLoadAuthoringRules.Inspect(item);
            foreach (var item in ForgeAutomationUtility.Targets<SaveLoadBinding>(targets)) yield return SaveLoadAuthoringRules.Inspect(item);
            foreach (var item in ForgeAutomationUtility.Targets<SavedTransformParticipant>(targets)) yield return SaveLoadAuthoringRules.Inspect(item);
            foreach (var item in ForgeAutomationUtility.Targets<SavedValueParticipant>(targets)) yield return SaveLoadAuthoringRules.Inspect(item);
        }
        /// <summary>Declares exact read-only inspection and guarded profile creation without starting either.</summary>
        /// <returns>Supported operations sharing their implementation with the no-code window.</returns>
        protected override IEnumerable<ForgeOperation> Actions()
        {
            yield return new ForgeOperation("create_profile", "Create one explicit new Save Profile in an existing first-party folder.",
                request =>
                {
                    var draft = request.RequirePayload<SaveProfileDraft>(); string reason = SaveLoadAuthoring.InspectDestination(draft);
                    return new ForgeOperationResult(OwnerPackageId, request.OperationId, reason == null ? FORGE_OPERATION_STATUS.SUCCEEDED : FORGE_OPERATION_STATUS.BLOCKED,
                        reason ?? "Destination currently available; no asset created.", new[] { ForgeTarget.File(draft.AssetPath) }, FORGE_VERIFICATION.NOT_APPLICABLE);
                },
                request =>
                {
                    var draft = request.RequirePayload<SaveProfileDraft>(); string reason = SaveLoadAuthoring.InspectDestination(draft);
                    if (reason != null) return new ForgeOperationResult(OwnerPackageId, request.OperationId, FORGE_OPERATION_STATUS.BLOCKED, reason, new[] { ForgeTarget.File(draft.AssetPath) });
                    try
                    {
                        var profile = SaveLoadAuthoring.CreateProfile(draft);
                        return new ForgeOperationResult(OwnerPackageId, request.OperationId, FORGE_OPERATION_STATUS.SUCCEEDED, "Created and verified the exact new profile.", new[] { ForgeTarget.Capture(profile) }, FORGE_VERIFICATION.VERIFIED);
                    }
                    catch (Exception error)
                    {
                        var actual = AssetDatabase.LoadAssetAtPath<SaveProfile>(draft.AssetPath);
                        return new ForgeOperationResult(OwnerPackageId, request.OperationId, actual ? FORGE_OPERATION_STATUS.PARTIAL : FORGE_OPERATION_STATUS.FAILED,
                            error.Message + " Existing/created content was retained; no rollback is claimed.", actual ? new[] { ForgeTarget.Capture(actual) } : new[] { ForgeTarget.File(draft.AssetPath) });
                    }
                });
        }
    }
}
