// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Versioned complete gameplay slot, shared by local files and optional cloud transfer.</summary>
    [Serializable]
    internal sealed class SaveEnvelope
    {
        public int formatVersion = 1;
        public string profileId, slotId, savedUtc, progress, sessionId;
        public bool cheatsEnabled;
        public SavePart[] parts;
        internal SaveMetadata Metadata => new SaveMetadata(progress, sessionId, cheatsEnabled, DateTime.Parse(savedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

        /// <summary>Indexes this snapshot's participant identities without modifying its serialized order.</summary>
        /// <param name="indexed">The participant payloads keyed by exact storage identity.</param>
        /// <returns>Whether every part supplied a unique identity.</returns>
        internal bool TryIndexParts(out Dictionary<string, SavePart> indexed)
        {
            indexed = new Dictionary<string, SavePart>(parts.Length, StringComparer.Ordinal);
            foreach (var part in parts)
                if (part?.id == null || !indexed.TryAdd(part.id, part)) return false;
            return true;
        }
    }

    /// <summary>One versioned participant payload inside a complete slot.</summary>
    [Serializable]
    internal sealed class SavePart { public string id, data; public int version; }

    /// <summary>Bounded worker-thread file operations; no gameplay provider or Unity object is accessed here.</summary>
    internal sealed class FileSaveStore
    {
        private const int ChecksumLength = 32;
        private static readonly byte[] _magic = Encoding.ASCII.GetBytes("GFGSAVE1");
        private static readonly int ChecksumOffset = _magic.Length + sizeof(int);
        private static readonly int HeaderLength = ChecksumOffset + ChecksumLength;
        private static readonly UTF8Encoding _utf8 = new UTF8Encoding(false, true);
        private readonly string _root;
        private readonly Action _beforeCommit;
        /// <summary>Creates a store rooted in an absolute local directory.</summary>
        /// <param name="root">The absolute save storage directory.</param>
        /// <param name="beforeCommit">An optional callback immediately before the protected commit.</param>
        internal FileSaveStore(string root, Action beforeCommit = null)
        { if (string.IsNullOrEmpty(root) || !Path.IsPathRooted(root)) throw new ArgumentException("An absolute local storage root is required."); _root = Path.GetFullPath(root); _beforeCommit = beforeCommit; Guard(_root); }

        /// <summary>Reads the requested primary or backup envelope without touching gameplay.</summary>
        /// <param name="policy">The validated profile storage policy.</param>
        /// <param name="slot">The requested slot ID.</param>
        /// <param name="source">The explicit primary or backup selection.</param>
        /// <param name="token">Cancellation for file reading and validation.</param>
        /// <returns>The fully validated save envelope.</returns>
        internal SaveEnvelope Read(SavePolicy policy, string slot, SAVE_SOURCE source, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Decode(PathFor(policy, slot, source == SAVE_SOURCE.BACKUP ? ".backup" : ".save"), policy, slot, token);
        }

        /// <summary>Writes a complete verified slot under the profile lock while preserving the previous primary as a backup.</summary>
        /// <param name="policy">The validated profile storage policy.</param>
        /// <param name="envelope">The complete new slot data.</param>
        /// <param name="token">Cancellation before the protected commit.</param>
        /// <param name="commit">The lifetime-aware action that performs the final replacement.</param>
        /// <param name="expectedRevision">An optional reviewed local revision, including reviewed absence.</param>
        /// <returns>Metadata for the committed primary.</returns>
        internal SaveMetadata Write(SavePolicy policy, SaveEnvelope envelope, CancellationToken token, Action<Action> commit, string expectedRevision = null)
        {
            string path = PathFor(policy, envelope.slotId, ".save"), backup = PathFor(policy, envelope.slotId, ".backup");
            string directory = Path.GetDirectoryName(path);
            token.ThrowIfCancellationRequested(); Guard(directory); Directory.CreateDirectory(directory); Guard(directory);
            string lockPath = Path.Combine(directory, "profile.lock"); Guard(lockPath);
            using (var ownership = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                token.ThrowIfCancellationRequested(); Guard(path); Guard(backup);
                CheckRevision(policy, envelope.slotId, expectedRevision, token);
                byte[] bytes = null;
                if (File.Exists(path))
                {
                    SaveEnvelope old = Decode(path, policy, envelope.slotId, token, ref bytes);
                    if (old.parts.Length != envelope.parts.Length || !envelope.TryIndexParts(out var replacement) ||
                        old.parts.Any(part => !replacement.TryGetValue(part.id, out var next) || next.version < part.version))
                        throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, "Existing participant data is newer or belongs to a different provider set. Choose a new slot; existing bytes were retained.");
                }
                else if (Directory.EnumerateFiles(directory, "*.save", SearchOption.TopDirectoryOnly).Take(129).Count() >= policy.MaximumSlots)
                    throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "The profile's named-slot limit is reached. Select an existing slot or deliberately author a higher bound.");

                int byteCount = Encode(envelope, policy.MaximumBytes, ref bytes);
                string temporary = Path.Combine(directory, envelope.slotId + "." + Guid.NewGuid().ToString("N") + ".tmp"); Guard(temporary);
                bool created = false;
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
                    { created = true; token.ThrowIfCancellationRequested(); stream.Write(bytes, 0, byteCount); stream.Flush(true); }
                    // Serialization is complete. Use its buffer to read and validate the bytes actually on disk.
                    Decode(temporary, policy, envelope.slotId, token, ref bytes);
                    _beforeCommit?.Invoke();
                    commit(() =>
                    {
                        token.ThrowIfCancellationRequested(); Guard(path); Guard(backup); Guard(temporary);
                        CheckRevision(policy, envelope.slotId, expectedRevision, token);
                        // File.Replace is the supported Windows atomic replacement boundary. No delete/move fallback is safe.
                        if (File.Exists(path)) File.Replace(temporary, path, backup, true);
                        else File.Move(temporary, path);
                    });
                    return envelope.Metadata;
                }
                finally
                {
                    // Only the regular temporary file created by this operation is eligible for cleanup.
                    if (created && File.Exists(temporary)) { Guard(temporary); File.Delete(temporary); }
                }
            }
        }

        /// <summary>Inspects the bounded list of primary slots and reports usable metadata or an individual failure.</summary>
        /// <param name="policy">The profile whose primary files are inspected.</param>
        /// <param name="token">Cancellation for slot inspection.</param>
        /// <returns>Primary slots in ordinal filename order with any backup presence.</returns>
        internal IReadOnlyList<SaveSlotInfo> List(SavePolicy policy, CancellationToken token)
        {
            string directory = Path.Combine(_root, policy.Id); Guard(directory);
            if (!Directory.Exists(directory)) return Array.Empty<SaveSlotInfo>();
            var paths = Directory.EnumerateFiles(directory, "*.save", SearchOption.TopDirectoryOnly).Take(129).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            if (paths.Length > 128) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "More than 128 primary files exist. Inspect storage manually; no files were removed.");
            var slots = new List<SaveSlotInfo>(paths.Length);
            byte[] readBuffer = null;
            // ComputeHash resets its state after each file, including a completed checksum mismatch.
            using var checksum = paths.Length > 1 ? SHA256.Create() : null;
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested(); string id = Path.GetFileNameWithoutExtension(path);
                bool hasBackup = false;
                try
                {
                    if (!SaveProfile.ValidId(id)) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Filename is not a supported slot ID.");
                    string backup = Path.Combine(directory, id + ".backup"); Guard(backup);
                    hasBackup = File.Exists(backup);
                    var envelope = Decode(path, policy, id, token, ref readBuffer, checksum);
                    slots.Add(new SaveSlotInfo(id, SAVE_STATUS.SUCCEEDED, "Valid primary save.", envelope.Metadata, hasBackup));
                }
                catch (SaveFailure error) { slots.Add(new SaveSlotInfo(id, error.Status, error.Message, null, hasBackup)); }
                catch (IOException error) { slots.Add(new SaveSlotInfo(id, SAVE_STATUS.IO_FAILED, error.Message, null, hasBackup)); }
            }
            return slots.AsReadOnly();
        }

        /// <summary>Builds the absolute path for a valid slot and verifies storage path safety.</summary>
        /// <param name="policy">The validated profile storage policy.</param>
        /// <param name="slot">The slot ID to use as the filename.</param>
        /// <param name="suffix">The supported save or backup filename suffix.</param>
        /// <returns>A guarded absolute path.</returns>
        private string PathFor(SavePolicy policy, string slot, string suffix)
        {
            if (!SaveProfile.ValidId(slot)) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Slot ID must use lowercase snake_case, at most 48 characters, excluding Windows device names.");
            string path = Path.Combine(_root, policy.Id, slot + suffix); Guard(path); return path;
        }

        /// <summary>Encodes a complete envelope with its format header and gameplay checksum.</summary>
        /// <param name="envelope">The durable slot snapshot.</param>
        /// <param name="maximumBytes">The inclusive size limit for the encoded file.</param>
        /// <returns>New serialized file bytes.</returns>
        internal static byte[] Encode(SaveEnvelope envelope, int maximumBytes)
        {
            byte[] bytes = null;
            Encode(envelope, maximumBytes, ref bytes);
            return bytes;
        }

        /// <summary>Encodes the save into operation-owned storage and returns its exact file length.</summary>
        /// <param name="envelope">The durable slot snapshot.</param>
        /// <param name="maximumBytes">The inclusive size limit for the encoded file.</param>
        /// <param name="bytes">Reusable storage, allocated only when its capacity is insufficient.</param>
        /// <returns>The number of bytes to write, excluding any unused buffer capacity.</returns>
        private static int Encode(SaveEnvelope envelope, int maximumBytes, ref byte[] bytes)
        {
            string json = JsonUtility.ToJson(envelope);
            int payloadLength = _utf8.GetByteCount(json);
            if (maximumBytes < HeaderLength || payloadLength > maximumBytes - HeaderLength)
                throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Captured data exceeds Maximum Bytes; the previous save was retained.");

            // Encode after the existing header, then write its checksum and length over the reserved bytes.
            int byteCount = HeaderLength + payloadLength;
            if (bytes == null || bytes.Length < byteCount) bytes = new byte[byteCount];
            _utf8.GetBytes(json, 0, json.Length, bytes, HeaderLength);
            var header = bytes.AsSpan(0, HeaderLength);
            _magic.AsSpan().CopyTo(header);
            BinaryPrimitives.WriteInt32LittleEndian(header.Slice(_magic.Length, sizeof(int)), payloadLength);
            using var hash = SHA256.Create();
            hash.ComputeHash(bytes, HeaderLength, payloadLength).AsSpan().CopyTo(header.Slice(ChecksumOffset, ChecksumLength));
            return byteCount;
        }

        /// <summary>Reads a guarded local file into an owned buffer and validates the complete envelope.</summary>
        /// <param name="path">The absolute slot file path.</param>
        /// <param name="policy">The expected profile and byte limit.</param>
        /// <param name="slot">The expected slot ID.</param>
        /// <param name="token">Cancellation for reading and validation.</param>
        /// <returns>The validated slot envelope.</returns>
        private static SaveEnvelope Decode(string path, SavePolicy policy, string slot, CancellationToken token)
        {
            byte[] readBuffer = null;
            return Decode(path, policy, slot, token, ref readBuffer);
        }

        /// <summary>Reads a guarded file through the current operation's scratch buffer.</summary>
        /// <param name="path">The absolute slot file path.</param>
        /// <param name="policy">The expected profile and byte limit.</param>
        /// <param name="slot">The expected slot ID.</param>
        /// <param name="token">Cancellation for reading and validation.</param>
        /// <param name="readBuffer">Storage retained only within the caller's operation.</param>
        /// <param name="checksum">An optional SHA-256 instance owned by the current file operation.</param>
        /// <returns>The validated slot envelope.</returns>
        private static SaveEnvelope Decode(string path, SavePolicy policy, string slot, CancellationToken token, ref byte[] readBuffer,
            SHA256 checksum = null)
        {
            Guard(path);
            if (!File.Exists(path)) throw new SaveFailure(SAVE_STATUS.NOT_FOUND, "The selected save file does not exist.");
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long length = stream.Length;
            if (length < HeaderLength || length > policy.MaximumBytes)
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save length is invalid or exceeds the authored bound; bytes were retained.");

            int byteCount = (int)length;
            if (readBuffer == null)
            {
                readBuffer = new byte[byteCount];
            }
            else if (readBuffer.Length < byteCount)
            {
                int growth = Math.Min(readBuffer.Length, policy.MaximumBytes - readBuffer.Length);
                readBuffer = new byte[Math.Max(byteCount, readBuffer.Length + growth)];
            }

            int offset = 0;
            while (offset < byteCount)
            {
                token.ThrowIfCancellationRequested();
                int read = stream.Read(readBuffer, offset, byteCount - offset);
                if (read == 0) throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save was truncated during reading.");
                offset += read;
            }

            return DecodeBuffer(readBuffer, byteCount, policy, slot, token, ownsBuffer: true, checksum: checksum);
        }

        /// <summary>Checks an expected local revision under the cooperative profile lock, including reviewed absence.</summary>
        internal void CheckRevision(SavePolicy policy, string slot, string expected, CancellationToken token)
        {
            if (expected == null) return;
            string current = Revision(policy, slot, token);
            if (current != expected) throw new SaveFailure(SAVE_STATUS.CONFLICT, "Local slot changed since review. Review both copies again; no overwrite occurred.");
        }

        /// <summary>Returns a content identity or a missing sentinel without resetting corrupt or newer files.</summary>
        internal string Revision(SavePolicy policy, string slot, CancellationToken token)
        {
            string path = PathFor(policy, slot, ".save");
            if (!File.Exists(path)) return "missing";
            byte[] buffer = null;
            var envelope = Decode(path, policy, slot, token, ref buffer);
            int byteCount = Encode(envelope, policy.MaximumBytes, ref buffer);
            return Hash(buffer, byteCount);
        }

        /// <summary>Hashes complete bytes for review comparisons, never as authentication.</summary>
        internal static string Hash(byte[] bytes) => Hash(bytes, bytes?.Length ?? 0);

        /// <summary>Hashes only the canonical save bytes in a buffer that may have spare capacity.</summary>
        /// <param name="bytes">The operation-owned byte buffer.</param>
        /// <param name="byteCount">The exact number of bytes to include in the revision.</param>
        /// <returns>The lowercase hexadecimal revision.</returns>
        private static string Hash(byte[] bytes, int byteCount)
        { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes, 0, byteCount)).Replace("-", "").ToLowerInvariant(); }

        /// <summary>Validates complete bounded slot bytes without writing files or touching gameplay.</summary>
        internal static SaveEnvelope DecodeBytes(byte[] bytes, SavePolicy policy, string slot, CancellationToken token)
            => DecodeBuffer(bytes, bytes?.Length ?? 0, policy, slot, token, ownsBuffer: false);

        /// <summary>Validates a bounded gameplay envelope and decodes its UTF-8 payload.</summary>
        /// <param name="bytes">The buffer containing the serialized save.</param>
        /// <param name="byteCount">The exact file length, independent of the buffer's spare capacity.</param>
        /// <param name="policy">The validated profile that bounds the payload.</param>
        /// <param name="slot">The requested slot identity.</param>
        /// <param name="token">Cancellation for validation and decoding.</param>
        /// <param name="ownsBuffer">Whether the file store exclusively owns the input buffer.</param>
        /// <param name="checksum">An optional SHA-256 instance owned by the current file operation.</param>
        /// <returns>The validated envelope for the requested profile and slot.</returns>
        private static SaveEnvelope DecodeBuffer(byte[] bytes, int byteCount, SavePolicy policy, string slot, CancellationToken token,
            bool ownsBuffer, SHA256 checksum = null)
        {
            if (bytes == null || byteCount < HeaderLength || byteCount > bytes.Length || byteCount > policy.MaximumBytes)
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save length is invalid or exceeds the authored bound; bytes were retained.");
            var header = bytes.AsSpan(0, HeaderLength);
            if (!header.Slice(0, _magic.Length).SequenceEqual(_magic))
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save header is invalid; bytes were retained.");
            int length = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(_magic.Length, sizeof(int)));
            if (length != byteCount - HeaderLength)
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save payload is truncated or has trailing bytes; bytes were retained.");
            token.ThrowIfCancellationRequested();

            // Capture the checksum and snapshot provider-owned payloads before validation.
            Span<byte> expected = stackalloc byte[ChecksumLength];
            header.Slice(ChecksumOffset, ChecksumLength).CopyTo(expected);
            int payloadOffset = ownsBuffer ? HeaderLength : 0;
            byte[] payload = ownsBuffer ? bytes : bytes.AsSpan(HeaderLength, length).ToArray();
            using (var ownedChecksum = checksum == null ? SHA256.Create() : null)
                if (!(checksum ?? ownedChecksum).ComputeHash(payload, payloadOffset, length).AsSpan().SequenceEqual(expected))
                    throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save checksum differs; use an explicit backup load or another slot.");
            SaveEnvelope envelope;
            try { envelope = JsonUtility.FromJson<SaveEnvelope>(_utf8.GetString(payload, payloadOffset, length)); }
            catch (Exception error) when (error is ArgumentException || error is DecoderFallbackException) { throw new SaveFailure(SAVE_STATUS.CORRUPT, "Invalid save payload: " + error.Message); }
            if (envelope == null) throw new SaveFailure(SAVE_STATUS.CORRUPT, "The save has no envelope.");
            if (envelope.formatVersion != 1) throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, "Unsupported gameplay envelope version " + envelope.formatVersion + "; bytes were retained.");
            if (envelope.profileId != policy.Id || envelope.slotId != slot || envelope.progress == null || envelope.progress.Length > 2000 || envelope.sessionId == null || envelope.sessionId.Length > 128 ||
                !DateTime.TryParse(envelope.savedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) || time.Kind != DateTimeKind.Utc ||
                !ValidParts(envelope.parts))
                throw new SaveFailure(SAVE_STATUS.CORRUPT, "Save identities, metadata or participant declarations are invalid; bytes were retained.");
            token.ThrowIfCancellationRequested(); return envelope;
        }

        /// <summary>Checks bounded participant declarations and duplicate IDs in serialized order.</summary>
        /// <param name="parts">The participant records from the stored envelope.</param>
        /// <returns>True when every participant record is valid and unique.</returns>
        private static bool ValidParts(SavePart[] parts)
        {
            if (parts == null || parts.Length == 0 || parts.Length > 128) return false;
            // A single valid participant cannot duplicate another identity.
            var identities = parts.Length > 1 ? new HashSet<string>(parts.Length, StringComparer.Ordinal) : null;
            foreach (var part in parts)
            {
                if (part == null || !SaveProfile.ValidId(part.id) || part.version < 1 || part.data == null ||
                    (identities != null && !identities.Add(part.id)))
                    return false;
            }
            return true;
        }

        /// <summary>Refuses excessive paths and any linked component of the save path.</summary>
        /// <param name="path">The file or directory path to inspect.</param>
        private static void Guard(string path)
        {
            string absolute = Path.GetFullPath(path);
            if (absolute.Length >= 260) throw new IOException("Save path exceeds the supported Windows path bound: " + absolute);
            for (string current = absolute; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                try { if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Save storage contains a symbolic link or junction: " + current); }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }
    }
}
