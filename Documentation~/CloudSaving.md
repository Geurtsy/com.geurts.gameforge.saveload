# Optional Steam Cloud slots

Release 0.6.14 retains optional complete-slot cloud saving. God minimum 0.45.0 supplies the vendor-neutral contracts. The optional Steam brick owns Steamworks, native sessions, account/app opt-in, namespace, byte quota and Remote Storage. Save and Load has no Steam or Steamworks assembly/package dependency. Use the active Commandments Catalogue for immutable installation pins; no consumer updates happen automatically.

Local revision checks validate the complete save and compare the canonical encoded bytes. They reuse the read buffer when its capacity is sufficient.

## Help: normal no-code use

1. Configure the existing Save Profile, participants and Save Load Binding. Ordinary Save/Load remain local, including when Steam is missing, disabled or unavailable. Save a local slot first when uploading.
2. Add **Cloud Save Binding**, assign that existing local binding, then deliberately enable **Cloud Enabled**. It defaults off. Enabling, startup, local save completion, scene changes and quitting never initiate cloud work.
3. Wire a deliberate account-selection control to **SelectCurrentAccount**, or supply the game's explicitly selected exact Steam user ID to **SelectAccount(string)**. This selects an account for a transfer; it does not assert that existing account-agnostic local progress belongs to that user. Account selection is cleared on component disable/unload and is not persisted into shared assets.
4. Wire **Review** to a control. Connect **On Result** to the game's text display; its review text includes the account, profile/slot, both UTC save times, progress and cheat provenance. The Inspector exposes the same **Review Summary**, **Selected Account** and actual result. Review reads and validates both copies without changing files or gameplay.
5. Present separate choices: **UploadReviewed** accepts the displayed local copy for the selected account; **ImportReviewed** accepts the displayed cloud copy for the local slot. Never connect either automatically to On Reviewed or to ordinary local autosave. Different valid copies report **CONFLICT**, retain both and require this explicit choice. There is no newest-timestamp winner or automatic merge.
6. After **IMPORTED**, use the existing local binding's **Load** only when game-owned restore targets/scenes/session are ready. Import does not apply participant steps, start sessions, change scenes or clear cheat provenance. The prior valid primary becomes the normal backup.
7. **Cancel** or component disable invalidates review and cancels uncommitted work. Await dispatched operations; Steam I/O cannot be undone. Reviews are single use and must be obtained again for another transfer.

The same current local profile/slot/participants are used; no broad directory scan, God settings upload, backup upload or local deletion occurs. Use a separate game-selected local profile for each player's progress where the game needs persistent local account isolation. Linking an existing local profile to another account is an explicit player/game decision through account selection and both-copy review, never an automatic migration.

## Supported API and ownership

Borrow `ISaveCloudService` from the active bootstrap-owned `BrickHost.Current`, as for `ISaveLoadService`. It is provided by the same Save and Load service; no second manager or scene object is created. Its exact entry points are:

- `ReviewCloudAsync(profile, slotId, participants, expectedSteamAccount, cancellation)` returns `SaveCloudResult` and, only after validation, an immutable `SaveCloudReview`.
- `UploadReviewedAsync(profile, participants, review, cancellation)` transfers the frozen validated local envelope. A missing remote uses create-only; an existing remote requires its account-qualified content revision to still match.
- `ImportReviewedAsync(profile, participants, review, cancellation)` rereads the remote, checks every revision field, validates schema/migrations/pure participant preparation, checks the reviewed local revision under its profile lock and atomically writes through the existing local store.

Call and await these methods on Unity's main thread. Normal local and cloud operations share one busy/lifetime guard; competing requests return BUSY rather than queue. Dispose game-owned migration tokens and release bindings with their scene owner. Provider removal/identity observations invalidate approvals and fence pending local commits. Disabled Save and Load cancels uncommitted work and makes retained capabilities unavailable. Resolve the new service after re-enable.

`SaveCloudResult.LocalResult` retains local validation outcomes such as CORRUPT, UNSUPPORTED_VERSION, PROVIDER_FAILED and POLICY_DENIED. `PlatformResult` retains the actual provider outcome, including quota, account change, opt-out, unavailable and unknown writes. CACHE_WRITTEN means a provider LOCAL_CHANGE acknowledgement only. UNKNOWN/MayHaveCommitted must be reconciled in a fresh provider session; this service blocks blind repeated uploads to that uncertain provider. IMPORTED means a committed local import, never gameplay restoration or server synchronization.

Cloud IDs are the first 48 hexadecimal SHA-256 characters of UTF-8 `profileId + NUL + slotId`, exposed by `SaveLoadService.CloudFileId`. The provider scopes this ID within its authored namespace. Envelope profile/slot validation prevents overwriting unrelated content even in a file-ID collision. Complete format-1 slot bytes retain progress, UTC time, participant schemas/data and cheat provenance. Checksums detect accidental corruption; they do not authenticate the player or data.

Each action validates its own account-qualified save snapshot and reuses the decoded envelope within that action. A fresh import still rereads the cloud copy and compares the reviewed revision before the protected local write.

## Failure preservation and limits

- Corrupt, oversized, newer, wrong-identity, incompatible-provider or forbidden-cheat input stops the affected transfer. Existing local/remote bytes remain intact. No corrupt-primary replacement or recovery is inferred; use the normal explicit backup/recovery workflow.
- Missing migrations or rejected pure PrepareRestore prevent review/import. Migrations validate in memory; transferred slot bytes retain their saved schema. Ordinary Load uses the same shared pure preparation pipeline and game-owned provenance/session/authority rules before applying state.
- Local changes after review block upload/import. Remote changes block provider replacement or import recheck. Account/provider/configuration changes require a fresh review. Local atomic import preserves existing limits, backups, cancellation and cooperative writer locking.
- An offline/opted-out provider reports unavailable or its own actual outcome; local Save/Load continue. No polling, automatic retry or background synchronization is introduced.
- Remote Storage review is a local-cache observation, not an atomic cross-device transaction. Choose Remote Storage for this scope and avoid overlapping Steam Auto-Cloud mappings. Partner configuration is external and is not changed by this package. See [Valve's Steam Cloud models](https://partner.steamgames.com/doc/features/cloud) and [Remote Storage API](https://partner.steamgames.com/doc/api/ISteamRemoteStorage).

## Focused verification

`Tests/Editor/SaveCloudTests.cs` exercises public cloud APIs against real isolated local files and a controlled `IForgeAccountCloudStorage` provider. It covers complete-slot import/load and backup preservation, missing copies, stale local/remote reviews, account/provider lifetime, invalid data, migration admission and uncertain-write fencing. One existing local roundtrip test guards ordinary persistence. See [source-bound evidence](AIUsabilityValidation.json) for the exact run and dependency profile.

No real Steam login, server upload, offline-client reconciliation, second-device sync, player/IL2CPP cloud build or commercial release acceptance is claimed. These remain external game-specific acceptance. Normal runtime cloud operation itself requires no Editor or Codex.

<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->
```json
{
  "packageId": "com.geurts.gameforge.saveload",
  "packageVersion": "0.6.14",
  "dependencies": {
    "com.geurts.gameforge.god": "0.45.0",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0"
  }
}
```
<!-- GEURTS-RELEASE-CONTEXT:END -->
