// IMPORTANT: Follow the active Geurts technical, code, authoring, appearance, theme and folder techniques.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Geurts.GameForge.God.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Geurts.GameForge.SaveLoad.Editor
{
    /// <summary>One explicitly selected new profile destination, shared by the no-code window and automation.</summary>
    public sealed class SaveProfileDraft
    {
        public string AssetPath { get; }
        /// <summary>Freezes the selected path without acquiring or creating anything.</summary>
        /// <param name="assetPath">New SO asset path in an existing first-party folder.</param>
        public SaveProfileDraft(string assetPath) { AssetPath = assetPath ?? ""; }
    }
    /// <summary>Guarded first-party profile creation; existing assets and missing folders are always preserved.</summary>
    public static class SaveLoadAuthoring
    {
        /// <summary>Inspects the exact new asset destination without changing project content.</summary>
        /// <param name="draft">Explicit first-party asset destination.</param>
        /// <returns>A blocking reason or null; readiness does not imply that an asset was created.</returns>
        public static string InspectDestination(SaveProfileDraft draft)
        {
            if (draft == null || !draft.AssetPath.StartsWith("Assets/_Project/", StringComparison.Ordinal)) return "Choose an existing first-party folder below Assets/_Project.";
            if (!Regex.IsMatch(Path.GetFileName(draft.AssetPath), "^SO_[A-Z][A-Za-z0-9]*_[A-Z][A-Za-z0-9]*(?:_(?:0|[1-9][0-9]*))?\\.asset$", RegexOptions.CultureInvariant))
                return "Use SO_Category_Description.asset with CapitalCamelCase segments and an optional unpadded numeric variant, for example SO_SaveLoad_Main.asset.";
            return ForgeAssetDestination.InspectNew(draft.AssetPath, false);
        }
        /// <summary>Creates exactly one reviewed new profile using the same owner/foundation and path guards as automation.</summary>
        /// <param name="draft">Exact immutable new destination in an existing folder.</param>
        /// <returns>The verified new profile; failures retain any actual created asset for inspection.</returns>
        public static SaveProfile CreateProfile(SaveProfileDraft draft)
        {
            string reason = ForgeEditorOperations.MutationReason(SaveLoadBrick.PackageId) ?? InspectDestination(draft);
            if (reason != null) throw new InvalidOperationException(reason);
            var profile = ScriptableObject.CreateInstance<SaveProfile>();
            try
            {
                reason = ForgeEditorOperations.MutationReason(SaveLoadBrick.PackageId) ?? InspectDestination(draft);
                if (reason != null) throw new InvalidOperationException(reason);
                AssetDatabase.CreateAsset(profile, draft.AssetPath); Undo.RegisterCreatedObjectUndo(profile, "Create Save Profile"); AssetDatabase.SaveAssetIfDirty(profile);
                if (AssetDatabase.LoadAssetAtPath<SaveProfile>(draft.AssetPath) != profile || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(draft.AssetPath))) throw new IOException("The created profile identity could not be verified. Inspect the selected destination; no rollback was attempted.");
                return profile;
            }
            catch { if (!EditorUtility.IsPersistent(profile)) Object.DestroyImmediate(profile); throw; }
        }
    }
    /// <summary>Pure source rules reused by Odin inspectors, the primary window and owner automation.</summary>
    public static class SaveLoadAuthoringRules
    {
        /// <summary>Inspects one explicit profile or component without asserting runtime persistence readiness.</summary>
        /// <param name="target">Exact authored target.</param>
        /// <returns>Checked source findings or an explicit unavailable/unchecked result.</returns>
        public static ForgeAuthoringObjectResult Inspect(Object target)
        {
            if (!target) return new ForgeAuthoringObjectResult("Save and Load", FORGE_AUTHORING_STATE.NOT_CHECKED, detail: "Select a profile or saved-state component. No gameplay or save file was checked.");
            string issue = target is SaveCloudBinding cloud ? cloud.Validate() : target is SaveProfile profile ? profile.Validate() : target is SaveLoadBinding binding ? binding.Validate() : target is SavedTransformParticipant transform ? transform.Validate() : target is SavedValueParticipant value ? value.Validate() : null;
            if (!(target is SaveCloudBinding || target is SaveProfile || target is SaveLoadBinding || target is SavedTransformParticipant || target is SavedValueParticipant))
                return new ForgeAuthoringObjectResult(target.name, FORGE_AUTHORING_STATE.NOT_CHECKED, detail: "This object is outside Save and Load's authoring scope.");
            var identity = ForgeTarget.Capture(target);
            var findings = issue == null ? Array.Empty<ForgeAuthoringFinding>() : new[] { ForgeAuthoringFinding.Detailed("configuration", "Authored inputs", issue,
                ruleId: "saveload_configuration", ownerPackageId: SaveLoadBrick.PackageId, target: identity, remedy: "Correct the reported profile or provider inputs in the themed Inspector. Aggregate property identity remains explicitly unknown.") };
            return new ForgeAuthoringObjectResult(target.name, FORGE_AUTHORING_STATE.CHECKED, findings, "Source configuration only; gameplay and slot files remain unchecked.", identity, SaveLoadBrick.PackageId);
        }
    }
    /// <summary>Applies the shared theme, mutation guards and source diagnostics to Save and Load inspectors.</summary>
    internal abstract class SaveLoadInspector : ForgeThemedEditor
    {
        protected override bool AllowEditing => ForgeEditorOperations.MutationReason(SaveLoadBrick.PackageId) == null;
        protected override string Help => "Purpose: store explicit game-owned state in named local slots.\n\nSetup: enable God and Save and Load, validate local Commandments, create a Save Profile in an existing first-party folder, then assign exactly one provider per profile ID to a Save Load Binding. Use Saved Transform for a local transform and Saved Value for a UnityEvent-driven scalar.\n\nControls: wire the binding's Save, Load, LoadBackup and Cancel methods to gameplay UnityEvents. Set Autosave Seconds only when the game deliberately wants interval saves; zero is off. Failures and cancellation pause autosave until ResumeAutosave or explicit component enablement. Opening this Inspector performs no persistence operation.\n\nExamples: player_transform plus coins can store position and an integer. Slot slot_1 can be restored without changing scenes. Configure all target objects in the game's loaded scene first.\n\nProblems: Last Status/Message reports the actual result. A corrupt/newer file is retained; explicitly load its backup and save recovered state to a new slot. End any existing game session before explicitly restoring a separate Diagnostics session. Save and Load never begins or ends one.\n\nOptional cloud: add Cloud Save Binding, assign this local binding and enable Cloud Enabled deliberately. Use SelectCurrentAccount explicitly, or supply the intended exact account through SelectAccount. Review shows both copies and the account; present Review Summary before wiring a separate UploadReviewed or ImportReviewed choice. Import does not apply gameplay: use ordinary Load afterwards. Cloud failure never deletes local saves. Do not wire upload to OnReviewed automatically. No startup, quit or background sync is inferred.\n\nExtensions: implement ISaveParticipant with pure Capture/PrepareRestore and reversible Apply/Rollback, and register pure forward ISaveMigration instances through the active ISaveLoadService. Migrations do not rewrite files during load. See supported examples and the AI usability guide.";
        /// <summary>Applies the same source rules to every selected object.</summary>
        /// <returns>One validation result for each inspected object.</returns>
        protected override IEnumerable<ForgeAuthoringObjectResult> EvaluateAuthoring() => targets.Select(SaveLoadAuthoringRules.Inspect);
    }
    /// <summary>Uses the shared themed Odin inspector and inline findings for optional complete-slot cloud transfers.</summary>
    [CustomEditor(typeof(SaveCloudBinding)), CanEditMultipleObjects] internal sealed class SaveCloudBindingInspector : SaveLoadInspector { }
    /// <summary>Presents authored slot, size and participant constraints for one or more save profiles.</summary>
    [CustomEditor(typeof(SaveProfile)), CanEditMultipleObjects] internal sealed class SaveProfileInspector : SaveLoadInspector { }
    /// <summary>Shows source findings for the selected bindings' profiles, slots and provider references.</summary>
    [CustomEditor(typeof(SaveLoadBinding)), CanEditMultipleObjects] internal sealed class SaveLoadBindingInspector : SaveLoadInspector { }
    /// <summary>Shows authoring feedback for the selected transform participants and their required references.</summary>
    [CustomEditor(typeof(SavedTransformParticipant)), CanEditMultipleObjects] internal sealed class SavedTransformInspector : SaveLoadInspector { }
    /// <summary>Shows source findings for the selected scalar participants and their authored value kinds.</summary>
    [CustomEditor(typeof(SavedValueParticipant)), CanEditMultipleObjects] internal sealed class SavedValueInspector : SaveLoadInspector { }
}
