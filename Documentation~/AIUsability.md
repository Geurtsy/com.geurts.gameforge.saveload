# Save and Load supported AI usage

Release 0.4.0 implements explicit local gameplay persistence. Read the active Commandments entry/manifest and selected task owners first. Use the current Catalogue for published installation pins and this release's owning source/API declarations for implementation. The supported Unity baseline is 6000.6.3f1 with separately imported licensed Odin Inspector and Quantum Console. No optional Geurts peer is mandatory.

## Exact API and no-code scope

The [package guide](../README.md) defines storage, no-code setup, transactional restore, migration admission, cancellation and provenance contracts. Author normal use through Save Profile, Saved Transform/Saved Value and Save Load Binding. Use provider code only for game-specific data not covered by those authored providers. Never infer arbitrary object graph serialization, cloud storage, scene transitions, a gameplay session or networking readiness.

`SaveProfile.Configure` configures explicit in-memory inputs. Editor persistence requires normal Undo/dirty recording and the guarded owner workflow. `SaveLoadAuthoring.CreateProfile(new SaveProfileDraft(assetPath))` creates exactly one new asset in an existing first-party folder; it does not create folders, overwrite content or bypass local foundation/owner checks. `ForgeOperations` provides the same `create_profile` operation with that exact typed payload. `inspect_sources` inspects only an explicitly supplied selection, or the owning source scan when deliberately omitted.

Runtime operations require Unity's creating main thread and its synchronization context. Await results. `SUCCEEDED` means completed state restoration or a committed write. `CANCELLED`, `BUSY`, `UNAVAILABLE`, `INVALID_REQUEST`, `NOT_FOUND`, `CORRUPT`, `UNSUPPORTED_VERSION`, `PROVIDER_FAILED`, `RESTORE_FAILED`, `PARTIAL`, `IO_FAILED` and `POLICY_DENIED` retain actionable messages. A partial restore needs game-owned recovery; a failed save never implies an automatic reset. A checksum is corruption detection, not a security boundary.

## Concrete gameplay recipe

Create a profile requiring `score`, supply one instance of the example's `ScoreParticipant` and call its explicit save recipe. To restore, await `Service().LoadAsync(profile, slot, new ISaveParticipant[] { state })`. The example is compile-checked source; it never runs merely because it is imported.
<!-- GEURTS-EXAMPLE: Tools~/Examples/GameplayExample.cs -->
```csharp
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using Geurts.GameForge.SaveLoad;

/// <summary>Explicit game-owned scalar example; an authored profile must require the score participant ID.</summary>
public static class GeurtsGameForgeSaveLoadGameplayExample
{
    /// <summary>Resolves the current enabled capability without starting or installing a provider.</summary>
    /// <returns>The active persistence service, or an actionable exception.</returns>
    public static ISaveLoadService Service()
    {
        if (BrickHost.Current == null || !BrickHost.Current.TryGet<ISaveLoadService>(out var service) || !service.Available)
            throw new InvalidOperationException("Enable God and Save and Load first.");
        return service;
    }
    /// <summary>Explicitly saves the supplied game-owned score on Unity's main thread.</summary>
    /// <param name="profile">Authored profile requiring exactly score.</param>
    /// <param name="slot">Exact named slot.</param>
    /// <param name="state">The game's current score provider.</param>
    /// <param name="cancellation">Caller-owned cancellation.</param>
    /// <returns>The actual committed-save result.</returns>
    public static Task<SaveResult> SaveAsync(SaveProfile profile, string slot, ScoreParticipant state, CancellationToken cancellation = default)
        => Service().SaveAsync(profile, slot, new ISaveParticipant[] { state }, new SaveMetadata("Game-owned progress"), cancellation);

    /// <summary>One explicit game-owned provider with reversible restoration and no arbitrary graph serialization.</summary>
    public sealed class ScoreParticipant : ISaveParticipant
    {
        public string Id => "score";
        public int SchemaVersion => 1;
        public int Value { get; set; }
        /// <summary>Captures the game's score in schema 1.</summary>
        /// <returns>Invariant integer text.</returns>
        public string Capture() => Value.ToString(CultureInfo.InvariantCulture);
        /// <summary>Validates data and captures rollback state without changing the score.</summary>
        /// <param name="data">Migrated schema-1 score text.</param>
        /// <returns>A reversible score mutation.</returns>
        public ISaveRestoreStep PrepareRestore(string data)
        {
            if (!int.TryParse(data, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) throw new ArgumentException("Invalid score data.");
            return new ScoreStep(this, Value, value);
        }
        private sealed class ScoreStep : ISaveRestoreStep
        {
            private readonly ScoreParticipant _state;
            private readonly int _before, _after;
            internal ScoreStep(ScoreParticipant state, int before, int after) { _state = state; _before = before; _after = after; }
            /// <summary>Applies the prepared score.</summary>
            public void Apply() { _state.Value = _after; }
            /// <summary>Restores the previously captured score.</summary>
            public void Rollback() { _state.Value = _before; }
        }
    }
}
```

## Read-only owner inspection

<!-- GEURTS-EXAMPLE: Tools~/Examples/AutomationExample.cs -->
```csharp
// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using Geurts.GameForge.God.Editor;
using UnityEngine;

/// <summary>Supported read-only automation example. Call explicitly from Editor code.</summary>
public static class GeurtsGameForgeSaveandLoadAutomationExample
{
    /// <summary>Returns exact owner source findings for one explicit object, without executing mutations.</summary>
    /// <param name="selected">Caller-supplied Object input selecting the selected for this operation.</param>
    /// <returns>The ForgeOperationResult result of the operation described above; absence and failures retain this owner&apos;s documented contract.</returns>
    public static ForgeOperationResult Inspect(Object selected)
    {
        var request = new ForgeOperationRequest("com.geurts.gameforge.saveload", "inspect_sources", new[] { selected });
        return ForgeOperations.Inspect(request);
    }
}
```

<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->
```json
{"packageId":"com.geurts.gameforge.saveload","packageVersion":"0.4.0","dependencies":{"com.geurts.gameforge.god":"0.38.4","com.unity.modules.uielements":"1.0.0","com.unity.modules.jsonserialize":"1.0.0"}}
```
<!-- GEURTS-RELEASE-CONTEXT:END -->
