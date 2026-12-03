// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;

namespace Geurts.GameForge.SaveLoad
{
    public sealed partial class SaveLoadService : ISaveCloudService
    {
        private readonly HashSet<IForgeAccountCloudStorage> _uncertainCloud = new HashSet<IForgeAccountCloudStorage>();
        private int _cloudGeneration;

        /// <summary>Fences reviews and pending local imports when the provider reports changed identity or lifetime.</summary>
        internal void InvalidateCloudReviews() { Interlocked.Increment(ref _cloudGeneration); }

        /// <summary>Validates complete local and cloud slots for one explicitly selected Steam account without mutation.</summary>
        public Task<SaveCloudResult> ReviewCloudAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, string expectedSteamAccount, CancellationToken cancellation = default)
            => RunCloud(cancellation, async token =>
            {
                SavePolicy policy = Policy(profile); var providers = Providers(policy, participants); CheckAuthority(policy);
                if (!SaveProfile.ValidId(slotId)) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Choose a valid named slot.");
                var cloud = Cloud(expectedSteamAccount); int generation = Volatile.Read(ref _cloudGeneration); string signature = CloudPolicy(policy, providers);
                byte[] local = null; SaveMetadata localMetadata = null;
                try
                {
                    var envelope = await Io(() => _store.Read(policy, slotId, SAVE_SOURCE.PRIMARY, token), token);
                    ValidateCloudEnvelope(envelope, policy, providers, token); local = FileSaveStore.Encode(envelope, policy.MaximumBytes); localMetadata = envelope.Metadata;
                }
                catch (SaveFailure error) when (error.Status == SAVE_STATUS.NOT_FOUND) { /* Missing local slot is an explicit review state. */ }
                CheckCloud(cloud, expectedSteamAccount, token);
                if (generation != Volatile.Read(ref _cloudGeneration)) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Platform observation changed during review. Review again.");
                string file = CloudFileId(policy.Id, slotId);
                var read = await cloud.ReadForAccountAsync(expectedSteamAccount, file, token);
                CheckCloud(cloud, expectedSteamAccount, token);
                if (generation != Volatile.Read(ref _cloudGeneration)) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Platform observation changed during review. Review again.");
                byte[] remote = null; SaveMetadata remoteMetadata = null;
                if (read.Result.Succeeded)
                {
                    var envelope = DecodeCloudRead(read, expectedSteamAccount, policy, slotId, token, out remote);
                    ValidateCloudEnvelope(envelope, policy, providers, token); remoteMetadata = envelope.Metadata;
                }
                else if (read.Result.Status != FORGE_PLATFORM_OPERATION.NOT_FOUND) return PlatformCloud(read.Result);
                if (CloudPolicy(Policy(profile), Providers(policy, participants)) != signature) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Profile or providers changed during review. Review again.");
                var review = new SaveCloudReview(this, cloud, expectedSteamAccount, policy.Id, slotId, file, signature, local, localMetadata, remote, remoteMetadata, read.Revision, generation);
                return new SaveCloudResult(review.Different ? SAVE_CLOUD_STATUS.CONFLICT : SAVE_CLOUD_STATUS.REVIEWED,
                    "Account " + expectedSteamAccount + "; " + policy.Id + "/" + slotId + ". " +
                    (review.Different ? "Local and cloud copies differ. Keep both until the player chooses Upload Reviewed or Import Reviewed." : "Review completed; no files or gameplay changed.") + " Server synchronization is unverified.", review, platform: read.Result);
            });

        /// <summary>Transfers the approved frozen local slot through the provider's create-only or reviewed-replacement guard.</summary>
        public Task<SaveCloudResult> UploadReviewedAsync(SaveProfile profile, IReadOnlyList<ISaveParticipant> participants, SaveCloudReview review, CancellationToken cancellation = default)
            => RunCloud(cancellation, async token =>
            {
                SavePolicy policy = CheckReview(profile, participants, review, token);
                if (!review.HasLocal) throw new SaveFailure(SAVE_STATUS.NOT_FOUND, "No reviewed local primary exists. Save locally and review again.");
                if (_uncertainCloud.Contains(review.Provider)) return new SaveCloudResult(SAVE_CLOUD_STATUS.UNKNOWN, "A prior dispatched write is uncertain. Reconcile in a fresh provider session; no retry was sent.");
                await Io(() => { _store.CheckRevision(policy, review.SlotId, review.LocalRevision, token); return true; }, token);
                CheckCloud(review.Provider, review.AccountId, token);
                CheckCloudGeneration(review);
                var localEnvelope = FileSaveStore.DecodeBytes(review.LocalBytes, policy, review.SlotId, token);
                ValidateCloudEnvelope(localEnvelope, policy, Providers(policy, participants), token);
                if (review.HasRemote)
                {
                    var remoteEnvelope = FileSaveStore.DecodeBytes(review.RemoteBytes, policy, review.SlotId, token);
                    if (remoteEnvelope.parts.Any(part => localEnvelope.parts.Single(localPart => localPart.id == part.id).version < part.version))
                        throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, "Reviewed cloud participant schemas are newer than the local copy. Choose a compatible new slot; cloud data was retained.");
                }
                // Native dispatch cannot be undone. Preserve uncertainty even when an adapter throws rather than returning a result.
                ForgePlatformResult result;
                try { result = await review.Provider.WriteForAccountAsync(review.AccountId, review.FileId, (byte[])review.LocalBytes.Clone(), review.Revision, token); }
                catch (Exception error) { result = new ForgePlatformResult(FORGE_PLATFORM_OPERATION.UNKNOWN, "Cloud write outcome is uncertain: " + error.Message, true); }
                if (result == null) result = new ForgePlatformResult(FORGE_PLATFORM_OPERATION.UNKNOWN, "Cloud provider returned no write outcome.", true);
                if (review.Generation != Volatile.Read(ref _cloudGeneration) && result.Status == FORGE_PLATFORM_OPERATION.LOCAL_CHANGE)
                    result = new ForgePlatformResult(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED, "Platform changed during dispatch; cache ownership requires reconciliation.", true);
                if (result.MayHaveCommitted || result.Status == FORGE_PLATFORM_OPERATION.UNKNOWN) _uncertainCloud.Add(review.Provider);
                return PlatformCloud(result);
            });

        /// <summary>Rechecks remote and local revisions, then atomically imports without applying participant steps.</summary>
        public Task<SaveCloudResult> ImportReviewedAsync(SaveProfile profile, IReadOnlyList<ISaveParticipant> participants, SaveCloudReview review, CancellationToken cancellation = default)
            => RunCloud(cancellation, async token =>
            {
                SavePolicy policy = CheckReview(profile, participants, review, token);
                if (!review.HasRemote) throw new SaveFailure(SAVE_STATUS.NOT_FOUND, "No reviewed cloud slot exists. Both copies were retained.");
                var read = await review.Provider.ReadForAccountAsync(review.AccountId, review.FileId, token);
                CheckCloud(review.Provider, review.AccountId, token);
                CheckCloudGeneration(review);
                if (!read.Result.Succeeded) return PlatformCloud(read.Result);
                var envelope = DecodeCloudRead(read, review.AccountId, policy, review.SlotId, token, out _);
                if (!SameRevision(review.Revision, read.Revision)) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Cloud copy changed since review. Review again before choosing either copy.");
                if (CloudPolicy(Policy(profile), Providers(policy, participants)) != review.Policy) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Profile or providers changed. Review again.");
                // Configuration callbacks may cancel after the validated download.
                token.ThrowIfCancellationRequested();
                ValidateCloudEnvelope(envelope, policy, Providers(policy, participants), token);
                CheckAuthority(policy); CheckCloud(review.Provider, review.AccountId, token);
                var metadata = await Io(() => _store.Write(policy, envelope, token, action => Commit(token, () => { CheckCloudGeneration(review); action(); }), review.LocalRevision), token);
                return new SaveCloudResult(SAVE_CLOUD_STATUS.IMPORTED, "Reviewed cloud slot committed locally; previous primary retained as backup. Gameplay is unchanged. Use normal Load when targets are ready.",
                    local: new SaveResult(SAVE_STATUS.SUCCEEDED, "Local cloud import committed.", metadata), platform: read.Result);
            });

        /// <summary>Shares the ordinary persistence serialization, shutdown and cancellation guard.</summary>
        private async Task<SaveCloudResult> RunCloud(CancellationToken cancellation, Func<CancellationToken, Task<SaveCloudResult>> operation)
        {
            SaveCloudResult result = null;
            var local = await Run(cancellation, async token => { result = await operation(token); return new SaveResult(SAVE_STATUS.SUCCEEDED, "Cloud operation returned its separate outcome."); });
            if (result != null) return result;
            var status = local.Status == SAVE_STATUS.CONFLICT ? SAVE_CLOUD_STATUS.CONFLICT : local.Status == SAVE_STATUS.CANCELLED ? SAVE_CLOUD_STATUS.CANCELLED :
                local.Status == SAVE_STATUS.BUSY ? SAVE_CLOUD_STATUS.BUSY : local.Status == SAVE_STATUS.UNAVAILABLE ? SAVE_CLOUD_STATUS.UNAVAILABLE :
                local.Status == SAVE_STATUS.INVALID_REQUEST ? SAVE_CLOUD_STATUS.INVALID_REQUEST : SAVE_CLOUD_STATUS.FAILED;
            return new SaveCloudResult(status, local.Message, local: local);
        }

        /// <summary>Consumes one caller-approved review and refuses another service, account, configuration or provider generation.</summary>
        private SavePolicy CheckReview(SaveProfile profile, IReadOnlyList<ISaveParticipant> participants, SaveCloudReview review, CancellationToken token)
        {
            SavePolicy policy = Policy(profile); var providers = Providers(policy, participants); CheckAuthority(policy);
            if (review == null || review.Owner != this || review.Consumed || review.ProfileId != policy.Id || review.Policy != CloudPolicy(policy, providers))
                throw new SaveFailure(SAVE_STATUS.CONFLICT, "Supply an unused review from this service and unchanged profile/providers. Review again.");
            review.Consumed = true;
            CheckCloudGeneration(review);
            CheckCloud(review.Provider, review.AccountId, token);
            return policy;
        }

        /// <summary>Requires a deliberate account selection; a Steam login is never inferred as ownership of a local slot.</summary>
        private IForgeAccountCloudStorage Cloud(string account)
        {
            EnsureThread(); EnsureAvailable();
            var identity = _identity?.Invoke(); var provider = _cloud?.Invoke();
            if (provider == null || identity == null) throw new SaveFailure(SAVE_STATUS.UNAVAILABLE, "Steam cloud and current identity are unavailable. Local saving remains usable.");
            if (string.IsNullOrWhiteSpace(account) || identity.ProviderId != "steam" || identity.UserId != account)
                throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "Explicitly select the current Steam account for this local profile; account changes require a fresh review.");
            return provider;
        }

        /// <summary>Checks live capability identity after each asynchronous boundary before dispatch or local mutation.</summary>
        private void CheckCloud(IForgeAccountCloudStorage provider, string account, CancellationToken token)
        { EnsureThread(); token.ThrowIfCancellationRequested(); if (!ReferenceEquals(Cloud(account), provider)) throw new SaveFailure(SAVE_STATUS.UNAVAILABLE, "Cloud provider changed or stopped. Review again using the current service."); }

        /// <summary>Uses a thread-safe observation fence at the local atomic commit, without accessing Unity on the file worker.</summary>
        private void CheckCloudGeneration(SaveCloudReview review)
        { if (review.Generation != Volatile.Read(ref _cloudGeneration)) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Platform identity or capability changed since review. Both copies were retained."); }

        /// <summary>Validates an account-qualified read and decodes its defensive byte snapshot once.</summary>
        /// <param name="read">The complete provider read and its observed revision.</param>
        /// <param name="account">The explicitly selected Steam account.</param>
        /// <param name="policy">The validated local profile and size bound.</param>
        /// <param name="slot">The expected slot identity.</param>
        /// <param name="token">Cancels envelope validation before any write.</param>
        /// <param name="bytes">A defensive snapshot used to retain the exact reviewed copy.</param>
        /// <returns>The validated envelope from the same byte snapshot.</returns>
        private static SaveEnvelope DecodeCloudRead(ForgeCloudRead read, string account, SavePolicy policy, string slot, CancellationToken token, out byte[] bytes)
        {
            bytes = read.Bytes; var revision = read.Revision;
            if (revision == null || revision.ProviderId != "steam" || revision.UserId != account || bytes == null || revision.Length != bytes.Length || revision.Sha256 != FileSaveStore.Hash(bytes))
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Cloud data lacks matching account-qualified content evidence. Local data was retained.");
            return FileSaveStore.DecodeBytes(bytes, policy, slot, token);
        }

        /// <summary>Checks pure migration and provider preparation without applying gameplay or changing session provenance.</summary>
        private void ValidateCloudEnvelope(SaveEnvelope envelope, SavePolicy policy, ISaveParticipant[] providers, CancellationToken token)
        {
            var parts = SavedParts(envelope, policy, "Cloud/local slot participant set differs from this profile.");
            if (policy.CheatPolicy == FORGE_CHEAT_POLICY.FORBIDDEN && envelope.cheatsEnabled) throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "This profile forbids the slot's retained cheat provenance.");
            PrepareSteps(parts, policy, providers, providers.Select(provider => provider.SchemaVersion).ToArray(), new Dictionary<(string, int), ISaveMigration>(_migrations), token);
        }

        /// <summary>Freezes relevant authoring and schema inputs so a review never approves later configuration changes.</summary>
        private static string CloudPolicy(SavePolicy policy, ISaveParticipant[] providers)
            => policy.Id + "|" + policy.MaximumBytes + "|" + policy.MaximumSlots + "|" + policy.CheatPolicy + "|" + policy.Multiplayer + "|" + string.Join("|", providers.Select(provider => provider.Id + ":" + provider.SchemaVersion));

        /// <summary>Maps profile and slot to a bounded provider ID; envelope identity validation also prevents alias overwrites.</summary>
        public static string CloudFileId(string profileId, string slotId)
        {
            if (!SaveProfile.ValidId(profileId) || !SaveProfile.ValidId(slotId)) throw new ArgumentException("Valid profile and slot IDs are required.");
            return FileSaveStore.Hash(Encoding.UTF8.GetBytes(profileId + "\0" + slotId)).Substring(0, 48);
        }

        /// <summary>Compares every review field rather than relying on timestamps alone.</summary>
        private static bool SameRevision(ForgeCloudRevision left, ForgeCloudRevision right)
            => left != null && right != null && left.ProviderId == right.ProviderId && left.UserId == right.UserId && left.FileName == right.FileName && left.Timestamp == right.Timestamp && left.Length == right.Length && left.Sha256 == right.Sha256;

        /// <summary>Retains actual provider status and uncertainty without inventing synchronization success.</summary>
        private static SaveCloudResult PlatformCloud(ForgePlatformResult result)
        {
            var status = result.MayHaveCommitted || result.Status == FORGE_PLATFORM_OPERATION.UNKNOWN ? SAVE_CLOUD_STATUS.UNKNOWN :
                result.Status == FORGE_PLATFORM_OPERATION.LOCAL_CHANGE ? SAVE_CLOUD_STATUS.CACHE_WRITTEN :
                result.Status == FORGE_PLATFORM_OPERATION.CONFLICT || result.Status == FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED ? SAVE_CLOUD_STATUS.CONFLICT :
                result.Status == FORGE_PLATFORM_OPERATION.CANCELLED ? SAVE_CLOUD_STATUS.CANCELLED : result.Status == FORGE_PLATFORM_OPERATION.BUSY ? SAVE_CLOUD_STATUS.BUSY :
                result.Status == FORGE_PLATFORM_OPERATION.UNAVAILABLE ? SAVE_CLOUD_STATUS.UNAVAILABLE : SAVE_CLOUD_STATUS.FAILED;
            return new SaveCloudResult(status, result.Message + " Local saves were retained. Server synchronization is unverified.", platform: result);
        }
    }
}
