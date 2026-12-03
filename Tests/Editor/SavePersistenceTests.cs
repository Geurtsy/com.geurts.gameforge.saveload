// IMPORTANT: Follow the active Geurts technical, code, automation and folder techniques.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using NUnit.Framework;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad.Tests
{
    /// <summary>Exercises real local files and provider transactions, rather than treating registration as persistence evidence.</summary>
    public sealed class SavePersistenceTests
    {
        private string _root;
        private SaveProfile _profile;
        private SaveLoadService _service;
        private State _state;
        /// <summary>Creates one in-memory profile and an isolated, initially absent local storage root.</summary>
        [SetUp] public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "GGFSL", Guid.NewGuid().ToString("N"));
            _profile = ScriptableObject.CreateInstance<SaveProfile>(); _profile.Configure("main", new[] { "state" });
            _state = new State("state", 7); _service = new SaveLoadService(_root);
        }
        /// <summary>Drains owned work and removes only this test's verified unique storage root.</summary>
        [TearDown] public void TearDown()
        {
            _service?.Dispose(); UnityEngine.Object.DestroyImmediate(_profile);
            string owned = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "GGFSL")) + Path.DirectorySeparatorChar;
            Assert.That(Path.GetFullPath(_root).StartsWith(owned, StringComparison.OrdinalIgnoreCase), Is.True);
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
        private ISaveParticipant[] Providers => new ISaveParticipant[] { _state };
        private string Primary => Path.Combine(_root, "main", "slot_1.save");
        private string Backup => Path.Combine(_root, "main", "slot_1.backup");

        /// <summary>The new encoder preserves version-one bytes, strict UTF-8 and the inclusive file-size bound.</summary>
        /// <param name="progress">ASCII or multibyte progress included in both encodings.</param>
        [TestCase("Chapter 2")]
        [TestCase("Caf\u00e9 \u6c34 \U0001f30a")]
        public void EncodingMatchesTheReleasedFormatAtTheSizeLimit(string progress)
        {
            var envelope = new SaveEnvelope
            {
                profileId = "main", slotId = "slot_1", sessionId = "fixture", progress = progress,
                savedUtc = "2026-01-01T00:00:00.0000000Z",
                parts = new[] { new SavePart { id = "state", version = 1, data = new string('x', 1024) + progress } }
            };
            var utf8 = new UTF8Encoding(false, true);
            byte[] payload = utf8.GetBytes(JsonUtility.ToJson(envelope));
            using var expectedStream = new MemoryStream();
            using var writer = new BinaryWriter(expectedStream, utf8, true);
            using var hash = SHA256.Create();
            writer.Write(Encoding.ASCII.GetBytes("GFGSAVE1"));
            writer.Write(payload.Length);
            writer.Write(hash.ComputeHash(payload));
            writer.Write(payload);
            writer.Flush();
            byte[] expected = expectedStream.ToArray();

            byte[] actual = FileSaveStore.Encode(envelope, expected.Length);
            Assert.That(actual, Is.EqualTo(expected));
            var legacy = FileSaveStore.DecodeBytes(expected, _profile.Freeze(), "slot_1", CancellationToken.None);
            Assert.That(legacy.progress, Is.EqualTo(progress));
            Assert.That(legacy.parts[0].data, Is.EqualTo(envelope.parts[0].data));
            var rejection = Assert.Throws<SaveFailure>(() => FileSaveStore.Encode(envelope, expected.Length - 1));
            Assert.That(rejection.Status, Is.EqualTo(SAVE_STATUS.INVALID_REQUEST));
        }

        /// <summary>Real named slots round-trip state, progress, UTC metadata and restart discovery.</summary>
        [Test] public async Task SlotsRoundTripAcrossServiceRestart()
        {
            Assert.That(Directory.Exists(_root), Is.False);
            Assert.That((await _service.ListAsync(_profile)).Slots, Is.Empty); Assert.That(Directory.Exists(_root), Is.False);
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers, new SaveMetadata("Chapter 2"))).Succeeded, Is.True);
            _state.Value = 12; Assert.That((await _service.SaveAsync(_profile, "slot_2", Providers)).Succeeded, Is.True);
            _service.Dispose(); _service = new SaveLoadService(_root); _state.Value = 99;
            var loaded = await _service.LoadAsync(_profile, "slot_1", Providers);
            Assert.That(loaded.Succeeded, Is.True, loaded.Message); Assert.That(_state.Value, Is.EqualTo(7)); Assert.That(loaded.Metadata.Progress, Is.EqualTo("Chapter 2")); Assert.That(loaded.Metadata.SavedUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That((await _service.ListAsync(_profile)).Slots.Select(item => item.Id), Is.EqualTo(new[] { "slot_1", "slot_2" }));
        }
        /// <summary>Independently validates later slots after a checksum mismatch and preserves the damaged bytes and backup.</summary>
        [Test] public async Task ListingValidatesLaterSlotsAfterChecksumMismatch()
        {
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers, new SaveMetadata("First"))).Succeeded, Is.True);
            Assert.That((await _service.SaveAsync(_profile, "slot_2", Providers, new SaveMetadata("Second backup"))).Succeeded, Is.True);
            Assert.That((await _service.SaveAsync(_profile, "slot_2", Providers, new SaveMetadata("Second primary"))).Succeeded, Is.True);
            Assert.That((await _service.SaveAsync(_profile, "slot_3", Providers, new SaveMetadata("Third"))).Succeeded, Is.True);
            string middle = Path.Combine(_root, "main", "slot_2.save");
            string backup = Path.Combine(_root, "main", "slot_2.backup");
            byte[] corrupted = File.ReadAllBytes(middle);
            byte[] backupBefore = File.ReadAllBytes(backup);
            corrupted[corrupted.Length - 1] ^= 1;
            File.WriteAllBytes(middle, corrupted);

            var result = await _service.ListAsync(_profile);
            Assert.That(result.Succeeded, Is.True, result.Message);
            Assert.That(result.Slots.Select(slot => slot.Id), Is.EqualTo(new[] { "slot_1", "slot_2", "slot_3" }));
            Assert.That(result.Slots.Select(slot => slot.Status),
                Is.EqualTo(new[] { SAVE_STATUS.SUCCEEDED, SAVE_STATUS.CORRUPT, SAVE_STATUS.SUCCEEDED }));
            Assert.That(result.Slots[0].Metadata.Progress, Is.EqualTo("First"));
            Assert.That(result.Slots[2].Metadata.Progress, Is.EqualTo("Third"));
            Assert.That(result.Slots[1].HasBackup, Is.True);
            Assert.That(File.ReadAllBytes(middle), Is.EqualTo(corrupted));
            Assert.That(File.ReadAllBytes(backup), Is.EqualTo(backupBefore));
        }

        /// <summary>Atomic replacement retains the previous valid save and backup recovery is deliberate.</summary>
        [Test] public async Task BackupIsPreviousSuccessfulPrimaryAndLoadsExplicitly()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); _state.Value = 8; await _service.SaveAsync(_profile, "slot_1", Providers);
            byte[] before = File.ReadAllBytes(Primary); _state.Value = 99;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers, SAVE_SOURCE.BACKUP)).Succeeded, Is.True); Assert.That(_state.Value, Is.EqualTo(7));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before)); Assert.That((await _service.ListAsync(_profile)).Slots.Single().HasBackup, Is.True);
        }
        /// <summary>Growing and shrinking overwrites retain the exact prior primary and write the exact new length.</summary>
        /// <param name="oldSize">The number of characters in the previous participant payload.</param>
        /// <param name="newSize">The number of characters in the replacement participant payload.</param>
        [TestCase(16384, 4096)]
        [TestCase(4096, 16384)]
        public void OverwriteWritesOnlyTheNewFileAndRetainsThePreviousPrimary(int oldSize, int newSize)
        {
            var policy = _profile.Freeze();
            var store = new FileSaveStore(_root);
            var envelope = new SaveEnvelope
            {
                profileId = "main", slotId = "slot_1", savedUtc = "2026-01-01T00:00:00.0000000Z",
                progress = "", sessionId = "", parts = new[] { new SavePart { id = "state", version = 1, data = new string('a', oldSize) } }
            };
            store.Write(policy, envelope, CancellationToken.None, action => action());
            byte[] previous = File.ReadAllBytes(Primary);
            envelope.parts[0].data = new string('b', newSize);
            byte[] expected = FileSaveStore.Encode(envelope, policy.MaximumBytes);

            store.Write(policy, envelope, CancellationToken.None, action => action());

            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(expected));
            Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(previous));
            var restored = store.Read(policy, "slot_1", SAVE_SOURCE.PRIMARY, CancellationToken.None);
            Assert.That(restored.parts[0].data, Is.EqualTo(envelope.parts[0].data));
        }

        /// <summary>A real pre-commit I/O failure preserves both prior files and removes only this operation's staging file.</summary>
        [Test] public async Task InterruptedWritePreservesLastValidSaveAndBackup()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); _state.Value = 8; await _service.SaveAsync(_profile, "slot_1", Providers);
            byte[] primary = File.ReadAllBytes(Primary), backup = File.ReadAllBytes(Backup);
            _service.Dispose(); _service = new SaveLoadService(_root, beforeCommit: () => throw new IOException("Simulated interruption after flushed staging write")); _state.Value = 10;
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.IO_FAILED));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(primary)); Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(backup)); Assert.That(Directory.GetFiles(Path.GetDirectoryName(Primary), "*.tmp"), Is.Empty);
        }
        /// <summary>Cancellation at the actual commit boundary retains previously committed bytes.</summary>
        [Test] public async Task CancellationBeforeCommitRetainsPrimary()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); byte[] before = File.ReadAllBytes(Primary);
            using (var cancellation = new CancellationTokenSource())
            {
                _service.Dispose(); _service = new SaveLoadService(_root, beforeCommit: cancellation.Cancel); _state.Value = 88;
                Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers, cancellation: cancellation.Token)).Status, Is.EqualTo(SAVE_STATUS.CANCELLED));
                Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before));
            }
        }
        /// <summary>Checksum corruption is visible in inspection and never silently overwritten or restored.</summary>
        [Test] public async Task CorruptionIsReportedWithoutResetAndBackupRemainsAvailable()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); _state.Value = 8; await _service.SaveAsync(_profile, "slot_1", Providers);
            byte[] bad = File.ReadAllBytes(Primary); bad[bad.Length - 1] ^= 1; File.WriteAllBytes(Primary, bad); _state.Value = 99;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.CORRUPT)); Assert.That(_state.Value, Is.EqualTo(99));
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.CORRUPT)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(bad));
            var slot = (await _service.ListAsync(_profile)).Slots.Single(); Assert.That(slot.Status, Is.EqualTo(SAVE_STATUS.CORRUPT)); Assert.That(slot.HasBackup, Is.True);
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers, SAVE_SOURCE.BACKUP)).Succeeded, Is.True); Assert.That(_state.Value, Is.EqualTo(7));
            Assert.That((await _service.SaveAsync(_profile, "recovered", Providers)).Succeeded, Is.True); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(bad));
        }
        /// <summary>Truncated/trailing-byte files fail before provider mutation.</summary>
        [TestCase(true)] [TestCase(false)] public async Task InvalidPayloadLengthsNeverReachProviders(bool truncated)
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); byte[] original = File.ReadAllBytes(Primary);
            File.WriteAllBytes(Primary, truncated ? original.Take(original.Length - 1).ToArray() : original.Concat(new byte[] { 0 }).ToArray()); _state.Value = 99;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.CORRUPT)); Assert.That(_state.Prepared, Is.Zero); Assert.That(_state.Value, Is.EqualTo(99));
        }
        /// <summary>A valid future envelope is refused without rewriting its bytes.</summary>
        [Test] public async Task FutureEnvelopeIsRetained()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); var envelope = JsonUtility.FromJson<SaveEnvelope>(Encoding.UTF8.GetString(File.ReadAllBytes(Primary).Skip(44).ToArray())); envelope.formatVersion = 2; WriteEnvelope(envelope);
            byte[] future = File.ReadAllBytes(Primary);
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION));
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(future));
        }
        /// <summary>Older provider schemas need explicit forward migrations; loads leave source files unchanged.</summary>
        [Test] public async Task ExplicitMigrationIsInMemoryAndOwned()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); byte[] original = File.ReadAllBytes(Primary); _state.Version = 2; _state.Value = 99;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION));
            using (_service.RegisterMigration(new Migration("state", 1, 2, data => (int.Parse(data, CultureInfo.InvariantCulture) + 10).ToString(CultureInfo.InvariantCulture))))
            { var result = await _service.LoadAsync(_profile, "slot_1", Providers); Assert.That(result.Succeeded, Is.True, result.Message); Assert.That(_state.Value, Is.EqualTo(17)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(original)); }
            _state.Value = 99; Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION)); Assert.That(_state.Value, Is.EqualTo(99));
        }
        /// <summary>Newer provider schemas cannot be downgraded by load or overwrite.</summary>
        [Test] public async Task FutureProviderSchemaCannotBeOverwritten()
        {
            _state.Version = 3; await _service.SaveAsync(_profile, "slot_1", Providers); byte[] original = File.ReadAllBytes(Primary); _state.Version = 1;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION));
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(original));
        }
        /// <summary>Exact provider sets reject duplicate, missing and unknown state before storage.</summary>
        [Test] public async Task ParticipantScopeIsExact()
        {
            _profile.Configure("main", new[] { "state", "other" });
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.INVALID_REQUEST));
            Assert.That((await _service.SaveAsync(_profile, "slot_1", new ISaveParticipant[] { _state, _state })).Status, Is.EqualTo(SAVE_STATUS.INVALID_REQUEST));
            Assert.That((await _service.SaveAsync(_profile, "slot_1", new ISaveParticipant[] { _state, new State("wrong", 2) })).Status, Is.EqualTo(SAVE_STATUS.INVALID_REQUEST)); Assert.That(Directory.Exists(_root), Is.False);
        }
        /// <summary>Rejects malformed or duplicate stored participant declarations before gameplay restore.</summary>
        /// <param name="duplicate">Whether to repeat a valid ID instead of providing a reserved ID.</param>
        [TestCase(true)]
        [TestCase(false)]
        public async Task StoredParticipantDeclarationsFailBeforeRestore(bool duplicate)
        {
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Succeeded, Is.True);
            byte[] original = File.ReadAllBytes(Primary);
            var envelope = FileSaveStore.DecodeBytes(original, _profile.Freeze(), "slot_1", CancellationToken.None);
            var second = new SavePart { id = duplicate ? envelope.parts[0].id : "lpt9", version = 1, data = "8" };
            envelope.parts = new[] { envelope.parts[0], second };
            WriteEnvelope(envelope);
            byte[] invalid = File.ReadAllBytes(Primary);

            Assert.That((await _service.ListAsync(_profile)).Slots.Single().Status, Is.EqualTo(SAVE_STATUS.CORRUPT));
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.CORRUPT));
            Assert.That(_state.Prepared, Is.Zero);
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(invalid));
        }

        /// <summary>Matches supplied and legacy stored participants by ID while applying in authored order.</summary>
        [Test]
        public async Task ReorderedVersionOneParticipantsRestoreInProfileOrder()
        {
            var other = new State("other", 42);
            _profile.Configure("main", new[] { "state", "other" });
            var reversed = new ISaveParticipant[] { other, _state };
            var saved = await _service.SaveAsync(_profile, "slot_1", reversed);
            Assert.That(saved.Succeeded, Is.True, saved.Message);
            var envelope = FileSaveStore.DecodeBytes(File.ReadAllBytes(Primary), _profile.Freeze(), "slot_1", CancellationToken.None);
            Assert.That(envelope.parts.Select(part => part.id), Is.EqualTo(new[] { "state", "other" }));
            Array.Reverse(envelope.parts);
            WriteEnvelope(envelope);
            byte[] olderBytes = File.ReadAllBytes(Primary);

            var order = new List<string>();
            _state.Value = 99;
            other.Value = 88;
            _state.OnApply = () => order.Add("state");
            other.OnApply = () => order.Add("other");
            var loaded = await _service.LoadAsync(_profile, "slot_1", reversed);
            Assert.That(loaded.Succeeded, Is.True, loaded.Message);
            Assert.That(order, Is.EqualTo(new[] { "state", "other" }));
            Assert.That(_state.Value, Is.EqualTo(7));
            Assert.That(other.Value, Is.EqualTo(42));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(olderBytes));
            Assert.That(File.Exists(Backup), Is.False);
            Assert.That((await _service.SaveAsync(_profile, "slot_1", reversed)).Succeeded, Is.True);
            Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(olderBytes));
        }

        /// <summary>All prepare steps finish before any apply; a rejected second participant leaves the first unchanged.</summary>
        [Test] public async Task PrepareFailureLeavesEveryParticipantUnchanged()
        {
            var other = new State("other", 2); _profile.Configure("main", new[] { "state", "other" }); var providers = new ISaveParticipant[] { _state, other }; await _service.SaveAsync(_profile, "slot_1", providers);
            _state.Value = 99; other.Value = 88; other.FailPrepare = true;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", providers)).Status, Is.EqualTo(SAVE_STATUS.PROVIDER_FAILED)); Assert.That(_state.Value, Is.EqualTo(99)); Assert.That(other.Value, Is.EqualTo(88)); Assert.That(_state.Applied, Is.Zero);
        }
        /// <summary>A failed apply rolls back both earlier work and the partially changed failing provider.</summary>
        [TestCase(false)] [TestCase(true)] public async Task FailedRestoreReportsActualRollbackOutcome(bool failRollback)
        {
            var other = new State("other", 2); _profile.Configure("main", new[] { "state", "other" }); var providers = new ISaveParticipant[] { _state, other }; await _service.SaveAsync(_profile, "slot_1", providers);
            _state.Value = 99; other.Value = 88; other.FailApply = true; other.FailRollback = failRollback;
            var result = await _service.LoadAsync(_profile, "slot_1", providers);
            Assert.That(result.Status, Is.EqualTo(failRollback ? SAVE_STATUS.PARTIAL : SAVE_STATUS.RESTORE_FAILED)); Assert.That(_state.Value, Is.EqualTo(99)); Assert.That(other.Value, Is.EqualTo(failRollback ? 2 : 88));
        }
        /// <summary>Cancellation during gameplay application rolls back attempted state on the Unity thread.</summary>
        [Test] public async Task CancellationDuringApplyRollsBack()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); _state.Value = 99;
            using (var token = new CancellationTokenSource()) { _state.OnApply = token.Cancel; Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers, cancellation: token.Token)).Status, Is.EqualTo(SAVE_STATUS.CANCELLED)); }
            Assert.That(_state.Value, Is.EqualTo(99));
        }
        /// <summary>Concurrent calls are not queued and stop drains an in-flight staging worker without a late commit.</summary>
        [Test] public async Task StopAndBusyPreserveLifetimeBoundary()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); byte[] before = File.ReadAllBytes(Primary); _service.Dispose();
            using (var entered = new ManualResetEventSlim()) using (var release = new ManualResetEventSlim())
            {
                _service = new SaveLoadService(_root, beforeCommit: () => { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); }); _state.Value = 8;
                var pending = _service.SaveAsync(_profile, "slot_1", Providers);
                while (!entered.IsSet) await Task.Delay(10);
                Assert.That((await _service.ListAsync(_profile)).Status, Is.EqualTo(SAVE_STATUS.BUSY));
                var unblock = Task.Run(() => { Thread.Sleep(50); release.Set(); }); _service.Dispose(); await unblock;
                Assert.That((await pending).Status, Is.EqualTo(SAVE_STATUS.CANCELLED)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before)); Assert.That(_service.Available, Is.False);
                Assert.That((await _service.ListAsync(_profile)).Status, Is.EqualTo(SAVE_STATUS.UNAVAILABLE));
            }
        }
        /// <summary>Invalid storage IDs, missing files and authored bounds are actionable and non-destructive.</summary>
        [Test] public async Task IdsLimitsAndMissingFilesAreExplicit()
        {
            foreach (string id in new[] { "../escape", "Slot1", "con", "com1", "a/b", "a__b", "slot\n" }) Assert.That((await _service.SaveAsync(_profile, id, Providers)).Status, Is.EqualTo(SAVE_STATUS.INVALID_REQUEST));
            Assert.That((await _service.LoadAsync(_profile, "missing", Providers)).Status, Is.EqualTo(SAVE_STATUS.NOT_FOUND)); Assert.That(Directory.Exists(_root), Is.False);
            _profile.Configure("main", new[] { "state" }, maximumSlots: 1); await _service.SaveAsync(_profile, "slot_1", Providers);
            Assert.That((await _service.SaveAsync(_profile, "slot_2", Providers)).Status, Is.EqualTo(SAVE_STATUS.INVALID_REQUEST)); Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Succeeded, Is.True);
        }
        /// <summary>Loaded cheated provenance remains sticky even when an optional session provider is absent.</summary>
        [Test] public async Task CheatProvenanceIsRetainedAndForbiddenLoadIsRejected()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers, new SaveMetadata("", "game_session", true));
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Succeeded, Is.True);
            Assert.That((await _service.SaveAsync(_profile, "slot_2", Providers)).Metadata.CheatsEnabled, Is.True);
            _profile.Configure("main", new[] { "state" }, cheatPolicy: FORGE_CHEAT_POLICY.FORBIDDEN); _state.Value = 99;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.POLICY_DENIED)); Assert.That(_state.Value, Is.EqualTo(99));
            _service.EndPersistenceSession(); Assert.That((await _service.SaveAsync(_profile, "clean", Providers)).Metadata.CheatsEnabled, Is.False);
        }
        /// <summary>No-code transform and scalar providers use reversible schema-checked data.</summary>
        [Test] public async Task AuthoredTransformAndScalarRoundTrip()
        {
            var go = new GameObject("GO_SaveLoad_Test");
            try
            {
                var transform = go.AddComponent<SavedTransformParticipant>(); transform.Configure("player_transform", go.transform); go.transform.localPosition = new Vector3(1, 2, 3);
                var scalar = go.AddComponent<SavedValueParticipant>(); scalar.Configure("coins", SAVE_VALUE_KIND.INTEGER); scalar.SetInteger(12);
                _profile.Configure("main", new[] { "player_transform", "coins" }); var providers = new ISaveParticipant[] { scalar, transform };
                Assert.That((await _service.SaveAsync(_profile, "slot_1", providers)).Succeeded, Is.True); go.transform.localPosition = Vector3.zero; scalar.SetInteger(99);
                var loaded = await _service.LoadAsync(_profile, "slot_1", providers); Assert.That(loaded.Succeeded, Is.True, loaded.Message); Assert.That(go.transform.localPosition, Is.EqualTo(new Vector3(1, 2, 3))); Assert.That(scalar.Integer, Is.EqualTo(12));
                Assert.Throws<ArgumentException>(() => transform.PrepareRestore("{}")); Assert.Throws<InvalidOperationException>(() => scalar.SetText("wrong kind"));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        /// <summary>Writes a checksum-valid fixture envelope for version validation.</summary>
        /// <param name="value">The envelope with the schema and participant data under test.</param>
        private void WriteEnvelope(SaveEnvelope value)
        {
            byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(value)); using (var stream = File.Create(Primary)) using (var writer = new BinaryWriter(stream)) using (var hash = SHA256.Create())
            { writer.Write(Encoding.ASCII.GetBytes("GFGSAVE1")); writer.Write(payload.Length); writer.Write(hash.ComputeHash(payload)); writer.Write(payload); }
        }
        /// <summary>A deliberately changed provider set must use a new slot rather than replacing incompatible old data.</summary>
        [Test] public async Task ChangedProviderSetRequiresNewSlot()
        {
            await _service.SaveAsync(_profile, "slot_1", Providers); byte[] original = File.ReadAllBytes(Primary);
            _profile.Configure("main", new[] { "state", "other" }); var providers = new ISaveParticipant[] { _state, new State("other", 2) };
            Assert.That((await _service.SaveAsync(_profile, "slot_1", providers)).Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(original));
            Assert.That((await _service.SaveAsync(_profile, "slot_2", providers)).Succeeded, Is.True);
        }
        /// <summary>Invalid capture and migration data fail before gameplay restore or implicit resets.</summary>
        [Test] public async Task BoundedCaptureAndMigrationFailuresAreVisible()
        {
            _profile.Configure("main", new[] { "state" }, maximumBytes: 1024); _state.CaptureText = new string('x', 2048);
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.PROVIDER_FAILED)); Assert.That(Directory.Exists(_root), Is.False);
            _state.CaptureText = null; await _service.SaveAsync(_profile, "slot_1", Providers); _state.Version = 2; _state.Value = 99;
            using (_service.RegisterMigration(new Migration("state", 1, 2, data => throw new InvalidOperationException("Bad source data"))))
                Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.PROVIDER_FAILED));
            Assert.That(_state.Value, Is.EqualTo(99)); Assert.Throws<ArgumentException>(() => _service.RegisterMigration(new Migration("state", 2, 1, data => data)));
        }
        /// <summary>Optional session capture and load retain sticky flags without implicitly calling its session lifecycle.</summary>
        [Test] public async Task OptionalSessionOwnsLifecycleAndPolicy()
        {
            var session = new Session { Active = true, CheatsEnabled = true }; _service.Dispose(); _service = new SaveLoadService(_root, () => session);
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Providers)).Metadata.CheatsEnabled, Is.True);
            session.CheatsEnabled = false; var loaded = await _service.LoadAsync(_profile, "slot_1", Providers); Assert.That(loaded.Succeeded, Is.True, loaded.Message); Assert.That(session.CheatsEnabled, Is.True); Assert.That(session.LifecycleCalls, Is.Zero);
            Assert.Throws<InvalidOperationException>(_service.EndPersistenceSession); session.Active = false;
            Assert.That((await _service.LoadAsync(_profile, "slot_1", Providers)).Status, Is.EqualTo(SAVE_STATUS.POLICY_DENIED)); Assert.That(session.LifecycleCalls, Is.Zero);
            _service.EndPersistenceSession();
        }
        /// <summary>Holds controlled participant data and exposes prepare, apply and rollback failure points.</summary>
        private sealed class State : ISaveParticipant
        {
            public string Id { get; }
            public int SchemaVersion => Version;
            internal int Value, Version = 1, Prepared, Applied;
            internal bool FailPrepare, FailApply, FailRollback;
            internal Action OnApply;
            internal string CaptureText;
            /// <summary>Starts a test participant with the given identity and integer state.</summary>
            /// <param name="id">The participant ID declared in the test profile.</param>
            /// <param name="value">The initial integer to capture.</param>
            internal State(string id, int value) { Id = id; Value = value; }
            /// <summary>Captures the controlled payload override or the current integer in invariant form.</summary>
            /// <returns>The test participant payload.</returns>
            public string Capture() => CaptureText ?? Value.ToString(CultureInfo.InvariantCulture);
            /// <summary>Parses saved data and builds a reversible step with the configured failure behavior.</summary>
            /// <param name="data">The serialized integer provided by the save service.</param>
            /// <returns>A step that applies the saved value and restores the preceding value on rollback.</returns>
            public ISaveRestoreStep PrepareRestore(string data)
            {
                Prepared++; if (FailPrepare) throw new InvalidOperationException("Rejected state"); int value = int.Parse(data, CultureInfo.InvariantCulture), before = Value;
                return new Step(() => { Applied++; Value = value; OnApply?.Invoke(); if (FailApply) throw new InvalidOperationException("Partially failed apply"); }, () => { if (FailRollback) throw new InvalidOperationException("Rollback unavailable"); Value = before; });
            }
        }
        /// <summary>Runs the fixture's chosen apply and rollback actions at the service's transaction boundary.</summary>
        private sealed class Step : ISaveRestoreStep
        {
            private readonly Action _apply, _rollback;
            /// <summary>Retains the two actions the service can invoke.</summary>
            /// <param name="apply">The action that applies saved game state.</param>
            /// <param name="rollback">The action that restores the preceding state.</param>
            internal Step(Action apply, Action rollback) { _apply = apply; _rollback = rollback; }
            /// <summary>Invokes the configured application action and propagates a test failure when it throws.</summary>
            public void Apply() => _apply();
            /// <summary>Invokes the configured reversal action and propagates a test failure when it throws.</summary>
            public void Rollback() => _rollback();
        }
        /// <summary>Supplies a controlled forward converter for a single participant's saved data.</summary>
        private sealed class Migration : ISaveMigration
        {
            public string ParticipantId { get; }
            public int FromVersion { get; }
            public int ToVersion { get; }
            private readonly Func<string, string> _migrate;
            /// <summary>Retains the fixture inputs for one explicit migration step.</summary>
            /// <param name="id">The participant whose payload may be migrated.</param>
            /// <param name="from">The older data version.</param>
            /// <param name="to">The target data version.</param>
            /// <param name="migrate">The conversion or failure supplied by the test.</param>
            internal Migration(string id, int from, int to, Func<string, string> migrate) { ParticipantId = id; FromVersion = from; ToVersion = to; _migrate = migrate; }
            /// <summary>Runs the configured conversion over saved data in memory.</summary>
            /// <param name="data">The participant's older payload.</param>
            /// <returns>The converted payload.</returns>
            public string Migrate(string data) => _migrate(data);
        }
        /// <summary>Exposes controlled cheat state and records any unexpected session lifecycle calls.</summary>
        private sealed class Session : IForgeGameplaySession
        {
            public bool Active { get; set; }
            public bool CheatsEnabled { get; set; }
            public bool TestingOverride => false;
            internal int LifecycleCalls;
            /// <summary>Records a begin call so the test can detect incorrect session ownership.</summary>
            /// <param name="id">The session identity supplied by the caller.</param>
            /// <param name="policy">The policy supplied by the caller.</param>
            /// <param name="multiplayer">The caller's multiplayer flag.</param>
            /// <param name="enableCheats">The caller's requested initial cheat state.</param>
            public void Begin(string id, FORGE_CHEAT_POLICY policy, bool multiplayer = false, bool enableCheats = false) { LifecycleCalls++; }
            /// <summary>Records an end call without simulating a session teardown.</summary>
            public void End() { LifecycleCalls++; }
            /// <summary>Marks cheats enabled for an active session and rejects an inactive session.</summary>
            public void EnableCheats() { if (!Active) throw new InvalidOperationException(); CheatsEnabled = true; }
            /// <summary>Rejects an operation when the fixture has cheats disabled.</summary>
            public void RequireCheat() { if (!CheatsEnabled) throw new InvalidOperationException(); }
            /// <summary>Allows the requested destination without a fixture policy block.</summary>
            /// <param name="destination">The requested destination.</param>
            /// <param name="noCheats">Whether the caller requested a cheat-free entry.</param>
            /// <param name="reason">Receives an empty string for the allowed entry.</param>
            /// <returns>True for the permitted transition.</returns>
            public bool TryEnter(string destination, bool noCheats, out string reason) { reason = ""; return true; }
            /// <summary>Accepts the transition without adding side effects unrelated to persistence.</summary>
            /// <param name="destination">The requested destination.</param>
            /// <param name="noCheats">The requested cheat constraint.</param>
            public void CommitEntry(string destination, bool noCheats) { }
            /// <summary>Captures the fixture session identity and current cheat flag.</summary>
            /// <returns>Flags to persist with the save.</returns>
            public ForgeGameplaySaveFlags CaptureSave() => new ForgeGameplaySaveFlags { SessionId = "game_session", CheatsEnabled = CheatsEnabled };
            /// <summary>Records a restore call for tests verifying that the game owns session lifecycle.</summary>
            /// <param name="flags">The captured flags passed by the caller.</param>
            /// <param name="policy">The policy supplied for restore.</param>
            /// <param name="multiplayer">The caller's multiplayer flag.</param>
            public void Restore(ForgeGameplaySaveFlags flags, FORGE_CHEAT_POLICY policy, bool multiplayer = false) { LifecycleCalls++; }
        }
    }
}
