# Geurts Game Forge Save and Load

Release 0.6.12 provides local gameplay persistence and optional reviewed Steam Cloud slot transfer for Unity 6000.6.3f1. God is its sole mandatory Geurts brick. Import licensed Odin Inspector and Quantum Console separately through their supported distribution. Use the active Commandments Catalogue for published immutable installation sources; adopt consumer updates manually through God.

Named slots live below `Application.persistentDataPath/GeurtsGameForge/SaveLoad/<profile>/`. Gameplay data is separate from God's module configuration and Settings preferences. Opening the Editor window or starting the brick creates no save, folder or scene object.

## No-code workflow

1. Enable God and Save and Load and validate compatible local Commandments.
2. Open **Tools > Geurts Game Forge > Save and Load**. Select an existing first-party folder below `Assets/_Project` and explicitly create `SO_SaveLoad_Main.asset`. Creation preserves existing assets and creates no folders.
3. Configure the profile's stable ID, exact required participant IDs, size/slot limits and game-owned cheat policy in its Odin Inspector.
4. Add **Saved Transform** to existing game objects and assign their exact target transforms. Add **Saved Value** for integer, finite number, boolean or bounded text state; standard UnityEvent setters update these values.
5. Add **Save Load Binding**, assign the profile, named slot and exactly one component per required participant ID. Wire `Save`, `Load`, `LoadBackup`, `Cancel` and result events to the game's controls. `LastStatus`, `LastMessage` and `LastResult` retain actual outcomes independently of logging.
6. Choose interval autosave deliberately. Zero leaves the binding without an autosave timer. The interval counts unscaled time while the enabled binding is idle. Failures and cancellation pause it until `ResumeAutosave` or explicit component enablement, which restart the full interval. No startup, scene-transition or quit save is inferred.

Use the game's existing scene flow to establish all restore targets before loading. Local positions/rotations/scales are relative to the assigned transform's unchanged parent. Scalar loads require the same authored kind. Save and Load does not load scenes, own arbitrary gameplay objects or implement networking.

The Profiles tab and its collapsible section refresh their findings together after a batch of Editor changes. An explicit profile selection or creation refreshes both immediately. See the [current authoring evidence](Documentation~/AIUsabilityValidation.json).

## Protected writes and recovery

A save can reuse the previous file’s read buffer while building its replacement. The writer flushes and validates the exact replacement bytes before atomically preserving the previous primary as a backup.

Encoding writes strict UTF-8 into the final version-one buffer and computes its existing checksum over those bytes. Local files and cloud reviews use the same encoded format. The size bound includes the header.

The protected writer reuses the serialization buffer for temporary-file readback after the write closes. The readback still validates the complete file before replacement. See the [current validation record](Documentation~/AIUsabilityValidation.json).

Local reads reuse the owned file buffer when validating and decoding its payload. A provider-supplied cloud buffer keeps the existing private payload snapshot. See the [0.6.1 validation record](Documentation~/History/AIUsabilityValidation-0.6.1.json) for the original decode measurements.

A complete bounded typed envelope contains its format version, profile/slot identity, UTC save time, game-owned progress, cheat provenance and versioned provider data. A SHA-256 checksum detects accidental corruption; it supplies no encryption or authentication.

The service writes a unique regular staging file, flushes it, verifies it, then atomically replaces the primary through Windows `File.Replace`. The previous valid primary becomes `<slot>.backup`. New slots use an atomic same-directory move. Unsupported atomic replacement fails visibly; no delete/move fallback is attempted. A profile lock prevents competing cooperative writers. Uncommitted failures/cancellation retain the prior files; an already committed write is a successful save.

Corrupt, oversized and newer files are reported and retained. Nothing resets or upgrades them automatically. Inspect slots through `ListAsync`. A listing reuses a read buffer and shares one checksum calculator across multiple files. It validates the complete header, checksum and payload of each file independently. Use `LoadBackup`/`SAVE_SOURCE.BACKUP` explicitly to recover prior state, then save to a new slot if the primary is corrupt. Backup reads never replace the primary. Interrupted-process staging files are retained for manual inspection; normal operation removes only its own created staging file. Named-slot limits count primary saves; the package offers no implicit save deletion.

## Versioned providers and restore

Every profile operation supplies its exact required provider set. IDs remain lowercase snake_case (maximum 48 characters, excluding Windows device names); no normalization or collision renaming occurs. Provider schema versions are positive integers. Capture, migrations, preparation and gameplay mutation run on Unity's main thread; bounded file work runs on an owned worker. Calls are serialized: a concurrent request returns `BUSY` and is not queued.

Implement `ISaveParticipant` for custom game state. `Capture` and `PrepareRestore` must be pure with respect to gameplay; preparation validates current-schema data and returns `ISaveRestoreStep`. Each step captures prior state, applies prepared state and can roll back even if its apply failed partway through. Every participant prepares before any apply. Capture and restoration follow the profile order. Save payloads match providers by ID even when an older file lists the payloads in a different order. Failed application rolls back attempted steps in reverse order. A rollback failure returns `PARTIAL`, names the failure and requires game-owned recovery. Provider callbacks must stay short and must not invoke recursive persistence, change scenes or begin implicit sessions.

Register pure forward `ISaveMigration` implementations through the active service and dispose their owner tokens on shutdown. Each source version has one explicit forward edge. Missing migrations, a newer schema or a changed required provider set stop restoration before gameplay changes. Migrations run in memory; files are rewritten only by a later explicit save. Adding/removing providers requires an explicitly compatible game-owned profile/transition, rather than silently inventing missing state.

## Gameplay-session provenance

The optional God `IForgeGameplaySession` contract supplies capture flags. Known current, game-supplied and loaded cheat flags are combined conservatively; loading a clean slot never clears existing cheated provenance. A `FORBIDDEN` profile refuses cheated restoration. With an optional session provider installed, a cheated load requires an already explicitly started/restored game-owned session and respects that session's actual policy/authority through `EnableCheats`. Save and Load never calls `Begin`, `End` or `Restore`.

Games can inspect saved metadata, explicitly restore a separate gameplay session through its owner, then load state. If Diagnostics is absent, metadata and loaded flags remain retained. After the game explicitly ends/discards its gameplay session, call `EndPersistenceSession` to clear retained loaded provenance; it refuses while an optional gameplay session remains active or persistence is busy. Multiplayer profiles additionally require game-owned host/server authority; the package neither installs an adapter nor replicates state.

## Lifecycle and supported APIs

Resolve the current `ISaveLoadService` from `BrickHost.Current.TryGet`. `SaveAsync`, `LoadAsync`, `ListAsync`, `RegisterMigration` and `EndPersistenceSession` are the supported runtime APIs. Retaining an old service after disablement yields `UNAVAILABLE`; resolve the new capability after enablement. Stop withdraws availability, cancels uncommitted work, drains its file worker without waiting for Unity continuations and removes migrations/capabilities. A disabled/destroyed binding cancels owned work and ignores late results.

Profile creation, the no-code window and owner automation share `SaveLoadAuthoring.CreateProfile`. Automation supports exactly `inspect_sources` and `create_profile` with an explicit `SaveProfileDraft`. Project mutation rechecks the running owner, compatible local Commandments and exact existing destination, preserves user content and uses Unity Undo/asset identity verification. Inspectors reuse shared themed Odin, cached source rules and local Help.

See [supported API recipes and examples](Documentation~/AIUsability.md). See [source-matched validation evidence](Documentation~/AIUsabilityValidation.json) for exact candidate, Unity/vendor inputs, test results and remaining acceptance limits. Optional Steam Cloud saving is owned here through ISaveCloudService and Cloud Save Binding; see [cloud setup, account/conflict policy and API](Documentation~/CloudSaving.md). It uses the optional Steam provider through God and stays off by default. Checkpoint UI, automatic conflict resolution, arbitrary scene/object reconstruction and game-specific gameplay policy remain game-owned.

<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->
```json
{
  "packageId": "com.geurts.gameforge.saveload",
  "packageVersion": "0.6.12",
  "dependencies": {
    "com.geurts.gameforge.god": "0.45.0",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0"
  }
}
```
<!-- GEURTS-RELEASE-CONTEXT:END -->
