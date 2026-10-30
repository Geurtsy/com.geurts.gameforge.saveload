// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Events;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>No-code optional Steam cloud controls connected to one existing local Save Load Binding.</summary>
    [AddComponentMenu("Geurts Game Forge/Save and Load/Optional Steam Cloud")]
    public sealed class SaveCloudBinding : MonoBehaviour
    {
        [SerializeField, Tooltip("Existing local save control. Cloud uses only its exact profile and slot; participants and ordinary local saving stay with that control."), Required, ForgeSection("Cloud scope"), BoxGroup("Cloud scope/Values", false)]
        private SaveLoadBinding _saving;
        [SerializeField, Tooltip("Reports actual outcomes. Cache acknowledgement never means verified Steam server synchronization."), ForgeSection("Results"), BoxGroup("Results/Values", false)]
        private UnityEvent<string> _result = new UnityEvent<string>();
        private SaveCloudSession _session;
        private SaveCloudReview _review;
        private CancellationTokenSource _active;
        private int _generation;
        private bool _busy;
        private SaveProfile _scopeProfile;
        private string _scopeSlot;
        public bool CloudEnabled => _session?.Enabled == true;
        [ShowInInspector, ReadOnly, ForgeSection("Results"), BoxGroup("Results/Values", false)]
        public string LastMessage { get; private set; } = "Steam cloud is off. Ordinary local saving is available.";
        [ShowInInspector, ReadOnly, ForgeSection("Review both copies"), BoxGroup("Review both copies/Values", false), MultiLineProperty]
        public string ReviewSummary => _review?.Summary ?? "No current review. Enabling cloud uploads nothing. Review this exact slot before choosing a copy.";
        /// <summary>Validates the authored reference without enabling cloud, contacting Steam or reading local saves.</summary>
        public string ConfigurationIssue() => !_saving ? "Assign the existing local Save Load Binding." : !_saving.Profile ? "Assign a valid profile to the local save control." : _saving.Profile.Validate() ?? (!SaveProfile.ValidId(_saving.SlotId) ? "Choose a valid local slot ID." : null);
        /// <summary>Configures the reference through the supported code path; persistent authoring requires ordinary Undo.</summary>
        public void Configure(SaveLoadBinding saving) { if (CloudEnabled || _busy) throw new InvalidOperationException("Disable cloud before changing its local control."); _saving = saving; }
        /// <summary>Explicitly opts one current Steam account into this scope. No existing save is uploaded.</summary>
        [Button("Enable Steam cloud for this slot"), ForgeSection("Cloud scope"), BoxGroup("Cloud scope/Values", false)]
        public void EnableSteamCloud()
        {
            if (!Application.isPlaying || !isActiveAndEnabled) { Report("Cloud controls require an active component during Play or in the player. Local saving remains independent."); return; }
            if (_busy) { Report("Wait for the active cloud operation before enabling."); return; }
            string issue = ConfigurationIssue(); if (issue != null) { Report(issue); return; }
            if (BrickHost.Current?.TryGet<ISaveCloudService>(out var service) != true) { Report("Enable Save and Load before enabling its optional cloud control."); return; }
            DisableCloud(); _scopeProfile = _saving.Profile; _scopeSlot = _saving.SlotId;
            try
            {
                _session = service.CreateSession(_scopeProfile, _scopeSlot); var result = _session.Enable();
                if (result.Succeeded && _session.Account.ProviderId != "steam") { DisableCloud(); Report("The selected provider is not Steam. No data was transferred."); return; }
                Report(result.Status + ": " + result.Message);
            }
            catch (Exception error) { DisableCloud(); Report("Cloud enable failed: " + error.Message); }
        }
        /// <summary>Explicitly withdraws cloud consent without changing the ordinary local save control or deleting any copy.</summary>
        [Button("Disable Steam cloud"), ForgeSection("Cloud scope"), BoxGroup("Cloud scope/Values", false)]
        public void DisableCloud()
        {
            _generation++; _active?.Cancel(); _active?.Dispose(); _active = null; _session?.Dispose(); _session = null; _review = null; _busy = false;
            LastMessage = "Steam cloud is off. Copies are retained. Any write already dispatched may still finish; disablement does not undo native I/O.";
        }
        /// <summary>Reads both copies and shows timestamps/checksums, without changing saves or gameplay.</summary>
        [Button("Review local and Steam cloud copies"), ForgeSection("Review both copies"), BoxGroup("Review both copies/Values", false)]
        public async void ReviewCopies() { await Execute(0); }
        /// <summary>Explicitly selects reviewed local data, including when it replaces a different reviewed cloud copy.</summary>
        [Button("Keep reviewed LOCAL copy in cloud (replace cloud)"), ForgeSection("Choose reviewed copy"), BoxGroup("Choose reviewed copy/Values", false)]
        public async void UploadReviewedLocal() { await Execute(1); }
        /// <summary>Explicitly selects reviewed cloud data; imports locally with backup but does not restore gameplay.</summary>
        [Button("Keep reviewed CLOUD copy locally (backup local)"), ForgeSection("Choose reviewed copy"), BoxGroup("Choose reviewed copy/Values", false)]
        public async void ImportReviewedCloud() { await Execute(2); }
        /// <summary>Runs the same public service path used by code, retaining scope and rejecting late UI completions.</summary>
        private async Task Execute(int operation)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || _session == null || !CloudEnabled) { Report("Explicitly enable Steam cloud for this slot first. Local saving remains available."); return; }
            if (_busy) { Report("A cloud operation is pending; no request was queued."); return; }
            if (!_saving || _saving.Profile != _scopeProfile || _saving.SlotId != _scopeSlot) { DisableCloud(); Report("The local save scope changed. Enable and review the new scope explicitly."); return; }
            _busy = true; int generation = _generation; var active = new CancellationTokenSource(); _active = active;
            try
            {
                var outcome = operation == 0 ? await _session.ReviewAsync(active.Token) : operation == 1 ? await _session.UploadReviewedAsync(_review, active.Token) : await _session.ImportReviewedAsync(_review, active.Token);
                if (!this || !isActiveAndEnabled || generation != _generation) return;
                _review = outcome.Review; Report(outcome.Result.Status + ": " + outcome.Result.Message);
            }
            catch (Exception error) { if (this && generation == _generation) { _review = null; Report("Cloud control failed: " + error.Message); } }
            finally { if (generation == _generation) { _active = null; _busy = false; active.Dispose(); } }
        }
        /// <summary>Retains failure/status independently of listeners and optional Diagnostics.</summary>
        private void Report(string message) { LastMessage = message; try { _result.Invoke(message); } catch (Exception error) { LastMessage += " Result listener failed: " + error.Message; } }
        /// <summary>Withdraws consent and pending UI work when this control leaves its owning scene.</summary>
        private void OnDisable() { DisableCloud(); }
    }
}
