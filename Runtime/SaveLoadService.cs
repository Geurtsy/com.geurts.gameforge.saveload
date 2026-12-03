// IMPORTANT: Follow the active Geurts technical, code, lifecycle, diagnostics and folder techniques.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Local persistence coordinator. Provider callbacks and migration registration belong to the creating Unity thread.</summary>
    public sealed partial class SaveLoadService : ISaveLoadService, IDisposable
    {
        private readonly FileSaveStore _store;
        private readonly Func<IForgeGameplaySession> _session;
        private readonly Func<IForgeAccountCloudStorage> _cloud;
        private readonly Func<ForgePlatformIdentity> _identity;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly object _lifetimeGate = new object();
        private readonly int _threadId = Thread.CurrentThread.ManagedThreadId;
        private readonly Dictionary<(string id, int version), ISaveMigration> _migrations = new Dictionary<(string, int), ISaveMigration>();
        private Task _fileWork;
        private bool _stopped;
        private int _busy;
        private bool _loadedCheats;
        private string _loadedSessionId = "";
        public bool Available { get { lock (_lifetimeGate) return !_stopped; } }
        /// <summary>Creates the persistence owner with optional session and account-qualified cloud providers.</summary>
        /// <param name="root">An absolute local save directory.</param>
        /// <param name="session">Resolves the current gameplay session for provenance checks.</param>
        /// <param name="beforeCommit">An optional callback before the local writer commits.</param>
        /// <param name="cloud">Resolves the current account-qualified cloud provider.</param>
        /// <param name="identity">Resolves the explicitly observed platform identity.</param>
        internal SaveLoadService(string root, Func<IForgeGameplaySession> session = null, Action beforeCommit = null,
            Func<IForgeAccountCloudStorage> cloud = null, Func<ForgePlatformIdentity> identity = null)
        { _store = new FileSaveStore(root, beforeCommit); _session = session; _cloud = cloud; _identity = identity; }

        /// <summary>Captures the profile's exact participants and commits a complete local slot.</summary>
        /// <param name="profile">The authored slot and participant policy.</param>
        /// <param name="slotId">The local slot identity.</param>
        /// <param name="participants">The exact game-owned providers required by the profile.</param>
        /// <param name="metadata">Optional gameplay progress metadata to save.</param>
        /// <param name="cancellation">Cancellation before committing the local file.</param>
        /// <returns>A typed result describing the saved slot or why no new save committed.</returns>
        public Task<SaveResult> SaveAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, SaveMetadata metadata = null, CancellationToken cancellation = default)
            => Run(cancellation, async token =>
            {
                SavePolicy policy = Policy(profile); var providers = Providers(policy, participants); CheckAuthority(policy);
                if (!SaveProfile.ValidId(slotId)) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Choose a valid slot ID.");
                metadata = metadata ?? new SaveMetadata();
                var session = _session?.Invoke(); var flags = session != null && session.Active ? session.CaptureSave() : null;
                if (session != null && session.Active && (flags == null || string.IsNullOrWhiteSpace(flags.SessionId))) throw new SaveFailure(SAVE_STATUS.PROVIDER_FAILED, "The active game-owned session did not supply valid save provenance.");
                string sessionId = flags?.SessionId ?? (metadata.SessionId.Length > 0 ? metadata.SessionId : _loadedSessionId);
                bool cheats = metadata.CheatsEnabled || _loadedCheats || (flags?.CheatsEnabled ?? false) || (session?.CheatsEnabled ?? false) || policy.CheatPolicy == FORGE_CHEAT_POLICY.REQUIRED;
                if (metadata.Progress.Length > 2000 || sessionId.Length > 128) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Progress is limited to 2000 characters and session identity to 128.");
                var parts = new SavePart[providers.Length]; int bytes = 0;
                for (int index = 0; index < providers.Length; index++)
                {
                    var provider = providers[index]; string id = provider.Id; int version = provider.SchemaVersion;
                    token.ThrowIfCancellationRequested(); EnsureAvailable();
                    string data;
                    try { data = provider.Capture(); }
                    catch (Exception error) { throw new SaveFailure(SAVE_STATUS.PROVIDER_FAILED, provider.Id + " capture failed: " + error.Message); }
                    CheckData(data, policy); bytes = checked(bytes + System.Text.Encoding.UTF8.GetByteCount(data));
                    if (bytes > policy.MaximumBytes) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Captured participant data exceeds Maximum Bytes.");
                    if (provider.Id != id || provider.SchemaVersion != version) throw new SaveFailure(SAVE_STATUS.PROVIDER_FAILED, "Provider identity or schema changed during capture.");
                    parts[index] = new SavePart { id = id, version = version, data = data };
                }
                var envelope = new SaveEnvelope { profileId = policy.Id, slotId = slotId, savedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    progress = metadata.Progress, sessionId = sessionId, cheatsEnabled = cheats, parts = parts };
                SaveMetadata saved = await Io(() => _store.Write(policy, envelope, token, action => Commit(token, action)), token);
                return new SaveResult(SAVE_STATUS.SUCCEEDED, "Save committed. The previous successful primary, when present, is retained as the backup.", saved);
            });

        /// <summary>Validates the selected slot, prepares reversible restores and applies them to the exact participants.</summary>
        /// <param name="profile">The authored policy for the loaded slot.</param>
        /// <param name="slotId">The local slot identity.</param>
        /// <param name="participants">The exact game-owned providers required by the profile.</param>
        /// <param name="source">The primary or backup to inspect and load.</param>
        /// <param name="cancellation">Cancellation before or during preparation and restoration.</param>
        /// <returns>A typed restoration outcome.</returns>
        public Task<SaveResult> LoadAsync(SaveProfile profile, string slotId, IReadOnlyList<ISaveParticipant> participants, SAVE_SOURCE source = SAVE_SOURCE.PRIMARY, CancellationToken cancellation = default)
            => Run(cancellation, async token =>
            {
                SavePolicy policy = Policy(profile); var providers = Providers(policy, participants); CheckAuthority(policy);
                if (!Enum.IsDefined(typeof(SAVE_SOURCE), source)) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Choose Primary or Backup explicitly.");
                var versions = providers.Select(provider => provider.SchemaVersion).ToArray();
                // Freeze migration admission before yielding; provider callbacks remain on the caller's Unity context.
                var migrations = new Dictionary<(string, int), ISaveMigration>(_migrations);
                SaveEnvelope envelope = await Io(() => _store.Read(policy, slotId, source, token), token);
                EnsureThread(); token.ThrowIfCancellationRequested(); EnsureAvailable(); CheckAuthority(policy);
                var parts = SavedParts(envelope, policy, "The saved participant set differs from this profile. Use an explicitly compatible profile; no gameplay changed.");
                bool cheats = envelope.cheatsEnabled || _loadedCheats || policy.CheatPolicy == FORGE_CHEAT_POLICY.REQUIRED;
                var session = _session?.Invoke(); cheats |= session?.CheatsEnabled ?? false;
                if (cheats && policy.CheatPolicy == FORGE_CHEAT_POLICY.FORBIDDEN)
                    throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "This profile forbids cheated saves or the current session is already cheated. End the session explicitly before entering a clean game.");
                if (cheats && session != null && !session.Active)
                    throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "Begin or restore the game-owned gameplay session explicitly before loading cheat-enabled state. Slot inspection supplies its saved provenance.");
                var steps = PrepareSteps(parts, policy, providers, versions, migrations, token);
                token.ThrowIfCancellationRequested(); EnsureAvailable(); CheckAuthority(policy);
                // This updates sticky provenance in an already game-owned session; Save and Load never calls Begin, End or Restore.
                if (cheats && session != null && !session.CheatsEnabled)
                { try { session.EnableCheats(); } catch (Exception error) { throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "Gameplay session refused cheat provenance: " + error.Message); } }
                _loadedCheats |= cheats; _loadedSessionId = envelope.sessionId;
                int attempted = -1;
                try
                {
                    for (int i = 0; i < steps.Count; i++)
                    { token.ThrowIfCancellationRequested(); EnsureAvailable(); attempted = i; steps[i].Apply(); token.ThrowIfCancellationRequested(); EnsureAvailable(); }
                }
                catch (Exception error)
                {
                    var failures = new List<string>();
                    for (int i = attempted; i >= 0; i--) try { steps[i].Rollback(); } catch (Exception rollback) { failures.Add(policy.Participants[i] + ": " + rollback.Message); }
                    if (failures.Count > 0) return new SaveResult(SAVE_STATUS.PARTIAL, "Restore failed and some prior state could not be restored. Game-owned recovery is required: " + error.Message + "; " + string.Join("; ", failures), envelope.Metadata);
                    return new SaveResult(error is OperationCanceledException ? SAVE_STATUS.CANCELLED : SAVE_STATUS.RESTORE_FAILED,
                        "Restore did not complete; attempted participant changes were rolled back. Cheat provenance remains conservatively retained. " + error.Message, envelope.Metadata);
                }
                return new SaveResult(SAVE_STATUS.SUCCEEDED, source == SAVE_SOURCE.BACKUP ? "Backup state restored explicitly. Save to a new slot if the primary is corrupt; all source files were retained." : "Gameplay restored. Migrations ran in memory; no save file was rewritten.",
                    new SaveMetadata(envelope.progress, envelope.sessionId, cheats, envelope.Metadata.SavedUtc));
            });

        /// <summary>Reads the profile's local slot information independently of gameplay participants.</summary>
        /// <param name="profile">The authored policy used to validate each slot.</param>
        /// <param name="cancellation">Cancellation for file inspection.</param>
        /// <returns>The typed result and the available slot information.</returns>
        public Task<SaveResult> ListAsync(SaveProfile profile, CancellationToken cancellation = default)
            => Run(cancellation, async token => { SavePolicy policy = Policy(profile); var slots = await Io(() => _store.List(policy, token), token); return new SaveResult(SAVE_STATUS.SUCCEEDED, "Read-only local slot inspection completed.", slots: slots); });

        /// <summary>Registers one validated forward migration for a participant and starting schema.</summary>
        /// <param name="migration">The caller-owned migration implementation.</param>
        /// <returns>A token that removes this registration on the owning thread.</returns>
        public IDisposable RegisterMigration(ISaveMigration migration)
        {
            EnsureThread(); EnsureAvailable();
            if (Volatile.Read(ref _busy) != 0) throw new InvalidOperationException("Finish or cancel the active operation before changing migrations.");
            if (migration == null || !SaveProfile.ValidId(migration.ParticipantId) || migration.FromVersion < 1 || migration.ToVersion <= migration.FromVersion || _migrations.Count >= 128)
                throw new ArgumentException("A bounded, forward migration with a valid participant ID is required.");
            var key = (migration.ParticipantId, migration.FromVersion);
            if (_migrations.ContainsKey(key)) throw new InvalidOperationException("A migration from this participant schema is already registered.");
            _migrations.Add(key, migration); return new MigrationToken(() => { EnsureThread(); if (_migrations.TryGetValue(key, out var current) && ReferenceEquals(current, migration)) _migrations.Remove(key); });
        }

        /// <summary>Clears loaded gameplay provenance after the caller ends the prior gameplay session and persistence is idle.</summary>
        public void EndPersistenceSession()
        {
            EnsureThread(); EnsureAvailable();
            if (Volatile.Read(ref _busy) != 0 || (_session?.Invoke()?.Active ?? false)) throw new InvalidOperationException("Finish persistence work and explicitly end the game-owned session before clearing loaded provenance.");
            _loadedCheats = false; _loadedSessionId = "";
        }

        /// <summary>Withdraws availability, cancels uncommitted work and drains the current file worker without waiting on Unity continuations.</summary>
        public void Dispose()
        {
            Task pending;
            lock (_lifetimeGate) { if (_stopped) return; _stopped = true; _lifetime.Cancel(); pending = _fileWork; }
            if (pending != null) try { pending.GetAwaiter().GetResult(); } catch (Exception) { /* The operation retains its typed failure; shutdown still drains the worker. */ }
            _migrations.Clear(); _lifetime.Dispose();
        }

        /// <summary>Runs pure migrations and prepares every reversible participant before any gameplay mutation.</summary>
        private List<ISaveRestoreStep> PrepareSteps(Dictionary<string, SavePart> parts, SavePolicy policy, ISaveParticipant[] providers, int[] versions,
            Dictionary<(string, int), ISaveMigration> migrations, CancellationToken token)
        {
            var steps = new List<ISaveRestoreStep>(providers.Length);
            for (int index = 0; index < providers.Length; index++)
            {
                token.ThrowIfCancellationRequested(); EnsureAvailable(); var provider = providers[index];
                if (provider.Id != policy.Participants[index] || provider.SchemaVersion != versions[index]) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "A provider identity or version changed during the read. Retry explicitly.");
                var part = parts[policy.Participants[index]]; string data = part.data; int version = part.version;
                if (version > versions[index]) throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, provider.Id + " uses a newer schema. No gameplay changed.");
                while (version < versions[index])
                {
                    token.ThrowIfCancellationRequested();
                    if (!migrations.TryGetValue((provider.Id, version), out var migration) || !_migrations.TryGetValue((provider.Id, version), out var owned) || !ReferenceEquals(owned, migration) ||
                        migration.ParticipantId != provider.Id || migration.FromVersion != version || migration.ToVersion <= version || migration.ToVersion > versions[index])
                        throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, "Register an explicit migration for " + provider.Id + " from schema " + version + ". No gameplay changed.");
                    try { data = migration.Migrate(data); }
                    catch (Exception error) { throw new SaveFailure(SAVE_STATUS.PROVIDER_FAILED, "Migration for " + provider.Id + " failed: " + error.Message); }
                    CheckData(data, policy); version = migration.ToVersion;
                }
                try { steps.Add(provider.PrepareRestore(data) ?? throw new InvalidOperationException("PrepareRestore returned no reversible step.")); }
                catch (Exception error) { throw new SaveFailure(SAVE_STATUS.PROVIDER_FAILED, provider.Id + " rejected restoration: " + error.Message); }
            }
            return steps;
        }

        /// <summary>Admits one operation on the owning thread and translates cancellation or failures into results.</summary>
        /// <param name="cancellation">The caller's cancellation signal.</param>
        /// <param name="operation">The admitted work that receives a lifetime-linked token.</param>
        /// <returns>The typed persistence result.</returns>
        private async Task<SaveResult> Run(CancellationToken cancellation, Func<CancellationToken, Task<SaveResult>> operation)
        {
            if (Thread.CurrentThread.ManagedThreadId != _threadId) return new SaveResult(SAVE_STATUS.INVALID_REQUEST, "Invoke persistence from the creating Unity main thread.");
            if (!Available) return new SaveResult(SAVE_STATUS.UNAVAILABLE, "Save and Load is stopped or disabled. Resolve the current God capability instead of retaining a stale service.");
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return new SaveResult(SAVE_STATUS.BUSY, "A persistence operation is already active. It was not queued.");
            try
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _lifetime.Token))
                { linked.Token.ThrowIfCancellationRequested(); return await operation(linked.Token); }
            }
            catch (OperationCanceledException) { return new SaveResult(SAVE_STATUS.CANCELLED, "Cancelled before completion. No pending operation was retried."); }
            catch (SaveFailure error) { return new SaveResult(error.Status, error.Message); }
            catch (Exception error) { return new SaveResult(SAVE_STATUS.IO_FAILED, error.Message + " Existing save data was not reset."); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        /// <summary>Schedules an owned file operation and tracks it so shutdown can drain it.</summary>
        /// <typeparam name="T">The value returned by the file worker.</typeparam>
        /// <param name="work">The synchronous file work to run off the owning thread.</param>
        /// <param name="token">Cancellation before scheduling or within the supplied work.</param>
        /// <returns>The value returned by the completed worker.</returns>
        private async Task<T> Io<T>(Func<T> work, CancellationToken token)
        {
            Task<T> task;
            lock (_lifetimeGate) { EnsureAvailable(); token.ThrowIfCancellationRequested(); task = Task.Run(work, token); _fileWork = task; }
            try { return await task; }
            finally { lock (_lifetimeGate) if (ReferenceEquals(_fileWork, task)) _fileWork = null; }
        }
        /// <summary>Runs the final file mutation only while the lifetime remains available and uncancelled.</summary>
        /// <param name="token">The operation cancellation signal.</param>
        /// <param name="action">The single final commit action.</param>
        private void Commit(CancellationToken token, Action action)
        { lock (_lifetimeGate) { token.ThrowIfCancellationRequested(); EnsureAvailable(); action(); } }
        /// <summary>Rejects operations requiring Unity's creating thread when called elsewhere.</summary>
        private void EnsureThread() { if (Thread.CurrentThread.ManagedThreadId != _threadId) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Provider restoration requires Unity's main synchronization context."); }
        /// <summary>Cancels work that tries to continue after the service stops.</summary>
        private void EnsureAvailable() { if (_stopped) throw new OperationCanceledException("Save and Load stopped."); }
        /// <summary>Validates and snapshots the authored profile for one persistence operation.</summary>
        /// <param name="profile">The authored save profile.</param>
        /// <returns>The immutable settings required by the operation.</returns>
        private static SavePolicy Policy(SaveProfile profile)
        { if (!profile) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, "Assign a Save Profile."); return profile.Freeze(); }
        /// <summary>Validates the supplied providers against the exact ordered participant list.</summary>
        /// <param name="policy">The validated profile containing the participant IDs.</param>
        /// <param name="participants">The game-owned provider list.</param>
        /// <returns>Providers in the profile's authored order.</returns>
        private static ISaveParticipant[] Providers(SavePolicy policy, IReadOnlyList<ISaveParticipant> participants)
        {
            const string message = "Supply the exact profile participant set, with one valid provider per ID and a positive schema version.";
            if (participants == null || participants.Count != policy.Participants.Length)
                throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, message);

            var byId = new Dictionary<string, ISaveParticipant>(participants.Count, StringComparer.Ordinal);
            foreach (var provider in participants)
            {
                string id = provider?.Id;
                if (!SaveProfile.ValidId(id) || provider.SchemaVersion < 1 || !byId.TryAdd(id, provider))
                    throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, message);
            }

            var ordered = new ISaveParticipant[policy.Participants.Length];
            for (int index = 0; index < ordered.Length; index++)
                if (!byId.TryGetValue(policy.Participants[index], out ordered[index]))
                    throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, message);
            return ordered;
        }

        /// <summary>Validates a stored participant set independently of its serialized order.</summary>
        /// <param name="envelope">The decoded save or cloud slot.</param>
        /// <param name="policy">The profile containing the exact participant set.</param>
        /// <param name="message">The source-specific explanation for an incompatible set.</param>
        /// <returns>Stored payloads indexed by their exact participant identities.</returns>
        private static Dictionary<string, SavePart> SavedParts(SaveEnvelope envelope, SavePolicy policy, string message)
        {
            if (envelope.parts.Length != policy.Participants.Length || !envelope.TryIndexParts(out var parts))
                throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, message);
            foreach (string id in policy.Participants)
                if (!parts.ContainsKey(id)) throw new SaveFailure(SAVE_STATUS.UNSUPPORTED_VERSION, message);
            return parts;
        }
        /// <summary>Requires game-owned host authority for explicitly configured multiplayer saves.</summary>
        /// <param name="policy">The profile whose authority policy applies.</param>
        private static void CheckAuthority(SavePolicy policy)
        { if (policy.Multiplayer && !(ForgeDiagnostics.Network?.HasHostAuthority ?? false)) throw new SaveFailure(SAVE_STATUS.POLICY_DENIED, "An explicitly configured multiplayer profile requires game-owned host/server authority. Save and Load does not replicate state."); }
        /// <summary>Checks the captured or migrated participant data against the authored byte bound.</summary>
        /// <param name="data">The participant data to inspect.</param>
        /// <param name="policy">The save profile containing the byte limit.</param>
        private static void CheckData(string data, SavePolicy policy)
        { if (data == null || data.Length > policy.MaximumBytes || System.Text.Encoding.UTF8.GetByteCount(data) > policy.MaximumBytes) throw new SaveFailure(SAVE_STATUS.PROVIDER_FAILED, "Participant data is null or exceeds the profile's bounded size."); }
        /// <summary>Owns the lifetime of one registered migration.</summary>
        private sealed class MigrationToken : IDisposable
        {
            private Action _release;
            /// <summary>Creates a token with the callback that removes one owned migration.</summary>
            /// <param name="release">The owning-thread removal action.</param>
            internal MigrationToken(Action release) { _release = release; }
            /// <summary>Removes the registered migration once after a successful release.</summary>
            public void Dispose() { var release = _release; if (release == null) return; release(); _release = null; }
        }
    }
}
