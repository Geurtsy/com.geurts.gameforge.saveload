// IMPORTANT: Follow the active Geurts technical, code, naming, authoring, bootstrap and folder techniques.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Events;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Authored explicit save/load controls and optional interval autosave over the same public service.</summary>
    [AddComponentMenu("Geurts Game Forge/Save and Load/Save Load Binding")]
    public sealed class SaveLoadBinding : MonoBehaviour
    {
        [SerializeField, Tooltip("Exact profile defining the participant set, local namespace, limits and game-owned policy."), BoxGroup("Save controls"), Required]
        private SaveProfile _profile;
        [SerializeField, Tooltip("Exact named slot used by the standard Save and Load controls."), BoxGroup("Save controls")]
        private string _slotId = "slot_1";
        [SerializeField, Tooltip("Explicit scene components implementing ISaveParticipant; each profile ID is required once."), BoxGroup("Save controls")]
        private List<MonoBehaviour> _participants = new List<MonoBehaviour>();
        [SerializeField, Tooltip("Game-owned progress text captured on the next save."), BoxGroup("Save controls"), MultiLineProperty]
        private string _progress = "";
        [SerializeField, Tooltip("Zero disables autosave. A positive interval deliberately saves this binding's slot while active in gameplay. No quit, scene-load or startup save is inferred."), BoxGroup("Autosave"), MinValue(0)]
        private float _autosaveSeconds = default;
        [SerializeField, Tooltip("Invoked only after a successful committed save."), FoldoutGroup("Results")]
        private UnityEvent _onSaved = new UnityEvent();
        [SerializeField, Tooltip("Invoked only after a completed gameplay restore."), FoldoutGroup("Results")]
        private UnityEvent _onLoaded = new UnityEvent();
        [SerializeField, Tooltip("Invoked for actual failures; inspect Last Message for the remedy. Cancelled and busy calls do not count as successful work."), FoldoutGroup("Results")]
        private UnityEvent _onFailed = new UnityEvent();
        private CancellationTokenSource _active;
        private int _generation;
        private bool _working;
        private Coroutine _autosaveTimer;
        private WaitForSecondsRealtime _autosaveWait;
        private double _autosaveStartedAt;
        private double _autosaveElapsed;
        private bool _autosavePaused;
        public SaveProfile Profile => _profile;
        public string SlotId => _slotId;
        public IReadOnlyList<MonoBehaviour> Participants => _participants?.ToArray() ?? Array.Empty<MonoBehaviour>();
        [ShowInInspector, ReadOnly, FoldoutGroup("Results")] public string LastMessage { get; private set; } = "No operation requested.";
        [ShowInInspector, ReadOnly, FoldoutGroup("Results")] public SAVE_STATUS LastStatus { get; private set; } = SAVE_STATUS.UNAVAILABLE;
        public SaveResult LastResult { get; private set; }
        [ShowInInspector, ReadOnly, BoxGroup("Autosave")] public bool AutosavePaused => _autosavePaused;

        /// <summary>Checks exact authored targets without loading scenes, acquiring providers or writing data.</summary>
        /// <returns>An actionable finding, or null for a valid binding.</returns>
        public string Validate()
        {
            if (!_profile) return "Assign a Save Profile.";
            string reason = _profile.Validate(); if (reason != null) return reason;
            if (!SaveProfile.ValidId(_slotId)) return "Choose a valid lowercase snake_case slot ID.";
            if (_participants == null || _participants.Any(item => !item || !(item is ISaveParticipant))) return "Assign existing components implementing ISaveParticipant.";
            var providers = _participants.Cast<ISaveParticipant>().ToArray();
            if (providers.Length != _profile.ParticipantIds.Count || providers.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != providers.Length || providers.Any(item => !_profile.ParticipantIds.Contains(item.Id) || item.SchemaVersion < 1)) return "Supply each profile participant ID exactly once.";
            if (_progress == null || _progress.Length > 2000 || float.IsNaN(_autosaveSeconds) || float.IsInfinity(_autosaveSeconds) || _autosaveSeconds < 0) return "Progress is limited to 2000 characters; autosave must be finite and nonnegative.";
            foreach (var provider in providers)
            { reason = provider is SavedTransformParticipant transform ? transform.Validate() : provider is SavedValueParticipant value ? value.Validate() : null; if (reason != null) return provider.Id + ": " + reason; }
            return null;
        }

        /// <summary>Configures explicit runtime targets; Editor persistence requires normal guarded authoring and Undo.</summary>
        /// <param name="profile">Exact authored profile.</param>
        /// <param name="slotId">Exact named slot.</param>
        /// <param name="participants">Explicit components supplying the profile's provider set.</param>
        public void Configure(SaveProfile profile, string slotId, IEnumerable<MonoBehaviour> participants)
        { if (!profile || !SaveProfile.ValidId(slotId) || participants == null) throw new ArgumentException("Assign an existing profile, valid slot and explicit participants."); _profile = profile; _slotId = slotId; _participants = participants.ToList(); }
        /// <summary>Sets bounded game-owned progress for subsequent captures, including from a standard UnityEvent.</summary>
        /// <param name="progress">New progress text, at most 2000 characters.</param>
        public void SetProgress(string progress) { if (progress == null || progress.Length > 2000) throw new ArgumentException("Progress is limited to 2000 characters."); _progress = progress; }
        /// <summary>Requests the standard explicit save control; actual completion invokes On Saved.</summary>
        public async void Save() { await Execute(true, SAVE_SOURCE.PRIMARY); }
        /// <summary>Requests the standard explicit primary restore; actual completion invokes On Loaded.</summary>
        public async void Load() { await Execute(false, SAVE_SOURCE.PRIMARY); }
        /// <summary>Explicitly restores the prior successful backup. It never overwrites or deletes the primary.</summary>
        public async void LoadBackup() { await Execute(false, SAVE_SOURCE.BACKUP); }
        /// <summary>Cancels outstanding binding work and drops late results; already committed saves remain on disk.</summary>
        public void Cancel()
        {
            StopAutosaveTimer();
            _autosaveElapsed = 0;
            _autosavePaused = true;
            _generation++;
            _active?.Cancel();
            _active?.Dispose();
            _active = null;
            _working = false;
            LastStatus = SAVE_STATUS.CANCELLED;
            LastMessage = "Binding work cancelled and autosave paused; previously committed data remains.";
        }
        /// <summary>Explicitly resumes the already authored interval after a failure or cancellation. It does not immediately save.</summary>
        public void ResumeAutosave()
        {
            StopAutosaveTimer();
            _autosaveElapsed = 0;
            _autosavePaused = false;
            StartAutosaveTimer();
        }

        /// <summary>Starts the authored autosave interval from a clean state.</summary>
        private void OnEnable() => ResumeAutosave();

        /// <summary>Cancels the binding's pending work and its timer when disabled.</summary>
        private void OnDisable() => Cancel();

        /// <summary>Waits once for the remaining unscaled interval while the binding can admit work.</summary>
        private void StartAutosaveTimer()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || _working || _autosavePaused || _autosaveTimer != null ||
                !(_autosaveSeconds > 0) || float.IsPositiveInfinity(_autosaveSeconds)) return;

            _autosaveWait ??= new WaitForSecondsRealtime(0);
            _autosaveWait.waitTime = (float)Math.Max(0, _autosaveSeconds - _autosaveElapsed);
            _autosaveStartedAt = Time.realtimeSinceStartupAsDouble;
            _autosaveTimer = StartCoroutine(SaveWhenDue());
        }

        /// <summary>Releases the wait while retaining time already spent idle for the next eligible operation.</summary>
        private void StopAutosaveTimer()
        {
            if (_autosaveTimer == null) return;

            _autosaveElapsed += Time.realtimeSinceStartupAsDouble - _autosaveStartedAt;
            StopCoroutine(_autosaveTimer);
            _autosaveTimer = null;
            _autosaveWait.Reset();
        }

        /// <summary>Requests one ordinary save at the deadline and lets operation completion schedule the next interval.</summary>
        /// <returns>The reusable realtime wait until the binding can request its scheduled save.</returns>
        private IEnumerator SaveWhenDue()
        {
            yield return _autosaveWait;
            _autosaveTimer = null;
            _autosaveElapsed = 0;
            Save();
        }
        /// <summary>Resolves the current service and runs one explicitly requested save or load.</summary>
        /// <param name="save">Whether to capture a save or restore it.</param>
        /// <param name="source">The primary or backup selected for loading.</param>
        /// <returns>The task that completes after result handling.</returns>
        private async Task Execute(bool save, SAVE_SOURCE source)
        {
            if (!Application.isPlaying || !isActiveAndEnabled) { Set(new SaveResult(SAVE_STATUS.UNAVAILABLE, "Standard gameplay controls require an active binding in Play Mode."), save); return; }
            if (_working) { LastStatus = SAVE_STATUS.BUSY; LastMessage = "This binding has an active operation; the request was not queued."; return; }
            string reason = Validate(); if (reason != null) { Set(new SaveResult(SAVE_STATUS.INVALID_REQUEST, reason), save); return; }
            if (BrickHost.Current == null || !BrickHost.Current.TryGet<ISaveLoadService>(out var service) || !service.Available)
            { Set(new SaveResult(SAVE_STATUS.UNAVAILABLE, "Enable Save and Load and God before requesting gameplay persistence."), save); return; }
            int generation = ++_generation; _working = true; var active = new CancellationTokenSource(); _active = active;
            StopAutosaveTimer();
            try
            {
                var providers = _participants.Cast<ISaveParticipant>().ToArray();
                SaveResult result = save ? await service.SaveAsync(_profile, _slotId, providers, new SaveMetadata(_progress), active.Token) : await service.LoadAsync(_profile, _slotId, providers, source, active.Token);
                if (this && generation == _generation && isActiveAndEnabled) Set(result, save);
            }
            catch (Exception error) { if (this && generation == _generation) Set(new SaveResult(SAVE_STATUS.PROVIDER_FAILED, "Binding operation failed: " + error.Message), save); }
            finally
            {
                if (generation == _generation)
                {
                    _working = false;
                    _active = null;
                    active.Dispose();
                    StartAutosaveTimer();
                }
            }
        }
        /// <summary>Records the outcome, pauses autosave when appropriate and raises the authored event.</summary>
        /// <param name="result">The result to publish.</param>
        /// <param name="save">Whether a successful result represents a save.</param>
        private void Set(SaveResult result, bool save)
        {
            LastResult = result; LastStatus = result.Status; LastMessage = result.Message;
            if (!result.Succeeded && result.Status != SAVE_STATUS.BUSY)
            {
                _autosavePaused = true;
                StopAutosaveTimer();
            }
            try { if (result.Succeeded) { if (save) _onSaved.Invoke(); else _onLoaded.Invoke(); } else if (result.Status != SAVE_STATUS.CANCELLED && result.Status != SAVE_STATUS.BUSY) _onFailed.Invoke(); }
            catch (Exception error) { LastMessage += " Result listener failed: " + error.Message; }
        }
    }
}
