# Save and Load supported AI usage

Release 0.5.0 implements local gameplay persistence and optional reviewed Steam Cloud slots. Read the active Commandments entry/manifest and selected task owners first. Use the current Catalogue for published installation pins and this release's owning source/API declarations for implementation. The supported Unity baseline is 6000.6.3f1 with separately imported licensed Odin Inspector and Quantum Console. No optional Geurts peer is mandatory.

## Read only for the task

After the current Commandments entry and manifest, select the row matching the task. Follow additional links only when that work needs them. Release evidence and history are optional during game integration.

| Task | Minimum package reading |
|---|---|
| Configure no-code saving | [Read this section](../README.md#no-code-workflow) |
| Add optional cloud saving | [Cloud Saving](CloudSaving.md) |
| Extend game state in code | [Read this section](#concrete-gameplay-recipe) |
| Handle storage and restore failures | [Read this section](../README.md#protected-writes-and-recovery) |
| Validate this owner (maintainers) | [Release gate](../Tools~/Validate-Release.ps1) and [recorded evidence](AIUsabilityValidation.json) |

## Exact API and no-code scope

The [package guide](../README.md) defines storage, no-code setup, transactional restore, migration admission, cancellation and provenance contracts. Author normal use through Save Profile, Saved Transform/Saved Value and Save Load Binding. Use provider code only for game-specific data not covered by those authored providers. Cloud transfer is available only through the separately opted-in Cloud Save Binding / ISaveCloudService; ordinary local calls never contact cloud. Never infer arbitrary object graph serialization, automatic sync, scene transitions, a gameplay session or networking readiness.

`SaveProfile.Configure` configures explicit in-memory inputs. Editor persistence requires normal Undo/dirty recording and the guarded owner workflow. `SaveLoadAuthoring.CreateProfile(new SaveProfileDraft(assetPath))` creates exactly one new asset in an existing first-party folder; it does not create folders, overwrite content or bypass local foundation/owner checks. `ForgeOperations` provides the same `create_profile` operation with that exact typed payload. `inspect_sources` inspects only an explicitly supplied selection, or the owning source scan when deliberately omitted.

Runtime operations require Unity's creating main thread and its synchronization context. Await results. `SUCCEEDED` means completed state restoration or a committed write. `CANCELLED`, `BUSY`, `UNAVAILABLE`, `INVALID_REQUEST`, `NOT_FOUND`, `CORRUPT`, `UNSUPPORTED_VERSION`, `PROVIDER_FAILED`, `RESTORE_FAILED`, `PARTIAL`, `IO_FAILED` and `POLICY_DENIED` retain actionable messages. A partial restore needs game-owned recovery; a failed save never implies an automatic reset. A checksum is corruption detection, not a security boundary.

## Concrete gameplay recipe

Create a profile requiring `score`, supply one instance of the example's `ScoreParticipant` and call its explicit save recipe. To restore, await `Service().LoadAsync(profile, slot, new ISaveParticipant[] { state })`. The [paired test](../Tools~/Examples/GameIntegrationRecipeTests.cs) uses the [reproducible setup](#reproduce-the-recipe-test). The source never runs merely because it is imported. The paired test exercises its explicit-service overloads with real isolated storage, including failure preservation and cleanup; the normal overload resolves the running bootstrap service.
<!-- GEURTS-EXAMPLE: Tools~/Examples/GameplayExample.cs -->
```csharp
// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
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
        => SaveAsync(Service(), profile, slot, state, cancellation);

        /// <summary>Saves using the caller-supplied ready service; does not start or install a provider.</summary>
        /// <param name="service">Existing game-owned service, or a real isolated service for tests.</param>
        /// <param name="profile">Profile requiring score.</param>
        /// <param name="slot">Exact named slot.</param>
        /// <param name="state">Game-owned score participant.</param>
        /// <param name="cancellation">Caller-owned cancellation.</param>
        /// <returns>The actual committed-save result.</returns>
        public static Task<SaveResult> SaveAsync(ISaveLoadService service, SaveProfile profile, string slot, ScoreParticipant state, CancellationToken cancellation = default)
            => service.SaveAsync(profile, slot, new ISaveParticipant[] { state }, new SaveMetadata("Game-owned progress"), cancellation);

        /// <summary>Restores score through the supplied service and returns its actual result.</summary>
        /// <param name="service">Existing game-owned service, supplied on Unity's main thread.</param>
        /// <param name="profile">Profile requiring score.</param>
        /// <param name="slot">Exact named slot.</param>
        /// <param name="state">Score participant to restore.</param>
        /// <returns>The completed restore or failure result.</returns>
        public static Task<SaveResult> LoadAsync(ISaveLoadService service, SaveProfile profile, string slot, ScoreParticipant state)
            => service.LoadAsync(profile, slot, new ISaveParticipant[] { state });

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
        /// <summary>Retains the prior score so a failed transaction can reverse its owned mutation.</summary>
        private sealed class ScoreStep : ISaveRestoreStep
        {
            private readonly ScoreParticipant _state;
            private readonly int _before, _after;
            /// <summary>Captures the exact before/after values without changing game state.</summary>
            /// <param name="state">Participant owned by the game.</param>
            /// <param name="before">Rollback value.</param>
            /// <param name="after">Validated restored value.</param>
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

## Reproduce the recipe test

Complete the [account-free Steamworks.NET prerequisite](https://github.com/Geurtsy/GeurtsGameForge_Commandments/blob/main/GeurtsTechniques/GeurtsSteamIntegrationTechnique.md#package-prerequisite-and-installation) as part of fixture project setup; native Steam remains off.

Use a new disposable Unity 6000.6.3f1 project at a short root, for example `Z:/CodexData/Work/gft` on CYBORGCORE. Keep the live game closed to these commands. Install God and this package from their exact current catalogue Git pins, import licensed Odin Inspector and Quantum Console separately, and use Unity Test Framework 1.8.0. Include `com.geurts.gameforge.saveload` in the disposable manifest's `testables` array so its `Geurts.GameForge.SaveLoad.Editor.Tests` assembly participates. No optional peer brick is required for this recipe.

Close that disposable Editor, then run the published import helper from this package's `Tools~/Examples/` directory:

```powershell
& ./Prepare-RecipeFixture.ps1 -ProjectRoot 'Z:/CodexData/Work/gft' -ConfirmDisposableProject
```

The helper imports the exact example/test sources beneath `Assets/_Project/Scripts/Testing/EditMode/SaveLoadRecipe/`, adds `Recipe.asmref` targeting `Geurts.GameForge.SaveLoad.Editor.Tests`, and creates the exact `integration_recipes_fixture.txt` marker. It creates missing parents only, refuses differing existing files and linked/overlong paths, and installs no packages. Use a fresh fixture if import conflicts; never overwrite game code. Marker text is `Geurts disposable integration recipes v1` followed by a newline.

Then invoke the installed Editor with these arguments (substitute its actual `Unity.exe` path):

```text
-batchmode -nographics -disable-audio -projectPath Z:/CodexData/Work/gft -runTests -testPlatform EditMode -testFilter Geurts.GameForge.Examples.Tests.SaveLoadIntegrationRecipeTests.ScoreRoundTripFailureAndCleanup -testResults Z:/CodexData/Work/gft/recipe-results.xml -logFile Z:/CodexData/Work/gft/recipe.log
```

Do not add `-quit` to the asynchronous test run. Require completed process exit code 0, an actual passed/non-skipped named case in the XML, and no first-party compiler errors or obsolete warnings. These are workflow checks, not rendered UI, physical-device or native-service acceptance. The imported sources remain test-only; never copy them into shipped game assemblies.

The Save and Load test creates a unique temporary storage directory, uses an in-memory profile requiring `score`, disposes the service and deletes only that unique directory. No player saves, scenes or module settings are used.

<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->
```json
{
  "packageId": "com.geurts.gameforge.saveload",
  "packageVersion": "0.5.0",
  "dependencies": {
    "com.geurts.gameforge.god": "0.43.0",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0"
  }
}
```
<!-- GEURTS-RELEASE-CONTEXT:END -->
