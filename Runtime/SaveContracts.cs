// IMPORTANT: Follow the active Geurts technical, code, naming, authoring and folder techniques.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Actual operation outcomes; a partial restore requires game-owned recovery.</summary>
    public enum SAVE_STATUS { SUCCEEDED, CANCELLED, BUSY, UNAVAILABLE, INVALID_REQUEST, NOT_FOUND, CORRUPT, UNSUPPORTED_VERSION, PROVIDER_FAILED, RESTORE_FAILED, PARTIAL, IO_FAILED, POLICY_DENIED, CONFLICT }

    /// <summary>Selects the primary save or an explicitly requested previous successful save.</summary>
    public enum SAVE_SOURCE { PRIMARY, BACKUP }

    /// <summary>Game-owned state with a stable identity and positive schema version. Calls occur on Unity's main thread.</summary>
    public interface ISaveParticipant
    {
        string Id { get; }
        int SchemaVersion { get; }
        /// <summary>Captures bounded text data without changing gameplay. The provider owns its data format.</summary>
        /// <returns>A complete non-null representation of this participant's state.</returns>
        string Capture();
        /// <summary>Validates migrated data and captures rollback state without applying gameplay changes.</summary>
        /// <param name="data">Data in this provider's current schema, after explicit migrations.</param>
        /// <returns>A reversible step, or an exception explaining why restoration is unsafe.</returns>
        ISaveRestoreStep PrepareRestore(string data);
    }

    /// <summary>One prepared gameplay mutation. Rollback must handle an Apply call that failed partway through.</summary>
    public interface ISaveRestoreStep
    {
        /// <summary>Applies the previously validated state; never changes scenes or starts an implicit session.</summary>
        void Apply();
        /// <summary>Restores captured prior state, including after a partially failed Apply.</summary>
        void Rollback();
    }

    /// <summary>An explicitly registered, pure game-owned migration. No file is rewritten during load.</summary>
    public interface ISaveMigration
    {
        string ParticipantId { get; }
        int FromVersion { get; }
        int ToVersion { get; }
        /// <summary>Transforms older participant data without changing gameplay or other participants.</summary>
        /// <param name="data">Complete source-version data.</param>
        /// <returns>Complete destination-version data, retained in memory until a later explicit save.</returns>
        string Migrate(string data);
    }

    /// <summary>Immutable game-owned progress information and retained cheat provenance.</summary>
    public sealed class SaveMetadata
    {
        public string Progress { get; }
        public string SessionId { get; }
        public bool CheatsEnabled { get; }
        public DateTime SavedUtc { get; }
        /// <summary>Creates progress data without acquiring a session or touching storage.</summary>
        /// <param name="progress">Game-owned display text, limited to 2000 characters.</param>
        /// <param name="sessionId">Explicit game session identity; empty when no session was supplied.</param>
        /// <param name="cheatsEnabled">Known cheat provenance; capture never clears an existing true flag.</param>
        /// <param name="savedUtc">Recorded UTC save time; the service supplies this during capture.</param>
        public SaveMetadata(string progress = "", string sessionId = "", bool cheatsEnabled = false, DateTime savedUtc = default)
        { Progress = progress ?? ""; SessionId = sessionId ?? ""; CheatsEnabled = cheatsEnabled; SavedUtc = savedUtc; }
    }

    /// <summary>Read-only slot inspection, including corruption and unsupported versions without hiding those files.</summary>
    public sealed class SaveSlotInfo
    {
        public string Id { get; }
        public SAVE_STATUS Status { get; }
        public string Message { get; }
        public SaveMetadata Metadata { get; }
        public bool HasBackup { get; }
        /// <summary>Creates one read-only slot inspection result.</summary>
        /// <param name="id">The slot ID from the filename.</param>
        /// <param name="status">The recorded inspection outcome.</param>
        /// <param name="message">An explanation for the outcome.</param>
        /// <param name="metadata">Metadata when the primary could be decoded.</param>
        /// <param name="hasBackup">Whether a separate backup file is present.</param>
        internal SaveSlotInfo(string id, SAVE_STATUS status, string message, SaveMetadata metadata, bool hasBackup)
        { Id = id; Status = status; Message = message; Metadata = metadata; HasBackup = hasBackup; }
    }

    /// <summary>Frozen result independent of optional logging. Success means a committed write or completed restore.</summary>
    public sealed class SaveResult
    {
        public SAVE_STATUS Status { get; }
        public string Message { get; }
        public SaveMetadata Metadata { get; }
        public ReadOnlyCollection<SaveSlotInfo> Slots { get; }
        public bool Succeeded => Status == SAVE_STATUS.SUCCEEDED;
        /// <summary>Creates the result of a local persistence operation.</summary>
        /// <param name="status">The typed result of the operation.</param>
        /// <param name="message">The explanation returned to callers.</param>
        /// <param name="metadata">Optional metadata for the affected slot.</param>
        /// <param name="slots">Optional inspected slot results.</param>
        internal SaveResult(SAVE_STATUS status, string message, SaveMetadata metadata = null, IEnumerable<SaveSlotInfo> slots = null)
        { Status = status; Message = message; Metadata = metadata; Slots = new List<SaveSlotInfo>(slots ?? Array.Empty<SaveSlotInfo>()).AsReadOnly(); }
    }

    /// <summary>God-owned local persistence capability. Explicit calls only; shutdown cancels and drains owned file work.</summary>
    public interface ISaveLoadService
    {
        bool Available { get; }
        /// <summary>Captures the exact authored participant set and atomically commits one named slot.</summary>
        /// <param name="profile">Authored storage identity, required participant IDs and limits.</param>
        /// <param name="slotId">Lowercase snake_case identity within this profile.</param>
        /// <param name="participants">Explicit game-owned providers; no project-wide discovery occurs.</param>
        /// <param name="metadata">Game progress and any independently known provenance.</param>
        /// <param name="cancellation">Cancels before commit; committed data remains a successful save.</param>
        /// <returns>A truthful write result; previous valid data is preserved on pre-commit failure.</returns>
        Task<SaveResult> SaveAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, SaveMetadata metadata = null, CancellationToken cancellation = default);
        /// <summary>Reads, migrates and prepares all participants before applying a reversible restore.</summary>
        /// <param name="profile">Explicit authored load and cheat policy.</param>
        /// <param name="slotId">Exact slot identity.</param>
        /// <param name="participants">Exact game-owned restore targets.</param>
        /// <param name="source">Primary by default; backup is an explicit recovery choice.</param>
        /// <param name="cancellation">Cancels reads/preparation and rolls back a interrupted restore.</param>
        /// <returns>Completed, failed, or partial restoration with retained metadata.</returns>
        Task<SaveResult> LoadAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, SAVE_SOURCE source = SAVE_SOURCE.PRIMARY, CancellationToken cancellation = default);
        /// <summary>Inspects bounded local slots without creating directories or changing gameplay.</summary>
        /// <param name="profile">Exact profile identity and read limit.</param>
        /// <param name="cancellation">Cancels the read-only inventory.</param>
        /// <returns>Per-slot outcomes, including malformed files.</returns>
        Task<SaveResult> ListAsync(SaveProfile profile, CancellationToken cancellation = default);
        /// <summary>Registers one explicit forward migration until its owner disposes the returned token.</summary>
        /// <param name="migration">Pure participant migration with a unique source version.</param>
        /// <returns>The owner's lifetime token; stopping Save and Load also withdraws the migration.</returns>
        IDisposable RegisterMigration(ISaveMigration migration);
        /// <summary>Clears conservatively retained loaded provenance after the game has explicitly ended its gameplay session.</summary>
        void EndPersistenceSession();
    }
}
