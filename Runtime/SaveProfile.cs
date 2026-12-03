// IMPORTANT: Follow the active Geurts technical, code, naming, authoring and folder techniques.
using System;
using System.Collections.Generic;
using System.Linq;
using Geurts.GameForge.God;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Authored local gameplay storage policy, separate from God module configuration and Settings preferences.</summary>
    public sealed class SaveProfile : ScriptableObject
    {
        [SerializeField, Tooltip("Stable lowercase snake_case storage identity. Changing it selects a different save directory."), BoxGroup("Storage"), ValidateInput(nameof(ValidId), "Use lowercase snake_case, at most 48 characters.")]
        private string _profileId = "main";
        [SerializeField, Tooltip("Exact required game-state IDs. Every save and load must supply each ID once."), BoxGroup("Participants")]
        private List<string> _participantIds = new List<string> { "player_transform" };
        [SerializeField, Tooltip("Maximum complete file size in bytes. Oversized files are retained and reported."), BoxGroup("Storage"), MinValue(1024), MaxValue(16777216)]
        private int _maximumBytes = 4194304;
        [SerializeField, Tooltip("Maximum named primary slots in this profile. Existing slots can still be overwritten safely."), BoxGroup("Storage"), MinValue(1), MaxValue(128)]
        private int _maximumSlots = 32;
        [SerializeField, Tooltip("Game-owned cheat policy used only for an explicitly requested load. Forbidden rejects cheated saves."), BoxGroup("Gameplay session")]
        private FORGE_CHEAT_POLICY _cheatPolicy = FORGE_CHEAT_POLICY.PLAYER_CHOICE;
        [SerializeField, Tooltip("Whether the game is restoring a multiplayer session. The game remains responsible for authority and replicated state."), BoxGroup("Gameplay session")]
        private bool _multiplayer;
        public string ProfileId => _profileId;
        public IReadOnlyList<string> ParticipantIds => _participantIds?.ToArray() ?? Array.Empty<string>();
        public int MaximumBytes => _maximumBytes;
        public int MaximumSlots => _maximumSlots;
        public FORGE_CHEAT_POLICY CheatPolicy => _cheatPolicy;
        public bool Multiplayer => _multiplayer;

        /// <summary>Checks storage/participant identities without writing, creating folders or repairing authored data.</summary>
        /// <returns>An actionable finding, or null when the authored policy is valid.</returns>
        public string Validate()
        {
            if (!ValidId(_profileId)) return "Profile ID must use lowercase snake_case and contain at most 48 characters.";
            if (_participantIds == null || _participantIds.Count == 0 || _participantIds.Count > 128 || _participantIds.Any(id => !ValidId(id))) return "Supply 1–128 valid participant IDs.";
            if (_participantIds.Distinct(StringComparer.Ordinal).Count() != _participantIds.Count) return "Participant IDs must be unique.";
            if (_maximumBytes < 1024 || _maximumBytes > 16777216) return "Maximum Bytes must be between 1024 and 16777216.";
            if (_maximumSlots < 1 || _maximumSlots > 128) return "Maximum Slots must be between 1 and 128.";
            if (!Enum.IsDefined(typeof(FORGE_CHEAT_POLICY), _cheatPolicy)) return "Choose a supported cheat policy.";
            return null;
        }

        /// <summary>Configures an in-memory profile. Editor callers must use Undo and the owner's guarded asset authoring workflow to persist it.</summary>
        /// <param name="id">Stable profile storage identity.</param>
        /// <param name="participantIds">Exact required participant identities.</param>
        /// <param name="maximumBytes">Complete file-size bound.</param>
        /// <param name="maximumSlots">Primary-slot count bound.</param>
        /// <param name="cheatPolicy">Explicit game-owned restore policy.</param>
        /// <param name="multiplayer">Explicit session multiplayer context.</param>
        public void Configure(string id, IEnumerable<string> participantIds, int maximumBytes = 4194304, int maximumSlots = 32,
            FORGE_CHEAT_POLICY cheatPolicy = FORGE_CHEAT_POLICY.PLAYER_CHOICE, bool multiplayer = false)
        {
            var ids = participantIds?.ToList();
            if (!ValidId(id) || ids == null || ids.Count == 0 || ids.Count > 128 || ids.Any(value => !ValidId(value)) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count ||
                maximumBytes < 1024 || maximumBytes > 16777216 || maximumSlots < 1 || maximumSlots > 128 || !Enum.IsDefined(typeof(FORGE_CHEAT_POLICY), cheatPolicy))
                throw new ArgumentException("Invalid profile policy; existing values were preserved.");
            _profileId = id; _participantIds = ids; _maximumBytes = maximumBytes; _maximumSlots = maximumSlots; _cheatPolicy = cheatPolicy; _multiplayer = multiplayer;
        }

        /// <summary>Checks fixed storage/provider/slot IDs, including reserved Windows device filenames.</summary>
        /// <param name="id">Identity to check without normalizing or renaming it.</param>
        /// <returns>True for a safe lowercase snake_case identity.</returns>
        public static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 48) return false;

            bool needsLetterOrDigit = true;
            foreach (char current in id)
            {
                if ((current >= 'a' && current <= 'z') || (current >= '0' && current <= '9'))
                    needsLetterOrDigit = false;
                else if (current == '_' && !needsLetterOrDigit)
                    needsLetterOrDigit = true;
                else
                    return false;
            }
            if (needsLetterOrDigit) return false;

            if (id.Length == 3) return id != "con" && id != "prn" && id != "aux" && id != "nul";
            if (id.Length == 4 && id[3] >= '1' && id[3] <= '9')
                return !id.StartsWith("com", StringComparison.Ordinal) && !id.StartsWith("lpt", StringComparison.Ordinal);
            return true;
        }

        /// <summary>Validates the authored inputs and creates an independent policy snapshot.</summary>
        /// <returns>The settings used for the admitted persistence operation.</returns>
        internal SavePolicy Freeze()
        { string reason = Validate(); if (reason != null) throw new SaveFailure(SAVE_STATUS.INVALID_REQUEST, reason); return new SavePolicy(_profileId, _participantIds.ToArray(), _maximumBytes, _maximumSlots, _cheatPolicy, _multiplayer); }
    }

    /// <summary>Stores the validated settings required by a persistence operation.</summary>
    internal sealed class SavePolicy
    {
        internal readonly string Id;
        internal readonly string[] Participants;
        internal readonly int MaximumBytes, MaximumSlots;
        internal readonly FORGE_CHEAT_POLICY CheatPolicy;
        internal readonly bool Multiplayer;
        /// <summary>Records the profile settings and the owned participant identifiers.</summary>
        /// <param name="id">The profile storage identity.</param>
        /// <param name="participants">The exact participant identities in authored order.</param>
        /// <param name="maximumBytes">The maximum encoded slot size.</param>
        /// <param name="maximumSlots">The maximum number of primary slots.</param>
        /// <param name="cheatPolicy">The authored policy for gameplay-session provenance.</param>
        /// <param name="multiplayer">Whether game-owned host authority is required.</param>
        internal SavePolicy(string id, string[] participants, int maximumBytes, int maximumSlots, FORGE_CHEAT_POLICY cheatPolicy, bool multiplayer)
        { Id = id; Participants = participants; MaximumBytes = maximumBytes; MaximumSlots = maximumSlots; CheatPolicy = cheatPolicy; Multiplayer = multiplayer; }
    }

    /// <summary>Carries a typed failure through the protected persistence pipeline.</summary>
    internal sealed class SaveFailure : Exception
    {
        internal readonly SAVE_STATUS Status;
        /// <summary>Creates a typed persistence failure with a caller-facing explanation.</summary>
        /// <param name="status">The result status to preserve.</param>
        /// <param name="message">The failure description.</param>
        internal SaveFailure(SAVE_STATUS status, string message) : base(message) { Status = status; }
    }
}
