// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Optional provider-neutral slot transfer entry point. Creating a session does not opt in or transfer any data.</summary>
    public interface ISaveCloudService
    {
        /// <summary>Creates a disabled caller-owned session for one exact profile and slot; dispose it with its control.</summary>
        SaveCloudSession CreateSession(SaveProfile profile, string slotId);
    }

    /// <summary>Frozen comparison of one local and one account-qualified remote save; no gameplay has been applied.</summary>
    public sealed class SaveCloudReview
    {
        internal SaveCloudSession Owner { get; }
        internal string Configuration { get; }
        internal ForgeCloudRevision Revision { get; }
        public SaveSlotSnapshot Local { get; }
        public SaveSlotSnapshot Remote { get; }
        public ForgePlatformIdentity Account { get; }
        public bool Conflict => Local != null && Remote != null && Local.Checksum != Remote.Checksum;
        public string Summary => "Account: " + Account.ProviderId + "/" + Account.UserId + "\nLocal: " + Describe(Local) + "\nCloud cache: " + Describe(Remote) +
            (Conflict ? "\nWarning: copies differ. Explicitly choose which copy to keep; no merge or newest-wins rule is applied." : "\nNo automatic transfer or gameplay restore occurs.");
        /// <summary>Retains immutable byte snapshots and the exact profile configuration used to validate them.</summary>
        internal SaveCloudReview(SaveCloudSession owner, string configuration, ForgePlatformIdentity account, SaveSlotSnapshot local, SaveSlotSnapshot remote, ForgeCloudRevision revision)
        { Owner = owner; Configuration = configuration; Account = account; Local = local; Remote = remote; Revision = revision; }
        /// <summary>Describes actual saved timestamp, length and checksum without claiming server synchronization.</summary>
        private static string Describe(SaveSlotSnapshot snapshot) => snapshot == null ? "No save" : snapshot.Metadata.SavedUtc.ToString("O") + " · " + snapshot.Length + " bytes · schemas " + snapshot.SchemaSummary + " · SHA-256 " + snapshot.Checksum;
    }

    /// <summary>Actual transfer outcome; local import and provider cache acknowledgement have distinct result contracts.</summary>
    public sealed class SaveCloudResult
    {
        public ForgePlatformResult Result { get; }
        public SaveCloudReview Review { get; }
        public SaveResult LocalResult { get; }
        /// <summary>Captures completed evidence without converting cache acknowledgement into server success.</summary>
        internal SaveCloudResult(ForgePlatformResult result, SaveCloudReview review = null, SaveResult localResult = null)
        { Result = result; Review = review; LocalResult = localResult; }
    }

    /// <summary>Owns optional session construction while the local persistence brick is active; never acquires a native session.</summary>
    internal sealed class SaveCloudService : ISaveCloudService, IDisposable
    {
        private readonly SaveLoadService _local;
        private readonly Func<IForgeAccountCloudStorage> _provider;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private bool _disposed;
        /// <summary>Connects existing persistence to a discoverable neutral provider without reading saves.</summary>
        internal SaveCloudService(SaveLoadService local, Func<IForgeAccountCloudStorage> provider) { _local = local; _provider = provider; }
        /// <summary>Creates one disabled scope, retaining its creator-thread and owner lifetime.</summary>
        public SaveCloudSession CreateSession(SaveProfile profile, string slotId)
        { if (_disposed) throw new InvalidOperationException("Save and Load is stopped."); return new SaveCloudSession(_local, _provider, profile, slotId, _lifetime.Token); }
        /// <summary>Cancels all outstanding cloud controls without claiming dispatched native writes were undone.</summary>
        public void Dispose() { if (_disposed) return; _disposed = true; _lifetime.Cancel(); _lifetime.Dispose(); }
    }

    /// <summary>Explicit account-bound opt-in for one slot, with read-only review and separate upload/import choices.</summary>
    public sealed class SaveCloudSession : IDisposable
    {
        private readonly SaveLoadService _local;
        private readonly Func<IForgeAccountCloudStorage> _resolve;
        private readonly SaveProfile _profile;
        private readonly string _slot;
        private readonly string _profileId;
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private readonly CancellationToken _ownerLifetime;
        private readonly CancellationTokenSource _lifetime;
        private IForgeAccountCloudStorage _provider;
        private ForgePlatformIdentity _account;
        private SaveCloudReview _review;
        private bool _busy, _disposed;
        public bool Enabled => !_disposed && !_ownerLifetime.IsCancellationRequested && _account != null;
        public ForgePlatformIdentity Account => _account;
        public string FileId { get; }

        /// <summary>Freezes the exact storage scope. Hashing avoids ambiguous profile/slot delimiters within the provider's bounded identifier.</summary>
        internal SaveCloudSession(SaveLoadService local, Func<IForgeAccountCloudStorage> resolve, SaveProfile profile, string slot, CancellationToken ownerLifetime)
        {
            if (!profile || profile.Validate() != null || !SaveProfile.ValidId(slot)) throw new ArgumentException("Assign a valid Save Profile and exact slot.");
            _local = local; _resolve = resolve; _profile = profile; _profileId = profile.ProfileId; _slot = slot; _ownerLifetime = ownerLifetime;
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(ownerLifetime);
            FileId = "slot_" + SaveSlotSnapshot.Hash(Encoding.UTF8.GetBytes(profile.ProfileId + "\n" + slot)).Substring(0, 40);
        }

        /// <summary>Enables this scope for the currently observed account only. Reads no save and uploads nothing.</summary>
        public ForgePlatformResult Enable()
        {
            CheckThread();
            if (_disposed || _ownerLifetime.IsCancellationRequested || !_local.Available) return Outcome(FORGE_PLATFORM_OPERATION.UNAVAILABLE, "The saving service stopped. Local saving uses its current service independently.");
            if (_busy) return Outcome(FORGE_PLATFORM_OPERATION.BUSY, "Finish the current transfer before changing consent.");
            var provider = _resolve();
            if (provider == null) return Outcome(FORGE_PLATFORM_OPERATION.UNAVAILABLE, "No account-bound cloud provider is available. Enable the optional Steam Remote Storage service in a deliberate native session. Local saves remain available.");
            var observed = provider.GetCloudAccount(); if (!observed.Result.Succeeded) return observed.Result;
            if (observed.Value == null) return Outcome(FORGE_PLATFORM_OPERATION.UNAVAILABLE, "Cloud provider returned no account identity.");
            _provider = provider; _account = observed.Value; _review = null;
            return Outcome(FORGE_PLATFORM_OPERATION.SUCCEEDED, "Cloud enabled for " + _account.ProviderId + "/" + _account.UserId + ", profile " + _profile.ProfileId + ", slot " + _slot + ". No save uploaded. Review both copies before choosing a transfer.");
        }

        /// <summary>Reads exactly the selected local slot and remote cache file, without applying data or writing files.</summary>
        public Task<SaveCloudResult> ReviewAsync(CancellationToken cancellation = default) => Run(cancellation, async token =>
        {
            _review = null; string configuration = JsonUtility.ToJson(_profile);
            var local = await _local.ReadSnapshot(_profile, _slot, token);
            if (!local.Succeeded && local.Status != SAVE_STATUS.NOT_FOUND) return LocalFailure(local);
            EnsureConsent(); token.ThrowIfCancellationRequested();
            var remote = await _provider.ReadForAccountAsync(FileId, _account, token);
            EnsureConsent(); token.ThrowIfCancellationRequested();
            if (!remote.Result.Succeeded && remote.Result.Status != FORGE_PLATFORM_OPERATION.NOT_FOUND) return new SaveCloudResult(remote.Result);
            SaveSlotSnapshot snapshot = remote.Result.Succeeded ? _local.ValidateSnapshot(_profile, _slot, remote.Bytes) : null;
            if (snapshot != null && (remote.Revision == null || remote.Revision.ProviderId != _account.ProviderId || remote.Revision.UserId != _account.UserId || remote.Revision.Sha256 != snapshot.Checksum))
                return Failure(FORGE_PLATFORM_OPERATION.CONFLICT, "Cloud bytes and account-qualified review disagree. Both copies were retained.");
            if (configuration != JsonUtility.ToJson(_profile)) return Failure(FORGE_PLATFORM_OPERATION.CONFLICT, "Save Profile changed during review. Review again.");
            _review = new SaveCloudReview(this, configuration, _account, local.Snapshot, snapshot, remote.Revision);
            return new SaveCloudResult(Outcome(FORGE_PLATFORM_OPERATION.SUCCEEDED, "Read-only comparison completed. Cloud cache is not proof of server synchronization."), _review);
        });

        /// <summary>Explicitly keeps the reviewed local copy in the approved account's cloud cache, preserving local files in every outcome.</summary>
        public Task<SaveCloudResult> UploadReviewedAsync(SaveCloudReview review, CancellationToken cancellation = default) => Run(cancellation, async token =>
        {
            CheckReview(review); if (review.Local == null) return Failure(FORGE_PLATFORM_OPERATION.NOT_FOUND, "Save locally before uploading this slot.");
            if (!review.Local.CanReplace(review.Remote)) return Failure(FORGE_PLATFORM_OPERATION.INVALID_REQUEST, "Cloud participant data uses a newer schema or a different participant set. Its bytes were preserved; use a compatible game version or another explicitly chosen slot.");
            var local = await _local.ReadSnapshot(_profile, _slot, token);
            if (!local.Succeeded) return LocalFailure(local);
            EnsureConsent(); CheckReview(review); token.ThrowIfCancellationRequested();
            if (local.Snapshot.Checksum != review.Local.Checksum) return Failure(FORGE_PLATFORM_OPERATION.CONFLICT, "Local save changed after review. Review both copies again.");
            _review = null;
            try { return new SaveCloudResult(await _provider.WriteForAccountAsync(FileId, review.Local.Bytes, _account, review.Revision, token)); }
            catch (Exception error)
            {
                _account = null;
                return new SaveCloudResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.UNKNOWN, "Cloud provider threw after write entry; the effect is uncertain. Preserve local saves and reconcile before another transfer. " + error.Message, true));
            }
        });

        /// <summary>Explicitly keeps the reviewed cloud copy locally, retaining backup and requiring a later ordinary Load to restore gameplay.</summary>
        public Task<SaveCloudResult> ImportReviewedAsync(SaveCloudReview review, CancellationToken cancellation = default) => Run(cancellation, async token =>
        {
            CheckReview(review); if (review.Remote == null) return Failure(FORGE_PLATFORM_OPERATION.NOT_FOUND, "No cloud save was reviewed for this slot.");
            var remote = await _provider.ReadForAccountAsync(FileId, _account, token);
            EnsureConsent(); CheckReview(review); token.ThrowIfCancellationRequested();
            if (!remote.Result.Succeeded) return new SaveCloudResult(remote.Result);
            if (!SameRevision(review.Revision, remote.Revision) || SaveSlotSnapshot.Hash(remote.Bytes ?? Array.Empty<byte>()) != review.Remote.Checksum)
                return Failure(FORGE_PLATFORM_OPERATION.CONFLICT, "Cloud changed after review. Both copies were retained; review again.");
            _review = null;
            var local = await _local.ImportSnapshot(_profile, _slot, review.Remote, review.Local, token);
            return local.Succeeded ? new SaveCloudResult(Outcome(FORGE_PLATFORM_OPERATION.SUCCEEDED, local.Message), localResult: local) : LocalFailure(local);
        });

        /// <summary>Serializes one session's controls and preserves typed cancellation, failure and uncertain native outcomes.</summary>
        private async Task<SaveCloudResult> Run(CancellationToken cancellation, Func<CancellationToken, Task<SaveCloudResult>> action)
        {
            CheckThread();
            if (_busy) return Failure(FORGE_PLATFORM_OPERATION.BUSY, "This cloud control is busy; no request was queued.");
            _busy = true;
            try
            {
                EnsureConsent();
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _lifetime.Token))
                { linked.Token.ThrowIfCancellationRequested(); return await action(linked.Token); }
            }
            catch (OperationCanceledException) { return Failure(FORGE_PLATFORM_OPERATION.CANCELLED, "Cancelled before a local commit or provider dispatch. Any provider-reported uncertain write must be reconciled separately."); }
            catch (SaveFailure error) { return Failure(error.Status == SAVE_STATUS.UNSUPPORTED_VERSION ? FORGE_PLATFORM_OPERATION.INVALID_REQUEST : FORGE_PLATFORM_OPERATION.CONFLICT, error.Message); }
            catch (CloudConsentFailure error) { _review = null; _account = null; return Failure(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED, error.Message); }
            catch (Exception error) { _review = null; return Failure(FORGE_PLATFORM_OPERATION.FAILED, error.Message + " Local saves were not reset; do not automatically retry."); }
            finally { _busy = false; }
        }

        /// <summary>Rejects disabled, withdrawn, replaced or changed-account providers without enabling a replacement.</summary>
        private void EnsureConsent()
        {
            if (!Enabled || !_local.Available) throw new CloudConsentFailure("Cloud is disabled or its saving owner stopped. Local saving remains independent.");
            if (!_profile || _profile.ProfileId != _profileId) throw new CloudConsentFailure("Save profile storage identity changed. Disable and create a new reviewed scope.");
            if (!ReferenceEquals(_resolve(), _provider)) throw new CloudConsentFailure("Cloud provider changed. Disable and explicitly enable a new session before transferring.");
            var observed = _provider.GetCloudAccount();
            if (!observed.Result.Succeeded || observed.Value == null || observed.Value.ProviderId != _account.ProviderId || observed.Value.UserId != _account.UserId)
                throw new CloudConsentFailure("Cloud account or availability changed. Review the current account and explicitly enable again; consent never follows an account switch.");
        }
        /// <summary>Requires the original current review and unchanged authored policy before either destructive choice.</summary>
        private void CheckReview(SaveCloudReview review)
        {
            if (review == null || !ReferenceEquals(review, _review) || !ReferenceEquals(review.Owner, this) || !_profile || JsonUtility.ToJson(_profile) != review.Configuration)
                throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "Review is missing, consumed, from another scope, or stale. Review again before choosing a copy.");
        }
        /// <summary>Compares all provider revision evidence, not just file size or timestamp.</summary>
        private static bool SameRevision(ForgeCloudRevision left, ForgeCloudRevision right) => left != null && right != null && left.ProviderId == right.ProviderId && left.UserId == right.UserId && left.FileName == right.FileName && left.Timestamp == right.Timestamp && left.Length == right.Length && left.Sha256 == right.Sha256;
        /// <summary>Retains local persistence's precise failure code alongside its cloud-control explanation.</summary>
        private static SaveCloudResult LocalFailure(SaveResult result) => new SaveCloudResult(Outcome(result.Status == SAVE_STATUS.CANCELLED ? FORGE_PLATFORM_OPERATION.CANCELLED : result.Status == SAVE_STATUS.BUSY ? FORGE_PLATFORM_OPERATION.BUSY : FORGE_PLATFORM_OPERATION.FAILED, result.Status + ": " + result.Message), localResult: result);
        /// <summary>Creates an explicit outcome without inferred side effects.</summary>
        private static ForgePlatformResult Outcome(FORGE_PLATFORM_OPERATION status, string message) => new ForgePlatformResult(status, message);
        /// <summary>Creates a failed control result without changing either save copy.</summary>
        private static SaveCloudResult Failure(FORGE_PLATFORM_OPERATION status, string message) => new SaveCloudResult(Outcome(status, message));
        /// <summary>Preserves Unity's authoring and callback thread contract.</summary>
        private void CheckThread() { if (Thread.CurrentThread.ManagedThreadId != _thread) throw new InvalidOperationException("Cloud controls require their creating Unity main thread."); }
        /// <summary>Disables this account/scope and cancels pending pre-dispatch work. Native I/O already dispatched is not undone.</summary>
        public void Dispose() { CheckThread(); if (_disposed) return; _disposed = true; _review = null; _account = null; _lifetime.Cancel(); _lifetime.Dispose(); }
        /// <summary>Signals account or provider withdrawal without treating it as permission to rebind.</summary>
        private sealed class CloudConsentFailure : Exception
        {
            /// <summary>Retains the failed consent check for the control's result.</summary>
            internal CloudConsentFailure(string message) : base(message) { }
        }
    }
}
