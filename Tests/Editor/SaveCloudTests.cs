// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using NUnit.Framework;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad.Tests
{
    /// <summary>Real-file cloud integration regressions. Controlled provider results never certify a native Steam account or server sync.</summary>
    public sealed class SaveCloudTests
    {
        private string _root;
        private SaveProfile _profile;
        private SaveLoadService _local;
        private SaveCloudService _cloud;
        private SaveCloudSession _session;
        private CloudProvider _provider;
        private State _state;
        private string Primary => Path.Combine(_root, "main", "slot_1.save");
        private ISaveParticipant[] Participants => new ISaveParticipant[] { _state };
        /// <summary>Creates an initially absent unique storage root with one explicit participant.</summary>
        [SetUp] public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "GeurtsCloud", Guid.NewGuid().ToString("N"));
            _profile = ScriptableObject.CreateInstance<SaveProfile>(); _profile.Configure("main", new[] { "state" });
            _local = new SaveLoadService(_root); _provider = new CloudProvider(); _state = new State();
            _cloud = new SaveCloudService(_local, () => _provider); _session = _cloud.CreateSession(_profile, "slot_1");
        }
        /// <summary>Drains only owned work and removes only this test's unique temporary directory.</summary>
        [TearDown] public void TearDown()
        {
            _session?.Dispose(); _cloud?.Dispose(); _local?.Dispose(); UnityEngine.Object.DestroyImmediate(_profile);
            Assert.That(Path.GetFullPath(_root).StartsWith(Path.GetFullPath(Path.Combine(Path.GetTempPath(), "GeurtsCloud")) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), Is.True);
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
        /// <summary>Opt-in performs no transfer; explicit reviewed upload/import retains backup and never applies gameplay.</summary>
        [Test] public async Task ReviewedRoundTripKeepsLocalFirstAndRestoresOnlyOnOrdinaryLoad()
        {
            Assert.That(_session.Enabled, Is.False); Assert.That(_session.Enable().Succeeded, Is.True);
            Assert.That(_provider.Reads + _provider.Writes, Is.Zero); Assert.That(Directory.Exists(_root), Is.False);
            _state.Value = "first"; Assert.That((await _local.SaveAsync(_profile, "slot_1", Participants)).Succeeded, Is.True);
            byte[] first = File.ReadAllBytes(Primary);
            var reviewed = await _session.ReviewAsync(); Assert.That(reviewed.Result.Succeeded, Is.True, reviewed.Result.Message);
            var upload = await _session.UploadReviewedAsync(reviewed.Review); Assert.That(upload.Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.LOCAL_CHANGE)); Assert.That(upload.Result.Succeeded, Is.False);
            Assert.That(_provider.Bytes, Is.EqualTo(first)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(first));
            _state.Value = "second"; await _local.SaveAsync(_profile, "slot_1", Participants); byte[] second = File.ReadAllBytes(Primary);
            reviewed = await _session.ReviewAsync(); Assert.That(reviewed.Review.Conflict, Is.True);
            _state.Value = "live"; var import = await _session.ImportReviewedAsync(reviewed.Review);
            Assert.That(import.Result.Succeeded, Is.True, import.Result.Message); Assert.That(_state.Value, Is.EqualTo("live"));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(first)); Assert.That(File.ReadAllBytes(Path.Combine(_root, "main", "slot_1.backup")), Is.EqualTo(second));
            Assert.That((await _local.LoadAsync(_profile, "slot_1", Participants)).Succeeded, Is.True); Assert.That(_state.Value, Is.EqualTo("first"));
        }
        /// <summary>Local changes, remote changes and another account invalidate review rather than selecting a winner.</summary>
        [Test] public async Task StaleCopiesAndAccountChangePreserveBothSides()
        {
            _session.Enable(); await _local.SaveAsync(_profile, "slot_1", Participants);
            var review = (await _session.ReviewAsync()).Review;
            _state.Value = "new"; await _local.SaveAsync(_profile, "slot_1", Participants);
            Assert.That((await _session.UploadReviewedAsync(review)).Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.CONFLICT)); Assert.That(_provider.Writes, Is.Zero);
            review = (await _session.ReviewAsync()).Review; await _session.UploadReviewedAsync(review);
            review = (await _session.ReviewAsync()).Review; _provider.Timestamp++;
            byte[] preserved = File.ReadAllBytes(Primary);
            Assert.That((await _session.ImportReviewedAsync(review)).Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.CONFLICT)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(preserved));
            review = (await _session.ReviewAsync()).Review; _provider.Account = "different_account";
            Assert.That((await _session.UploadReviewedAsync(review)).Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED)); Assert.That(_session.Enabled, Is.False);
            Assert.That((await _local.SaveAsync(_profile, "slot_1", Participants)).Succeeded, Is.True, "Account failure must not disable local saves.");
        }
        /// <summary>Cancellation and corrupt cloud envelopes preserve local files and never apply gameplay.</summary>
        [Test] public async Task CancelledCorruptAndUnavailableCloudLeaveLocalSavingUsable()
        {
            _session.Enable(); await _local.SaveAsync(_profile, "slot_1", Participants); byte[] local = File.ReadAllBytes(Primary);
            using (var cancel = new CancellationTokenSource()) { cancel.Cancel(); Assert.That((await _session.ReviewAsync(cancel.Token)).Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.CANCELLED)); }
            _provider.Bytes = new byte[64]; Assert.That((await _session.ReviewAsync()).Review, Is.Null); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(local));
            _provider.Online = false; Assert.That((await _session.ReviewAsync()).Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED));
            Assert.That((await _local.LoadAsync(_profile, "slot_1", Participants)).Succeeded, Is.True);
            _session.Dispose(); Assert.That((await _local.SaveAsync(_profile, "slot_1", Participants)).Succeeded, Is.True);
        }
        /// <summary>The commit-time local precondition rejects a writer racing after the review and retains its exact bytes.</summary>
        [Test] public async Task ImportRechecksLocalBytesAtAtomicCommit()
        {
            _session.Enable(); await _local.SaveAsync(_profile, "slot_1", Participants);
            var review = (await _session.ReviewAsync()).Review; await _session.UploadReviewedAsync(review);
            byte[] original = File.ReadAllBytes(Primary);
            _session.Dispose(); _cloud.Dispose(); _local.Dispose();
            _local = new SaveLoadService(_root, beforeCommit: () => File.WriteAllBytes(Primary, new byte[] { 1, 2, 3 }));
            _cloud = new SaveCloudService(_local, () => _provider); _session = _cloud.CreateSession(_profile, "slot_1"); _session.Enable();
            review = (await _session.ReviewAsync()).Review;
            Assert.That((await _session.ImportReviewedAsync(review)).Result.Succeeded, Is.False); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(new byte[] { 1, 2, 3 })); Assert.That(_provider.Bytes, Is.EqualTo(original));
        }
        /// <summary>Provider uncertainty is not converted into failure-with-no-effect or a second upload.</summary>
        [Test] public async Task UncertainUploadRetainsNativeEvidenceAndLocalBytes()
        {
            _session.Enable(); await _local.SaveAsync(_profile, "slot_1", Participants); byte[] local = File.ReadAllBytes(Primary);
            var review = (await _session.ReviewAsync()).Review; _provider.Uncertain = true;
            var result = await _session.UploadReviewedAsync(review); Assert.That(result.Result.MayHaveCommitted, Is.True); Assert.That(result.Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.UNKNOWN));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(local)); Assert.That((await _session.UploadReviewedAsync(review)).Result.Succeeded, Is.False); Assert.That(_provider.Writes, Is.EqualTo(1));
        }
        /// <summary>Even explicit keep-local cannot downgrade a newer cloud participant schema.</summary>
        [Test] public async Task NewerRemoteParticipantSchemaCannotBeOverwritten()
        {
            _session.Enable(); await _local.SaveAsync(_profile, "slot_1", Participants); byte[] original = File.ReadAllBytes(Primary);
            string remoteRoot = Path.Combine(_root, "remote_fixture");
            using (var remoteLocal = new SaveLoadService(remoteRoot))
            {
                _state.Version = 2; Assert.That((await remoteLocal.SaveAsync(_profile, "slot_1", Participants)).Succeeded, Is.True);
                _provider.Bytes = File.ReadAllBytes(Path.Combine(remoteRoot, "main", "slot_1.save"));
            }
            _state.Version = 1; byte[] remote = (byte[])_provider.Bytes.Clone();
            var review = (await _session.ReviewAsync()).Review;
            Assert.That(review.Summary, Does.Contain("state v2"));
            Assert.That((await _session.UploadReviewedAsync(review)).Result.Status, Is.EqualTo(FORGE_PLATFORM_OPERATION.INVALID_REQUEST));
            Assert.That(_provider.Writes, Is.Zero); Assert.That(_provider.Bytes, Is.EqualTo(remote)); Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(original));
        }
        /// <summary>Simple game-owned state demonstrates that importing files never calls participant restoration.</summary>
        private sealed class State : ISaveParticipant
        {
            internal string Value = "initial";
            internal int Version = 1;
            public string Id => "state";
            public int SchemaVersion => Version;
            /// <summary>Captures only this test's scalar.</summary>
            public string Capture() => Value;
            /// <summary>Prepares reversible state without mutation.</summary>
            public ISaveRestoreStep PrepareRestore(string data) => new Step(this, data);
        }
        /// <summary>One reversible scalar restore.</summary>
        private sealed class Step : ISaveRestoreStep
        {
            private readonly State _state; private readonly string _before, _after;
            /// <summary>Freezes before and after values.</summary>
            internal Step(State state, string after) { _state = state; _before = state.Value; _after = after; }
            /// <summary>Applies the selected value.</summary>
            public void Apply() { _state.Value = _after; }
            /// <summary>Restores the prior value.</summary>
            public void Rollback() { _state.Value = _before; }
        }
        /// <summary>Controlled remote cache with actual revision guards; supplies no native/server evidence.</summary>
        private sealed class CloudProvider : IForgeAccountCloudStorage
        {
            internal string Account = "account"; internal bool Online = true, Uncertain; internal byte[] Bytes; internal long Timestamp = 1; internal int Reads, Writes;
            /// <summary>Returns the current controlled account without transfer.</summary>
            public ForgePlatformValue<ForgePlatformIdentity> GetCloudAccount() => new ForgePlatformValue<ForgePlatformIdentity>(new ForgePlatformResult(Online ? FORGE_PLATFORM_OPERATION.SUCCEEDED : FORGE_PLATFORM_OPERATION.UNAVAILABLE, "controlled account"), Online ? new ForgePlatformIdentity("steam", Account) : null);
            /// <summary>Returns bounded defensive bytes and an account-qualified checksum.</summary>
            public Task<ForgeCloudRead> ReadAsync(string fileId, CancellationToken cancellation = default)
            { Reads++; return Task.FromResult(Bytes == null ? new ForgeCloudRead(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.NOT_FOUND, "missing")) : new ForgeCloudRead(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.SUCCEEDED, "cache"), Bytes, new ForgeCloudRevision("steam", Account, fileId, Timestamp, Bytes.Length, SaveSlotSnapshot.Hash(Bytes)))); }
            /// <summary>Rejects another account before the controlled read.</summary>
            public Task<ForgeCloudRead> ReadForAccountAsync(string fileId, ForgePlatformIdentity account, CancellationToken cancellation = default)
            { if (account.UserId != Account) return Task.FromResult(new ForgeCloudRead(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED, "changed"))); return ReadAsync(fileId, cancellation); }
            /// <summary>Preserves create-only semantics and exact replacement checksums.</summary>
            public Task<ForgePlatformResult> WriteAsync(string fileId, byte[] bytes, ForgeCloudRevision expected = null, CancellationToken cancellation = default)
            {
                if ((Bytes != null && expected == null) || (expected != null && (Bytes == null || expected.Sha256 != SaveSlotSnapshot.Hash(Bytes) || expected.Timestamp != Timestamp))) return Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.CONFLICT, "changed"));
                Writes++; if (Uncertain) return Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.UNKNOWN, "uncertain", true));
                Bytes = (byte[])bytes.Clone(); Timestamp++; return Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.LOCAL_CHANGE, "cache only"));
            }
            /// <summary>Binds create-only writes to explicit account approval.</summary>
            public Task<ForgePlatformResult> WriteForAccountAsync(string fileId, byte[] bytes, ForgePlatformIdentity account, ForgeCloudRevision expected = null, CancellationToken cancellation = default)
            { if (account.UserId != Account) return Task.FromResult(new ForgePlatformResult(FORGE_PLATFORM_OPERATION.ACCOUNT_CHANGED, "changed")); return WriteAsync(fileId, bytes, expected, cancellation); }
        }
    }
}
