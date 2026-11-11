// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Events;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Default-off no-code complete-slot transfer; every overwrite requires a separate reviewed choice.</summary>
    [AddComponentMenu("Geurts Game Forge/Save and Load/Cloud Save Binding")]
    public sealed class SaveCloudBinding : MonoBehaviour
    {
        [SerializeField, Tooltip("Optional opt-in. This starts no operation and never changes ordinary local saving."), ForgeSection("Cloud saving"), BoxGroup("Cloud saving/Values", false)]
        private bool _cloudEnabled;
        [SerializeField, Tooltip("Existing local binding that owns the profile, slot and exact participant references."), ForgeSection("Cloud saving"), BoxGroup("Cloud saving/Values", false), Required]
        private SaveLoadBinding _localBinding;
        [SerializeField, Tooltip("Invoked after a read-only review. Present Review Summary before offering Upload Reviewed or Import Reviewed."), ForgeSection("Events"), BoxGroup("Events/Values", false)]
        private UnityEvent _onReviewed = new UnityEvent();
        [SerializeField, Tooltip("Actual result text, including conflict, unavailable and uncertain outcomes. Cache Written does not mean server synchronized."), ForgeSection("Events"), BoxGroup("Events/Values", false)]
        private UnityEvent<string> _onResult = new UnityEvent<string>();
        private string _account = "";
        private SaveCloudReview _review;
        private CancellationTokenSource _active;
        private bool _busy;
        private int _generation;
        [ShowInInspector, ReadOnly, ForgeSection("Review"), BoxGroup("Review/Values", false)] public string SelectedAccount => _account;
        [ShowInInspector, ReadOnly, ForgeSection("Review"), BoxGroup("Review/Values", false), MultiLineProperty] public string ReviewSummary { get; private set; } = "No review requested.";
        [ShowInInspector, ReadOnly, ForgeSection("Review"), BoxGroup("Review/Values", false)] public string LastMessage { get; private set; } = "Cloud saving is optional and off by default.";
        public SaveCloudResult LastResult { get; private set; }

        /// <summary>Checks authored references without resolving Steam, touching saves or changing gameplay.</summary>
        public string Validate() => !_localBinding ? "Assign the existing local Save Load Binding." : _localBinding.Validate();
        /// <summary>Configures the explicit local binding and optional opt-in without starting network or file work.</summary>
        public void Configure(SaveLoadBinding localBinding, bool enabled = false)
        { Cancel(); _localBinding = localBinding; _cloudEnabled = enabled; _account = ""; }
        /// <summary>Selects a game/player-approved Steam account for this profile and clears every prior review.</summary>
        /// <param name="account">Exact current Steam user ID, supplied by the game's account-selection flow.</param>
        public void SelectAccount(string account)
        { if (string.IsNullOrWhiteSpace(account) || account.Length > 128) throw new ArgumentException("Select an explicit Steam account."); Cancel(); _account = account; }
        /// <summary>Explicit no-code account selection; display this account and review both copies before offering transfer choices.</summary>
        public void SelectCurrentAccount()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !_cloudEnabled) { Report("Enable optional cloud saving in Play Mode before selecting an account."); return; }
            if (BrickHost.Current == null || !BrickHost.Current.TryGet<IForgePlatformIdentity>(out var provider) || !provider.TryGetIdentity(out var identity) || identity.ProviderId != "steam")
            { Report("Current Steam account is unavailable. Local saving remains usable."); return; }
            SelectAccount(identity.UserId); Report("Selected Steam account " + _account + ". Review this account and both slot copies before transfer.");
        }
        /// <summary>Reads both copies only. Wire its result to an account/progress comparison and explicit choice controls.</summary>
        public async void Review() { await Execute(0); }
        /// <summary>Explicitly accepts the reviewed local copy for upload or replacement in the reviewed account.</summary>
        public async void UploadReviewed() { await Execute(1); }
        /// <summary>Explicitly accepts the reviewed cloud copy for local import; normal Load remains a separate action.</summary>
        public async void ImportReviewed() { await Execute(2); }
        /// <summary>Stops uncommitted owned work and invalidates review; dispatched native writes may still complete.</summary>
        public void Cancel()
        { _generation++; _review = null; _active?.Cancel(); ReviewSummary = "Review cleared. Already dispatched Steam writes cannot be undone."; }
        /// <summary>Clears account selection and drops late listeners when this owner disables or unloads.</summary>
        private void OnDisable() { Cancel(); _account = ""; }

        /// <summary>Routes no-code actions through the same optional capability, guards and truthful outcomes as the API.</summary>
        private async Task Execute(int action)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !_cloudEnabled) { Report("Cloud saving is disabled. Enable it deliberately in Play Mode; local saving stays available."); return; }
            if (_busy) { Report("A cloud operation is pending; this request was not queued."); return; }
            string reason = Validate(); if (reason != null || string.IsNullOrWhiteSpace(_account)) { Report(reason ?? "Select the intended Steam account explicitly before reviewing this local profile."); return; }
            if (BrickHost.Current == null || !BrickHost.Current.TryGet<ISaveCloudService>(out var service)) { Report("Save and Load cloud capability is unavailable. Local saving remains available."); return; }
            if (action != 0 && _review == null) { Report("Review both copies and the selected account before choosing a transfer."); return; }
            int generation = ++_generation; var active = new CancellationTokenSource(); _active = active; _busy = true;
            var local = _localBinding; var profile = local.Profile; string slot = local.SlotId; string account = _account;
            try
            {
                if (action != 0 && (_review.ProfileId != profile.ProfileId || _review.SlotId != slot || _review.AccountId != account)) { _review = null; Report("Account or slot selection changed. Review again before transfer."); return; }
                var participants = local.Participants.Cast<ISaveParticipant>().ToArray(); var review = _review; _review = null;
                var outcome = action == 0 ? await service.ReviewCloudAsync(profile, slot, participants, account, active.Token) :
                    action == 1 ? await service.UploadReviewedAsync(profile, participants, review, active.Token) : await service.ImportReviewedAsync(profile, participants, review, active.Token);
                if (!this || !isActiveAndEnabled || generation != _generation) return;
                if (_localBinding != local || local.Profile != profile || local.SlotId != slot || _account != account) { Report("Binding inputs changed; results were not applied to this selection. Review again."); return; }
                LastResult = outcome; _review = outcome.Review;
                if (_review != null)
                {
                    ReviewSummary = "Steam account: " + _review.AccountId + "\nProfile/slot: " + _review.ProfileId + "/" + _review.SlotId +
                        "\nLocal: " + Summary(_review.Local) + "\nCloud cache: " + Summary(_review.Remote) + "\nChoose explicitly. Server synchronization is unverified.";
                }
                else ReviewSummary = "Review consumed or unavailable. Review again for another transfer.";
                Report(outcome.Status + ": " + outcome.Message + (outcome.Review == null ? "" : "\n" + ReviewSummary));
                if (outcome.Review != null && generation == _generation) _onReviewed.Invoke();
            }
            catch (Exception error) { if (this && generation == _generation) Report("Cloud binding failed: " + error.Message); }
            finally { if (ReferenceEquals(_active, active)) _active = null; _busy = false; active.Dispose(); }
        }
        /// <summary>Formats provenance and progress without guessing which valid copy should win.</summary>
        private static string Summary(SaveMetadata metadata) => metadata == null ? "Missing" : metadata.SavedUtc.ToString("O") + " | " + metadata.Progress + " | cheats: " + metadata.CheatsEnabled;
        /// <summary>Retains failures even if an authored listener throws.</summary>
        private void Report(string message)
        { LastMessage = message; try { _onResult.Invoke(message); } catch (Exception error) { LastMessage += " Result listener failed: " + error.Message; } }
    }
}
