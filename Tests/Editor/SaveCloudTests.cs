// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using NUnit.Framework;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad.Tests
{
    /// <summary>Exercises complete slot transfer against real isolated local files and controlled account-qualified cloud evidence.</summary>
    public sealed class SaveCloudTests
    {
        private string _root;
        private SaveProfile _profile;
        private SaveLoadService _service;
        private Cloud _cloud;
        private Scalar _state;
        private string _account;
        private bool _withdrawn;
        private Action _beforeCommit;
        private ISaveParticipant[] Participants => new ISaveParticipant[] { _state };
        private string Primary => Path.Combine(_root, "main", "slot_1.save");
        private string FileId => SaveLoadService.CloudFileId("main", "slot_1");

        /// <summary>Creates a bounded profile and a fake provider, with no Steam SDK, login or game data.</summary>
        [SetUp] public void SetUp()
        {
            _withdrawn = false; _beforeCommit = null;
            _root = Path.Combine(Path.GetTempPath(), "GGFCloud", Guid.NewGuid().ToString("N"));
            _profile = ScriptableObject.CreateInstance<SaveProfile>(); _profile.Configure("main", new[] { "state" });
            _account = "account_a"; _cloud = new Cloud(() => _account); _state = new Scalar();
            _service = new SaveLoadService(_root, beforeCommit: () => _beforeCommit?.Invoke(), cloud: () => _withdrawn ? null : _cloud,
                identity: () => _withdrawn ? null : new ForgePlatformIdentity("steam", _account));
        }
        /// <summary>Drains owned work and deletes only the unique disposable storage directory.</summary>
        [TearDown] public void TearDown()
        {
            _service.Dispose(); UnityEngine.Object.DestroyImmediate(_profile);
            Assert.That(Path.GetFullPath(_root).StartsWith(Path.GetFullPath(Path.Combine(Path.GetTempPath(), "GGFCloud")) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), Is.True);
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
        /// <summary>Creates a real local primary and then reviews both copies through the public API.</summary>
        private async Task<SaveCloudReview> ReviewLocal()
        {
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Participants, new SaveMetadata("Chapter one"))).Succeeded, Is.True);
            var result = await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account);
            Assert.That(result.Review, Is.Not.Null, result.Message); return result.Review;
        }
        /// <summary>Uploads one complete slot to the controlled provider cache.</summary>
        private async Task Upload()
        {
            var result = await _service.UploadReviewedAsync(_profile, Participants, await ReviewLocal());
            Assert.That(result.Status, Is.EqualTo(SAVE_CLOUD_STATUS.CACHE_WRITTEN), result.Message);
        }

        /// <summary>Absent optional capabilities leave ordinary local saving usable and perform no cloud work.</summary>
        [Test] public async Task MissingOrUnselectedCloudDoesNotAffectLocalSaving()
        {
            _withdrawn = true;
            Assert.That((await _service.SaveAsync(_profile, "slot_1", Participants)).Succeeded, Is.True);
            Assert.That((await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Status, Is.EqualTo(SAVE_CLOUD_STATUS.UNAVAILABLE));
            _withdrawn = false;
            Assert.That((await _service.ReviewCloudAsync(_profile, "slot_1", Participants, "")).Review, Is.Null);
            Assert.That(_cloud.Reads, Is.Zero); Assert.That(_cloud.Writes, Is.Zero);
        }

        /// <summary>A real complete slot round-trips, preserves progress/backup and changes gameplay only after explicit Load.</summary>
        [Test] public async Task ReviewedSlotRoundTripPreservesBackupAndExplicitLoad()
        {
            await Upload(); byte[] remote = _cloud.Bytes;
            _state.Value = 20; await _service.SaveAsync(_profile, "slot_1", Participants); byte[] before = File.ReadAllBytes(Primary);
            var review = await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account);
            Assert.That(review.Status, Is.EqualTo(SAVE_CLOUD_STATUS.CONFLICT)); Assert.That(review.Review.Local.Progress, Is.EqualTo("")); Assert.That(review.Review.Remote.Progress, Is.EqualTo("Chapter one"));
            var imported = await _service.ImportReviewedAsync(_profile, Participants, review.Review);
            Assert.That(imported.Status, Is.EqualTo(SAVE_CLOUD_STATUS.IMPORTED), imported.Message); Assert.That(_state.Value, Is.EqualTo(20));
            Assert.That(File.ReadAllBytes(Path.ChangeExtension(Primary, ".backup")), Is.EqualTo(before)); Assert.That(_cloud.Bytes, Is.EqualTo(remote));
            var loaded = await _service.LoadAsync(_profile, "slot_1", Participants);
            Assert.That(loaded.Succeeded, Is.True, loaded.Message); Assert.That(_state.Value, Is.EqualTo(7)); Assert.That(loaded.Metadata.Progress, Is.EqualTo("Chapter one"));
        }

        /// <summary>Cloud files can be imported into a missing local slot, and a review is never reusable.</summary>
        [Test] public async Task MissingLocalCanImportAndConsumedReviewCannotReplay()
        {
            await Upload(); File.Delete(Primary);
            var review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review;
            Assert.That(review.HasLocal, Is.False); Assert.That(review.HasRemote, Is.True);
            Assert.That((await _service.ImportReviewedAsync(_profile, Participants, review)).Status, Is.EqualTo(SAVE_CLOUD_STATUS.IMPORTED));
            Assert.That((await _service.ImportReviewedAsync(_profile, Participants, review)).Status, Is.EqualTo(SAVE_CLOUD_STATUS.CONFLICT));
        }

        /// <summary>Local edits after review prevent either transfer direction from overwriting reviewed content.</summary>
        [TestCase(true), TestCase(false)] public async Task StaleLocalReviewPreservesBothCopies(bool upload)
        {
            await Upload(); var review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review;
            _state.Value = 30; await _service.SaveAsync(_profile, "slot_1", Participants);
            byte[] before = File.ReadAllBytes(Primary), remote = _cloud.Bytes; int writes = _cloud.Writes;
            var result = upload ? await _service.UploadReviewedAsync(_profile, Participants, review) : await _service.ImportReviewedAsync(_profile, Participants, review);
            Assert.That(result.Status, Is.EqualTo(SAVE_CLOUD_STATUS.CONFLICT), result.Message); Assert.That(_cloud.Writes, Is.EqualTo(writes));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before)); Assert.That(_cloud.Bytes, Is.EqualTo(remote));
        }

        /// <summary>The provider replacement guard and download recheck reject changed remote cache revisions.</summary>
        [TestCase(true), TestCase(false)] public async Task StaleRemoteReviewPreservesBothCopies(bool upload)
        {
            await Upload(); var review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review;
            _cloud.Timestamp++; byte[] before = File.ReadAllBytes(Primary); int writes = _cloud.Writes;
            var result = upload ? await _service.UploadReviewedAsync(_profile, Participants, review) : await _service.ImportReviewedAsync(_profile, Participants, review);
            Assert.That(result.Status, Is.EqualTo(SAVE_CLOUD_STATUS.CONFLICT), result.Message); Assert.That(_cloud.Writes, Is.EqualTo(writes)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before));
        }

        /// <summary>Account switches, provider withdrawal and observed session changes fence existing approval.</summary>
        [TestCase("account"), TestCase("provider"), TestCase("generation")] public async Task IdentityAndLifetimeChangesRejectReview(string change)
        {
            var review = await ReviewLocal(); byte[] before = File.ReadAllBytes(Primary);
            if (change == "account") _account = "account_b"; else if (change == "provider") _withdrawn = true; else _service.InvalidateCloudReviews();
            var result = await _service.UploadReviewedAsync(_profile, Participants, review);
            Assert.That(result.Status, Is.Not.EqualTo(SAVE_CLOUD_STATUS.CACHE_WRITTEN)); Assert.That(_cloud.Writes, Is.Zero); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before));
        }

        /// <summary>Corrupt, future, wrong-slot, incompatible-provider and forbidden-provenance data never replace a local save.</summary>
        [TestCase("checksum"), TestCase("slot"), TestCase("cheats")]
        public async Task InvalidCloudPayloadNeverChangesLocalFiles(string failure)
        {
            await Upload(); byte[] before = File.ReadAllBytes(Primary);
            var policy = _profile.Freeze(); var envelope = FileSaveStore.DecodeBytes(_cloud.Bytes, policy, "slot_1", CancellationToken.None);
            if (failure == "future") envelope.formatVersion = 99;
            if (failure == "slot") envelope.slotId = "slot_2";
            if (failure == "provider") envelope.parts[0].version = 2;
            if (failure == "cheats") { envelope.cheatsEnabled = true; _profile.Configure("main", new[] { "state" }, cheatPolicy: FORGE_CHEAT_POLICY.FORBIDDEN); }
            _cloud.Bytes = FileSaveStore.Encode(envelope, policy.MaximumBytes);
            if (failure == "checksum") { var bad = _cloud.Bytes; bad[bad.Length - 1] ^= 1; _cloud.Bytes = bad; }
            if (failure == "size") _profile.Configure("main", new[] { "state" }, maximumBytes: 1024);
            if (failure == "size") _cloud.Bytes = new byte[1025];
            var result = await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account);
            Assert.That(result.Review, Is.Null); Assert.That(result.LocalResult, Is.Not.Null); Assert.That(_state.Value, Is.EqualTo(7)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before));
        }

        /// <summary>Missing migrations block import review; an owned pure migration permits transfer while normal Load applies it later.</summary>
        [Test] public async Task MigrationValidationAndProvenanceStayInOrdinaryLoad()
        {
            await Upload(); _state.Version = 2;
            Assert.That((await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).LocalResult.Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION));
            using (_service.RegisterMigration(new Migration()))
            {
                var review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review;
                Assert.That(review, Is.Not.Null); Assert.That((await _service.ImportReviewedAsync(_profile, Participants, review)).Status, Is.EqualTo(SAVE_CLOUD_STATUS.IMPORTED));
                Assert.That(_state.Value, Is.EqualTo(7)); Assert.That((await _service.LoadAsync(_profile, "slot_1", Participants)).Succeeded, Is.True); Assert.That(_state.Value, Is.EqualTo(8));
                var remote = FileSaveStore.DecodeBytes(_cloud.Bytes, _profile.Freeze(), "slot_1", CancellationToken.None); remote.parts[0].version = 2;
                _cloud.Bytes = FileSaveStore.Encode(remote, _profile.MaximumBytes); byte[] protectedCloud = _cloud.Bytes;
                review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review;
                var upload = await _service.UploadReviewedAsync(_profile, Participants, review);
                Assert.That(upload.LocalResult.Status, Is.EqualTo(SAVE_STATUS.UNSUPPORTED_VERSION)); Assert.That(_cloud.Bytes, Is.EqualTo(protectedCloud));
            }
        }

        /// <summary>Uncertain dispatch is retained and blocks blind retries even with a new review.</summary>
        [Test] public async Task UnknownWriteBlocksRetryAndPreservesLocal()
        {
            var review = await ReviewLocal(); byte[] before = File.ReadAllBytes(Primary); _cloud.WriteOutcome = new ForgePlatformResult(FORGE_PLATFORM_OPERATION.UNKNOWN, "Timed out after dispatch.", true);
            var result = await _service.UploadReviewedAsync(_profile, Participants, review);
            Assert.That(result.Status, Is.EqualTo(SAVE_CLOUD_STATUS.UNKNOWN)); Assert.That(result.MayHaveCommitted, Is.True);
            review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review;
            Assert.That((await _service.UploadReviewedAsync(_profile, Participants, review)).Status, Is.EqualTo(SAVE_CLOUD_STATUS.UNKNOWN)); Assert.That(_cloud.Writes, Is.EqualTo(1)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before));
        }

        /// <summary>Cancellation and platform withdrawal at the atomic local commit preserve the primary and backup.</summary>
        [Test] public async Task ImportCommitFencePreservesLocal()
        {
            await Upload(); _state.Value = 20; await _service.SaveAsync(_profile, "slot_1", Participants);
            var review = (await _service.ReviewCloudAsync(_profile, "slot_1", Participants, _account)).Review; byte[] before = File.ReadAllBytes(Primary), backup = File.ReadAllBytes(Path.ChangeExtension(Primary, ".backup"));
            using (var cancellation = new CancellationTokenSource())
            {
                _beforeCommit = _service.InvalidateCloudReviews;
                var result = await _service.ImportReviewedAsync(_profile, Participants, review, cancellation.Token);
                Assert.That(result.Status, Is.EqualTo(SAVE_CLOUD_STATUS.CONFLICT), result.Message);
            }
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(before)); Assert.That(File.ReadAllBytes(Path.ChangeExtension(Primary, ".backup")), Is.EqualTo(backup));
        }

        /// <summary>Controlled account-qualified cache implements the same explicit byte contract without Steam SDK calls.</summary>
        private sealed class Cloud : IForgeAccountCloudStorage
        {
            private readonly Func<string> _account;
            internal byte[] Bytes;
            internal long Timestamp = 1;
            internal int Reads, Writes;
            internal ForgePlatformResult WriteOutcome;
            /// <summary>Observes the test-selected account.</summary>
            internal Cloud(Func<string> account) { _account = account; }
            /// <summary>Returns complete defensive bytes with matching account, timestamp and checksum evidence.</summary>
            public Task<ForgeCloudRead> ReadAsync(string fileId, CancellationToken cancellation = default)
            {
                Reads++;
                return Task.FromResult(Bytes == null ? new ForgeCloudRead(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.NOT_FOUND, "Missing.")) :
                    new ForgeCloudRead(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.SUCCEEDED, "Cache read."), Bytes, new ForgeCloudRevision("steam", _account(), fileId, Timestamp, Bytes.Length, FileSaveStore.Hash(Bytes))));
            }
            /// <summary>Pins a controlled read to the explicitly selected account.</summary>
            public Task<ForgeCloudRead> ReadForAccountAsync(string expectedUserId, string fileId, CancellationToken cancellation = default)
                => expectedUserId == _account() ? ReadAsync(fileId, cancellation) : Task.FromResult(new ForgeCloudRead(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED, "Changed account.")));
            /// <summary>Pins a controlled new or replacement write to the selected account.</summary>
            public Task<ForgePlatformResult> WriteForAccountAsync(string expectedUserId, string fileId, byte[] bytes, ForgeCloudRevision expected = null, CancellationToken cancellation = default)
                => expectedUserId == _account() ? WriteAsync(fileId, bytes, expected, cancellation) : Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED, "Changed account."));
            /// <summary>Enforces create-only and reviewed replacement before acknowledging a controlled cache write.</summary>
            public Task<ForgePlatformResult> WriteAsync(string fileId, byte[] bytes, ForgeCloudRevision expected = null, CancellationToken cancellation = default)
            {
                if (expected == null && Bytes != null || expected != null && (Bytes == null || expected.Timestamp != Timestamp || expected.Sha256 != FileSaveStore.Hash(Bytes) || expected.UserId != _account()))
                    return Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.CONFLICT, "Changed cache."));
                Writes++;
                if (WriteOutcome != null) return Task.FromResult(WriteOutcome);
                Bytes = (byte[])bytes.Clone(); Timestamp++; return Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.LOCAL_CHANGE, "Cache acknowledged; server unknown."));
            }
        }
        /// <summary>Pure reversible scalar participant used to detect accidental gameplay application during transfer.</summary>
        private sealed class Scalar : ISaveParticipant
        {
            internal int Value = 7, Version = 1;
            public string Id => "state";
            public int SchemaVersion => Version;
            /// <summary>Captures bounded integer text.</summary>
            public string Capture() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            /// <summary>Prepares an explicit reversible mutation without applying it.</summary>
            public ISaveRestoreStep PrepareRestore(string data)
            { return new Step(this, Value, int.Parse(data, System.Globalization.CultureInfo.InvariantCulture)); }
        }
        /// <summary>Retains before/after scalar values for the ordinary transactional load pipeline.</summary>
        private sealed class Step : ISaveRestoreStep
        {
            private readonly Scalar _state;
            private readonly int _before, _after;
            /// <summary>Freezes a reversible scalar change.</summary>
            internal Step(Scalar state, int before, int after) { _state = state; _before = before; _after = after; }
            /// <summary>Applies the prepared scalar value.</summary>
            public void Apply() { _state.Value = _after; }
            /// <summary>Restores the captured prior value.</summary>
            public void Rollback() { _state.Value = _before; }
        }
        /// <summary>One owned pure schema transition used by both cloud validation and ordinary Load.</summary>
        private sealed class Migration : ISaveMigration
        {
            public string ParticipantId => "state";
            public int FromVersion => 1;
            public int ToVersion => 2;
            /// <summary>Produces the explicitly authored schema-two representation.</summary>
            public string Migrate(string data) => (int.Parse(data, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
