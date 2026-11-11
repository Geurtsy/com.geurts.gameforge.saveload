// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Geurts.GameForge.God;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Explicit transfer outcomes; cache acknowledgement never certifies server synchronization.</summary>
    public enum SAVE_CLOUD_STATUS { REVIEWED, CONFLICT, CACHE_WRITTEN, IMPORTED, CANCELLED, BUSY, UNAVAILABLE, INVALID_REQUEST, FAILED, UNKNOWN }

    /// <summary>One immutable account-qualified comparison. Keep both copies until the player explicitly chooses a direction.</summary>
    public sealed class SaveCloudReview
    {
        internal readonly SaveLoadService Owner;
        internal readonly IForgeAccountCloudStorage Provider;
        internal readonly string Policy, LocalRevision;
        internal readonly byte[] LocalBytes, RemoteBytes;
        internal readonly ForgeCloudRevision Revision;
        internal bool Consumed;
        internal readonly int Generation;
        public string AccountId { get; }
        public string ProfileId { get; }
        public string SlotId { get; }
        public string FileId { get; }
        public SaveMetadata Local { get; }
        public SaveMetadata Remote { get; }
        public bool HasLocal => LocalBytes != null;
        public bool HasRemote => RemoteBytes != null;
        public bool Different => HasLocal && HasRemote && FileSaveStore.Hash(LocalBytes) != FileSaveStore.Hash(RemoteBytes);

        /// <summary>Freezes validated copies and their originating service; callers cannot manufacture replacement approval.</summary>
        internal SaveCloudReview(SaveLoadService owner, IForgeAccountCloudStorage provider, string account, string profile, string slot, string file,
            string policy, byte[] local, SaveMetadata localMetadata, byte[] remote, SaveMetadata remoteMetadata, ForgeCloudRevision revision, int generation)
        {
            Owner = owner; Provider = provider; AccountId = account; ProfileId = profile; SlotId = slot; FileId = file; Policy = policy;
            LocalBytes = local; RemoteBytes = remote; Local = localMetadata; Remote = remoteMetadata; Revision = revision;
            LocalRevision = local == null ? "missing" : FileSaveStore.Hash(local);
            Generation = generation;
        }
    }

    /// <summary>Retains separate local validation and platform outcomes, including uncertain dispatched writes.</summary>
    public sealed class SaveCloudResult
    {
        public SAVE_CLOUD_STATUS Status { get; }
        public string Message { get; }
        public SaveCloudReview Review { get; }
        public SaveResult LocalResult { get; }
        public ForgePlatformResult PlatformResult { get; }
        public bool MayHaveCommitted => PlatformResult?.MayHaveCommitted ?? false;
        /// <summary>Captures actual evidence without upgrading cache acknowledgements to server success.</summary>
        internal SaveCloudResult(SAVE_CLOUD_STATUS status, string message, SaveCloudReview review = null, SaveResult local = null, ForgePlatformResult platform = null)
        { Status = status; Message = message; Review = review; LocalResult = local; PlatformResult = platform; }
    }

    /// <summary>Optional explicit complete-slot transfer through God's cloud provider; normal local operations never call it.</summary>
    public interface ISaveCloudService
    {
        /// <summary>Reads and validates one local/cloud pair without applying gameplay or changing either copy.</summary>
        /// <param name="profile">Exact local profile and restore policy.</param>
        /// <param name="slotId">Exact named slot, also validated within the downloaded envelope.</param>
        /// <param name="participants">Exact current participant set for migration and pure preparation checks.</param>
        /// <param name="expectedSteamAccount">Explicit game/player-selected account; never inferred from the local save.</param>
        /// <param name="cancellation">Cancels uncommitted work.</param>
        /// <returns>An account-qualified review, conflict or an actionable failure.</returns>
        Task<SaveCloudResult> ReviewCloudAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, string expectedSteamAccount, CancellationToken cancellation = default);
        /// <summary>Explicitly uploads the reviewed local copy; replacement requires an unchanged remote review.</summary>
        /// <param name="profile">Unchanged reviewed profile.</param>
        /// <param name="participants">Current validation providers.</param>
        /// <param name="review">Review whose account and both copies the player has approved.</param>
        /// <param name="cancellation">Honoured before dispatch; dispatched writes may remain uncertain.</param>
        /// <returns>Actual cache acknowledgement or preserved provider failure evidence.</returns>
        Task<SaveCloudResult> UploadReviewedAsync(SaveProfile profile, IReadOnlyList<ISaveParticipant> participants, SaveCloudReview review, CancellationToken cancellation = default);
        /// <summary>Imports the unchanged reviewed cloud copy atomically to its local slot; gameplay Load remains a separate action.</summary>
        /// <param name="profile">Unchanged reviewed profile.</param>
        /// <param name="participants">Current pure validation providers.</param>
        /// <param name="review">Explicitly approved download and local replacement.</param>
        /// <param name="cancellation">Cancels before the local atomic commit.</param>
        /// <returns>A committed local import with normal backup preservation, or a non-mutating failure.</returns>
        Task<SaveCloudResult> ImportReviewedAsync(SaveProfile profile, IReadOnlyList<ISaveParticipant> participants, SaveCloudReview review, CancellationToken cancellation = default);
    }
}
