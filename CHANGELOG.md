# Changelog

## 0.6.14

- Reuse the local save read buffer when calculating the canonical revision for reviewed cloud actions.

## 0.6.13

- Check committed Unity metadata in the existing release job using the shared Commandments action.
- Requalify the exact Git package in the shared Unity 6000.6.10f1 Editor fixture.

## 0.6.12 — 2026-12-04

- Reuse one checksum calculator when listing several save files. Keep full, independent validation for each file.

## 0.6.11 — 2026-12-04

- Reuse the previous primary’s read buffer during overwrite when it can hold the replacement.
- Verify the new file length and complete backup with both growing and shrinking payloads.

## 0.6.10

- Check save IDs directly and validate stored participant fields and uniqueness in one pass.

## 0.6.9

- Reuse the validated save envelope within each cloud review or transfer.

## 0.6.8

- Read and write version-one save headers directly, preserving the existing checksum and byte format.
- Route active validation through the current nonvisual checks and label the starter procedure as historical.

## 0.6.7

- Reuse the serialization buffer for the disk read that verifies each temporary save before commit. Keep the complete file validation and atomic replacement with backup.

## 0.6.6

- Match providers and stored payloads by participant ID for saves, restores and cloud review. Keep authored capture and restore order, older file compatibility, and existing overwrite checks.

## 0.6.5

- Reuse one read buffer within each slot listing and enforce each file's logical length during validation.

## 0.6.4

- Schedule autosave with one realtime wait while an enabled binding is idle. Pause the countdown during save or load, and release the wait when cancelled, disabled or paused after a failure.

## 0.6.3

- Encode version-one save payloads directly into the final byte buffer while preserving exact file bytes.
- Check the complete file-size bound before allocating the output.

## 0.6.2

- Coalesce repeated Editor invalidations for the selected save profile and refresh the tab and collapsed findings together.
- Document all previously uncovered Save and Load classes, methods and constructors.

## 0.6.1

- Decode local saves directly from their owned read buffer. Preserve gameplay checksums, file format, local backups and provider-owned cloud snapshots.
- Document the runtime contracts and bind the release gate to Git resolution, default compiler diagnostics and executable recipe evidence on Unity 6000.6.10f1.

## 0.6.0

- Add optional complete-slot Steam Cloud saving through God IForgeCloudStorage; Steam and Steamworks remain absent from Save and Load dependencies. God minimum is 0.45.0.
- Add default-off Cloud Save Binding and ISaveCloudService with explicit account selection, both-copy review, guarded upload and atomic local import. Local Save/Load never starts cloud work.
- Preserve corruption/schema/migration/provenance validation, local backups, cancellation and account/provider withdrawal fences. Conflicts require a player/game choice; unknown dispatched writes block blind retries.
- Add focused file/provider checks and cloud usage guidance. Real Steam server/second-device acceptance remains unverified. No live game or Steam account settings changed.


## [0.4.3] - 2026-11-11

- Ship Unity-generated `AGENTS.md.meta` so installed Git packages import their AI instructions without immutable-folder errors.
- Reject missing or invalid instruction metadata during release validation. Runtime behavior and existing asset GUIDs are retained.

## 0.4.2 - 2026-11-09

- Fix Unity6.6 compiler compatibility in the owning source while preserving serialized defaults, explicit import consent and public behavior.

## 0.4.1 - 2026-10-23

- Exercise the literal score recipe through real save/load, missing-slot, withdrawal and cleanup; enforce its release evidence.

- Publish reproducible disposable recipe setup and workflow test instructions.
- Add concise task-based reading routes and preserve current installation, consent and compatibility boundaries.

## 0.4.0 — local gameplay persistence foundation

- Named bounded local slots, checksum verification, flushed atomic replacement and explicit prior-success backup loading.
- Exact game-owned versioned provider sets, explicit in-memory migrations, prepared reversible restore and typed failure/partial outcomes.
- Guarded Save Profile authoring, Saved Transform/Value providers, standard UnityEvent controls and deliberately configured default-off interval autosave.
- Optional God gameplay-session provenance retained without implicit scene/session transitions; capability, migration and worker cleanup on shutdown.
- Source-matched Editor/API and Windows-player validation is recorded in the owning release evidence. Physical/alternate-skin/high-DPI acceptance remains separately scoped.

## 0.3.2 — 2026-10-11

- Retain current supported behavior and dependency boundaries while completing public API documentation.
- Complete missing public API contracts, serialized field guidance and safe internal naming conventions.


## 0.3.1 - 2026-10-07

- Add versioned AI capability declarations and a documentation/source-evidence release gate.
- Add structured supported owner operations and read-only inspection, retaining existing APIs, lifecycle and required reviews.


## 0.3.0

- Apply God0.33.1 canonical presentation to labelled boxed native foldouts with persistent expansion identity, closed Information text/icons and a pinned starter status. Preserve truthful future scope; no planned save/load gameplay functionality is implemented.
- Preserve independent God embedding and package-action suppression across reconstruction while retaining standalone navigation. Opening/collapsing/rebuilding remains read-only and leaves scene/settings content intact.
- Require God0.33.1 for supported automatic player assembly preservation after an actual Windows build exposed stripping of the unreferenced starter assembly.
- Add two native menu-preservation regressions, current immutable-installation guidance and explicit CRLF source policy. Record isolated Editor, embedded and Windows evidence separately from rendered/physical acceptance.

## 0.2.2 - 2026-10-01

- Align current package guide version and supported immutable installation example with the coordinated Commandments release. No behavior, API or Unity GUID changes.

## [0.2.1] - 2026-10-01

- Adopt Commandments guidance names and canonical links; preserve package/API identities, Unity metadata GUIDs and existing consumer content.

## 0.2.0

- Target Unity 6000.6.3f1 and use EntityId for isolated Editor test object inventories.
- Require God 0.22.0 as the Unity 6000.6.3f1-compatible shared brick.

## 0.1.0 — 2026-09-29

- Establish the standalone Save and Load starter package.
- Add a read-only primary Editor menu explaining the planned work and current release scope.
- Reuse God's shared dark and green theme, installed-brick menu routing and existing package manager.
- Add God-only lifecycle registration with no runtime gameplay behavior or project mutations.
- Add focused package contract, lifecycle and menu-preservation Editor tests.
