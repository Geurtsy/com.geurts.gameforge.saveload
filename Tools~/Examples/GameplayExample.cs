// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Geurts.GameForge.God;
using Geurts.GameForge.SaveLoad;

/// <summary>Explicit game-owned scalar example; an authored profile must require the score participant ID.</summary>
public static class GeurtsGameForgeSaveLoadGameplayExample
{
    /// <summary>Resolves the current enabled capability without starting or installing a provider.</summary>
    /// <returns>The active persistence service, or an actionable exception.</returns>
    public static ISaveLoadService Service()
    {
        if (BrickHost.Current == null || !BrickHost.Current.TryGet<ISaveLoadService>(out var service) || !service.Available)
            throw new InvalidOperationException("Enable God and Save and Load first.");
        return service;
    }
    /// <summary>Explicitly saves the supplied game-owned score on Unity's main thread.</summary>
    /// <param name="profile">Authored profile requiring exactly score.</param>
    /// <param name="slot">Exact named slot.</param>
    /// <param name="state">The game's current score provider.</param>
    /// <param name="cancellation">Caller-owned cancellation.</param>
    /// <returns>The actual committed-save result.</returns>
    public static Task<SaveResult> SaveAsync(SaveProfile profile, string slot, ScoreParticipant state, CancellationToken cancellation = default)
        => SaveAsync(Service(), profile, slot, state, cancellation);

        /// <summary>Saves using the caller-supplied ready service; does not start or install a provider.</summary>
        /// <param name="service">Existing game-owned service, or a real isolated service for tests.</param>
        /// <param name="profile">Profile requiring score.</param>
        /// <param name="slot">Exact named slot.</param>
        /// <param name="state">Game-owned score participant.</param>
        /// <param name="cancellation">Caller-owned cancellation.</param>
        /// <returns>The actual committed-save result.</returns>
        public static Task<SaveResult> SaveAsync(ISaveLoadService service, SaveProfile profile, string slot, ScoreParticipant state, CancellationToken cancellation = default)
            => service.SaveAsync(profile, slot, new ISaveParticipant[] { state }, new SaveMetadata("Game-owned progress"), cancellation);

        /// <summary>Restores score through the supplied service and returns its actual result.</summary>
        /// <param name="service">Existing game-owned service, supplied on Unity's main thread.</param>
        /// <param name="profile">Profile requiring score.</param>
        /// <param name="slot">Exact named slot.</param>
        /// <param name="state">Score participant to restore.</param>
        /// <returns>The completed restore or failure result.</returns>
        public static Task<SaveResult> LoadAsync(ISaveLoadService service, SaveProfile profile, string slot, ScoreParticipant state)
            => service.LoadAsync(profile, slot, new ISaveParticipant[] { state });

    /// <summary>One explicit game-owned provider with reversible restoration and no arbitrary graph serialization.</summary>
    public sealed class ScoreParticipant : ISaveParticipant
    {
        public string Id => "score";
        public int SchemaVersion => 1;
        public int Value { get; set; }
        /// <summary>Captures the game's score in schema 1.</summary>
        /// <returns>Invariant integer text.</returns>
        public string Capture() => Value.ToString(CultureInfo.InvariantCulture);
        /// <summary>Validates data and captures rollback state without changing the score.</summary>
        /// <param name="data">Migrated schema-1 score text.</param>
        /// <returns>A reversible score mutation.</returns>
        public ISaveRestoreStep PrepareRestore(string data)
        {
            if (!int.TryParse(data, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) throw new ArgumentException("Invalid score data.");
            return new ScoreStep(this, Value, value);
        }
        /// <summary>Retains the prior score so a failed transaction can reverse its owned mutation.</summary>
        private sealed class ScoreStep : ISaveRestoreStep
        {
            private readonly ScoreParticipant _state;
            private readonly int _before, _after;
            /// <summary>Captures the exact before/after values without changing game state.</summary>
            /// <param name="state">Participant owned by the game.</param>
            /// <param name="before">Rollback value.</param>
            /// <param name="after">Validated restored value.</param>
            internal ScoreStep(ScoreParticipant state, int before, int after) { _state = state; _before = before; _after = after; }
            /// <summary>Applies the prepared score.</summary>
            public void Apply() { _state.Value = _after; }
            /// <summary>Restores the previously captured score.</summary>
            public void Rollback() { _state.Value = _before; }
        }
    }
}
