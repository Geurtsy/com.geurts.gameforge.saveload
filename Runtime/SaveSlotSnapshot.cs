// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Immutable reviewed local or remote gameplay envelope. Contains only one explicit profile and slot.</summary>
    public sealed class SaveSlotSnapshot
    {
        private readonly byte[] _bytes;
        private readonly Dictionary<string, int> _schemas;
        public string ProfileId { get; }
        public string SlotId { get; }
        public string Checksum { get; }
        public SaveMetadata Metadata { get; }
        public string SchemaSummary => string.Join(", ", _schemas.OrderBy(part => part.Key, StringComparer.Ordinal).Select(part => part.Key + " v" + part.Value));
        public int Length => _bytes.Length;
        public byte[] Bytes => (byte[])_bytes.Clone();
        /// <summary>Retains validated complete bytes with corruption and identity evidence.</summary>
        internal SaveSlotSnapshot(byte[] bytes, SaveEnvelope envelope)
        { _bytes = (byte[])bytes.Clone(); _schemas = envelope.parts.ToDictionary(part => part.id, part => part.version, StringComparer.Ordinal); ProfileId = envelope.profileId; SlotId = envelope.slotId; Metadata = envelope.Metadata; Checksum = Hash(bytes); }
        /// <summary>Applies the ordinary persistence writer's same-participant, no-schema-downgrade rule to cloud replacement.</summary>
        internal bool CanReplace(SaveSlotSnapshot existing) => existing == null || _schemas.Count == existing._schemas.Count && existing._schemas.All(part => _schemas.TryGetValue(part.Key, out int version) && version >= part.Value);
        /// <summary>Hashes actual envelope bytes, including the header and original JSON representation.</summary>
        internal static string Hash(byte[] bytes)
        { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    }

    internal sealed partial class FileSaveStore
    {
        /// <summary>Reads one bounded file once, validates it and freezes exactly those bytes for review.</summary>
        internal SaveSlotSnapshot Snapshot(SavePolicy policy, string slot, CancellationToken token)
        {
            string path = PathFor(policy, slot, ".save"); Guard(path);
            if (!File.Exists(path)) throw new SaveFailure(SAVE_STATUS.NOT_FOUND, "No local primary save exists for this slot.");
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 44 || stream.Length > policy.MaximumBytes) throw new SaveFailure(SAVE_STATUS.CORRUPT, "Local save length exceeds the reviewed profile bound.");
                byte[] bytes = new byte[(int)stream.Length]; int offset = 0;
                while (offset < bytes.Length) { token.ThrowIfCancellationRequested(); int count = stream.Read(bytes, offset, bytes.Length - offset); if (count == 0) throw new IOException("Save ended during review."); offset += count; }
                return ValidateSnapshot(policy, slot, bytes, token);
            }
        }

        /// <summary>Validates remote bytes against the same local envelope, profile and exact participant-set contract.</summary>
        internal static SaveSlotSnapshot ValidateSnapshot(SavePolicy policy, string slot, byte[] bytes, CancellationToken token)
        {
            if (!SaveProfile.ValidId(slot) || bytes == null || bytes.Length < 44 || bytes.Length > policy.MaximumBytes)
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Supply a complete bounded save envelope for this exact slot.");
            using (var stream = new MemoryStream(bytes, false))
            {
                var envelope = DecodeStream(stream, policy, slot, token);
                if (envelope.parts.Length != policy.Participants.Length || envelope.parts.Any(part => !policy.Participants.Contains(part.id, StringComparer.Ordinal)))
                    throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, "Cloud participant set differs from the authored profile. No file or gameplay was changed.");
                return new SaveSlotSnapshot(bytes, envelope);
            }
        }

        /// <summary>Rechecks reviewed local content under the cooperative profile lock, immediately before atomic commit.</summary>
        private static void CheckReviewedFile(string path, SavePolicy policy, string slot, string expectedChecksum, CancellationToken token)
        {
            Guard(path); token.ThrowIfCancellationRequested();
            if (!File.Exists(path)) { if (expectedChecksum == null) return; throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "The reviewed local save disappeared. Review again; no import occurred."); }
            if (expectedChecksum == null) throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "A local save appeared after review. It was preserved.");
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 44 || stream.Length > policy.MaximumBytes) throw new SaveFailure(SAVE_STATUS.CORRUPT, "The local save changed to an invalid length after review.");
                using (var hash = SHA256.Create())
                { string checksum = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); if (checksum != expectedChecksum) throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "The local save changed after review. Review both copies again; no import occurred."); }
            }
        }

        /// <summary>Imports a validated envelope through the ordinary backup-preserving atomic writer and reviewed local precondition.</summary>
        internal SaveMetadata Import(SavePolicy policy, string slot, SaveSlotSnapshot incoming, SaveSlotSnapshot expectedLocal, CancellationToken token, Action<Action> commit)
        {
            byte[] bytes = incoming.Bytes;
            using (var stream = new MemoryStream(bytes, false))
                return Write(policy, DecodeStream(stream, policy, slot, token), token, commit, true, expectedLocal?.Checksum, bytes);
        }
    }

    public sealed partial class SaveLoadService
    {
        /// <summary>Reads one explicit slot through the same serialization and lifetime gate as local saving.</summary>
        internal Task<SaveResult> ReadSnapshot(SaveProfile profile, string slot, CancellationToken cancellation)
            => Run(cancellation, async token => { var policy = Policy(profile); var snapshot = await Io(() => _store.Snapshot(policy, slot, token), token); return new SaveResult(SAVE_STATUS.SUCCEEDED, "Local slot reviewed; no data changed.", snapshot.Metadata, snapshot: snapshot); });
        /// <summary>Validates supplied cloud data without changing local files or restoring gameplay.</summary>
        internal SaveSlotSnapshot ValidateSnapshot(SaveProfile profile, string slot, byte[] bytes)
        { EnsureThread(); EnsureAvailable(); return FileSaveStore.ValidateSnapshot(Policy(profile), slot, bytes, CancellationToken.None); }
        /// <summary>Imports only the reviewed envelope if the exact local primary still matches, retaining the old primary as backup.</summary>
        internal Task<SaveResult> ImportSnapshot(SaveProfile profile, string slot, SaveSlotSnapshot incoming, SaveSlotSnapshot expectedLocal, CancellationToken cancellation)
            => Run(cancellation, async token =>
            {
                var policy = Policy(profile); CheckAuthority(policy);
                if (incoming == null || incoming.ProfileId != policy.Id || incoming.SlotId != slot || expectedLocal != null && (expectedLocal.ProfileId != policy.Id || expectedLocal.SlotId != slot))
                    throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Review belongs to a different profile or slot.");
                FileSaveStore.ValidateSnapshot(policy, slot, incoming.Bytes, token);
                var metadata = await Io(() => _store.Import(policy, slot, incoming, expectedLocal, token, action => Commit(token, action)), token);
                return new SaveResult(SAVE_STATUS.SUCCEEDED, "Reviewed cloud save imported locally; previous primary retained as backup. Gameplay was not restored. Use ordinary Load after game-owned targets are ready.", metadata);
            });
    }
}
