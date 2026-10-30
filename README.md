# Geurts Game Forge Save and Load

> Candidate 0.5.0: publication and installation are blocked pending current source acceptance. See [the current validation record](Documentation~/AIUsabilityValidation.json). Earlier release results retained in this guide do not certify the candidate.

## Optional Steam cloud — explicit slot controls

This 0.5.0 candidate adds an optional cloud service through God's neutral `IForgeAccountCloudStorage`. Steam is not a mandatory dependency. Local Save, Load, backup and autosave remain independent of cloud enablement or failures. A candidate is not an installable release; use the authoritative catalogue after publication.

1. Configure ordinary local saving first: a Save Profile, explicit participant IDs, a slot and a Save Load Binding. Verify its normal Save and Load controls.
2. With the optional Steam provider installed, deliberately configure its native session and Remote Storage switch. Configure the real game's Steamworks cloud quotas separately. Never overlap Auto-Cloud with these Remote Storage files.
3. Add **Geurts Game Forge → Save and Load → Optional Steam Cloud** to an existing object. Assign the typed Save Load Binding reference. The companion starts disabled; no transfer occurs on construction, scene load or enablement.
4. In Play, use the component's controls or **Tools → Geurts Game Forge → Save and Load → Optional Steam cloud**. **Enable** binds the current provider/account and the exact profile/slot. **Review copies** reads the selected local envelope and cloud cache file, displaying times, byte counts and checksums.
5. Choose **Keep reviewed LOCAL copy in cloud** or **Keep reviewed CLOUD copy locally** explicitly. Neither decision follows automatically from timestamp or apparent progress. A stale review, changed account/provider, corrupt/unsupported envelope, quota failure or conflicting content preserves the available copies and reports the actual outcome.
6. A successful import retains the previous local primary as backup and leaves live gameplay alone. Configure game-owned targets and use ordinary **Load** when appropriate. Disabling the companion cancels work before dispatch/commit where possible; it cannot undo a native write already dispatched.

Custom code borrows `ISaveCloudService` from the current God host, calls `CreateSession(profile, slot)`, then explicitly calls `Enable`, `ReviewAsync` and either `UploadReviewedAsync(review)` or `ImportReviewedAsync(review)`. Dispose the caller-owned session with its control. All control calls require their creating Unity main thread. The same validation and storage path serve the Inspector, window, UnityEvents and API.

Every comparison freezes validated bytes, account, remote revision and the profile configuration. Upload rechecks local bytes and passes the original remote revision; null revision remains create-only. Import re-reads cloud and checks the current local checksum immediately before the normal atomic writer commits. A cooperative profile lock and content checks reduce local races; Steam does not provide a distributed atomic compare-and-swap across devices. The game must still test real concurrent-device conflicts.

Reviews also show participant schema versions. Keeping local data cannot overwrite a newer cloud participant schema or a different participant set, matching the ordinary local writer's no-downgrade rule. A future game-data schema is never silently converted or restored; use a compatible game version or a separately chosen slot.

Cloud names are `slot_` plus the first 40 hexadecimal characters of SHA-256 over the exact profile ID, newline and slot ID; the provider also applies its configured namespace. This does not move local files into account folders, select a different local slot on account switch, discover settings files or upload anything on opt-in. A different account requires new explicit consent and another comparison. File checksums detect corruption; they do not authenticate untrusted data.

Outcomes retain local persistence errors and provider `MayHaveCommitted` evidence. `LOCAL_CHANGE` means Steam's local cache accepted a write, not server delivery. Unknown writes consume the review and are not retried automatically. No account, quota, offline, another-device or server acceptance is claimed by controlled-provider tests. No game-specific merge, scene restore or automatic newest-copy policy is supplied.

Release 0.5.0 provides a reusable local gameplay persistence foundation for Unity 6000.6.3f1. God is its sole mandatory Geurts brick. Import licensed Odin Inspector and Quantum Console separately through their supported distribution. Use the active Commandments Catalogue for published immutable installation sources; adopt consumer updates manually through God.

Named slots live below `Application.persistentDataPath/GeurtsGameForge/SaveLoad/<profile>/`. Gameplay data is separate from God's module configuration and Settings preferences. Opening the Editor window or starting the brick creates no save, folder or scene object.

## No-code workflow

1. Enable God and Save and Load and validate compatible local Commandments.
2. Open **Tools > Geurts Game Forge > Save and Load**. Select an existing first-party folder below `Assets/_Project` and explicitly create `SO_SaveLoad_Main.asset`. Creation preserves existing assets and creates no folders.
3. Configure the profile's stable ID, exact required participant IDs, size/slot limits and game-owned cheat policy in its Odin Inspector.
4. Add **Saved Transform** to existing game objects and assign their exact target transforms. Add **Saved Value** for integer, finite number, boolean or bounded text state; standard UnityEvent setters update these values.
5. Add **Save Load Binding**, assign the profile, named slot and exactly one component per required participant ID. Wire `Save`, `Load`, `LoadBackup`, `Cancel` and result events to the game's controls. `LastStatus`, `LastMessage` and `LastResult` retain actual outcomes independently of logging.
6. Choose interval autosave deliberately. Zero disables it. Failures and cancellation pause it until `ResumeAutosave` or explicit component enablement. No startup, scene-transition or quit save is inferred.

Use the game's existing scene flow to establish all restore targets before loading. Local positions/rotations/scales are relative to the assigned transform's unchanged parent. Scalar loads require the same authored kind. Save and Load does not load scenes, own arbitrary gameplay objects or implement networking.

## Protected writes and recovery

A complete bounded typed envelope contains its format version, profile/slot identity, UTC save time, game-owned progress, cheat provenance and versioned provider data. A SHA-256 checksum detects accidental corruption; it supplies no encryption or authentication.

The service writes a unique regular staging file, flushes it, verifies it, then atomically replaces the primary through Windows `File.Replace`. The previous valid primary becomes `<slot>.backup`. New slots use an atomic same-directory move. Unsupported atomic replacement fails visibly; no delete/move fallback is attempted. A profile lock prevents competing cooperative writers. Uncommitted failures/cancellation retain the prior files; an already committed write is a successful save.

Corrupt, oversized and newer files are reported and retained. Nothing resets or upgrades them automatically. Inspect slots through `ListAsync`. Use `LoadBackup`/`SAVE_SOURCE.BACKUP` explicitly to recover prior state, then save to a new slot if the primary is corrupt. Backup reads never replace the primary. Interrupted-process staging files are retained for manual inspection; normal operation removes only its own created staging file. Named-slot limits count primary saves; the package offers no implicit save deletion.

## Versioned providers and restore

Every profile operation supplies its exact required provider set. IDs remain lowercase snake_case (maximum 48 characters, excluding Windows device names); no normalization or collision renaming occurs. Provider schema versions are positive integers. Capture, migrations, preparation and gameplay mutation run on Unity's main thread; bounded file work runs on an owned worker. Calls are serialized: a concurrent request returns `BUSY` and is not queued.

Implement `ISaveParticipant` for custom game state. `Capture` and `PrepareRestore` must be pure with respect to gameplay; preparation validates current-schema data and returns `ISaveRestoreStep`. Each step captures prior state, applies prepared state and can roll back even if its apply failed partway through. Every participant prepares before any apply. Failed application rolls back attempted steps in reverse order. A rollback failure returns `PARTIAL`, names the failure and requires game-owned recovery. Provider callbacks must stay short and must not invoke recursive persistence, change scenes or begin implicit sessions.

Register pure forward `ISaveMigration` implementations through the active service and dispose their owner tokens on shutdown. Each source version has one explicit forward edge. Missing migrations, a newer schema or a changed required provider set stop restoration before gameplay changes. Migrations run in memory; files are rewritten only by a later explicit save. Adding/removing providers requires an explicitly compatible game-owned profile/transition, rather than silently inventing missing state.

## Gameplay-session provenance

The optional God `IForgeGameplaySession` contract supplies capture flags. Known current, game-supplied and loaded cheat flags are combined conservatively; loading a clean slot never clears existing cheated provenance. A `FORBIDDEN` profile refuses cheated restoration. With an optional session provider installed, a cheated load requires an already explicitly started/restored game-owned session and respects that session's actual policy/authority through `EnableCheats`. Save and Load never calls `Begin`, `End` or `Restore`.

Games can inspect saved metadata, explicitly restore a separate gameplay session through its owner, then load state. If Diagnostics is absent, metadata and loaded flags remain retained. After the game explicitly ends/discards its gameplay session, call `EndPersistenceSession` to clear retained loaded provenance; it refuses while an optional gameplay session remains active or persistence is busy. Multiplayer profiles additionally require game-owned host/server authority; the package neither installs an adapter nor replicates state.

## Lifecycle and supported APIs

Resolve the current `ISaveLoadService` from `BrickHost.Current.TryGet`. `SaveAsync`, `LoadAsync`, `ListAsync`, `RegisterMigration` and `EndPersistenceSession` are the supported runtime APIs. Retaining an old service after disablement yields `UNAVAILABLE`; resolve the new capability after enablement. Stop withdraws availability, cancels uncommitted work, drains its file worker without waiting for Unity continuations and removes migrations/capabilities. A disabled/destroyed binding cancels owned work and ignores late results.

Profile creation, the no-code window and owner automation share `SaveLoadAuthoring.CreateProfile`. Automation supports exactly `inspect_sources` and `create_profile` with an explicit `SaveProfileDraft`. Project mutation rechecks the running owner, compatible local Commandments and exact existing destination, preserves user content and uses Unity Undo/asset identity verification. Inspectors reuse shared themed Odin, cached source rules and local Help.

See [supported API recipes and examples](Documentation~/AIUsability.md). See [source-matched validation evidence](Documentation~/AIUsabilityValidation.json) for exact candidate, Unity/vendor inputs, test results and remaining acceptance limits. Cloud/account sync, Steam Cloud, checkpoint UI, arbitrary scene/object reconstruction and game-specific gameplay policy are outside this foundation.

<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->
```json
{
  "packageId": "com.geurts.gameforge.saveload",
  "packageVersion": "0.5.0",
  "dependencies": {
    "com.geurts.gameforge.god": "0.40.0",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0"
  }
}
```
<!-- GEURTS-RELEASE-CONTEXT:END -->
