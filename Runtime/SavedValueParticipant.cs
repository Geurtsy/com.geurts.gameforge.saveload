// IMPORTANT: Follow the active Geurts technical, code, naming, authoring and folder techniques.
using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>Supported authored scalar state kinds; changing kind requires game-owned schema compatibility.</summary>
    public enum SAVE_VALUE_KIND { INTEGER, NUMBER, BOOLEAN, TEXT }

    /// <summary>No-code scalar provider. Standard UnityEvent setters let authored gameplay update its saved value.</summary>
    [AddComponentMenu("Geurts Game Forge/Save and Load/Saved Value")]
    public sealed class SavedValueParticipant : MonoBehaviour, ISaveParticipant
    {
        [SerializeField, Tooltip("Stable ID matching one participant in the Save Profile."), BoxGroup("Saved value")]
        private string _id = "game_value";
        [SerializeField, Tooltip("Exact scalar kind. Loads reject a different saved kind instead of converting it silently."), BoxGroup("Saved value")]
        private SAVE_VALUE_KIND _kind;
        [SerializeField, Tooltip("Current authored or gameplay integer."), BoxGroup("Saved value"), ShowIf("_kind", SAVE_VALUE_KIND.INTEGER)]
        private int _integer;
        [SerializeField, Tooltip("Current finite gameplay number."), BoxGroup("Saved value"), ShowIf("_kind", SAVE_VALUE_KIND.NUMBER)]
        private float _number;
        [SerializeField, Tooltip("Current gameplay boolean."), BoxGroup("Saved value"), ShowIf("_kind", SAVE_VALUE_KIND.BOOLEAN)]
        private bool _boolean;
        [SerializeField, Tooltip("Current gameplay text, limited to 4096 characters."), BoxGroup("Saved value"), ShowIf("_kind", SAVE_VALUE_KIND.TEXT)]
        private string _text = "";
        public string Id => _id;
        public int SchemaVersion => 1;
        public SAVE_VALUE_KIND Kind => _kind;
        public int Integer => _integer;
        public float Number => _number;
        public bool Boolean => _boolean;
        public string Text => _text;

        /// <summary>Configures an explicit in-memory scalar identity without changing its current values.</summary>
        /// <param name="id">Stable participant identity.</param>
        /// <param name="kind">Supported scalar kind.</param>
        public void Configure(string id, SAVE_VALUE_KIND kind)
        { if (!SaveProfile.ValidId(id) || !Enum.IsDefined(typeof(SAVE_VALUE_KIND), kind)) throw new ArgumentException("Supply a valid ID and scalar kind."); _id = id; _kind = kind; }
        /// <summary>Sets the authored integer from a standard UnityEvent or game API.</summary>
        /// <param name="value">New integer state.</param>
        public void SetInteger(int value) { Require(SAVE_VALUE_KIND.INTEGER); _integer = value; }
        /// <summary>Sets the authored finite number from a standard UnityEvent or game API.</summary>
        /// <param name="value">New finite numeric state.</param>
        public void SetNumber(float value) { Require(SAVE_VALUE_KIND.NUMBER); if (!Finite(value)) throw new ArgumentException("Number must be finite."); _number = value; }
        /// <summary>Sets the authored boolean from a standard UnityEvent or game API.</summary>
        /// <param name="value">New boolean state.</param>
        public void SetBoolean(bool value) { Require(SAVE_VALUE_KIND.BOOLEAN); _boolean = value; }
        /// <summary>Sets the authored bounded text from a standard UnityEvent or game API.</summary>
        /// <param name="value">New text state, at most 4096 characters.</param>
        public void SetText(string value) { Require(SAVE_VALUE_KIND.TEXT); if (value == null || value.Length > 4096) throw new ArgumentException("Text must contain at most 4096 characters."); _text = value; }
        /// <summary>Checks all authored state without changing it.</summary>
        /// <returns>An actionable finding or null.</returns>
        public string Validate() => !SaveProfile.ValidId(_id) || !Enum.IsDefined(typeof(SAVE_VALUE_KIND), _kind) ? "Choose a valid participant ID and scalar kind." : !Finite(_number) || _text == null || _text.Length > 4096 ? "Number must be finite and Text limited to 4096 characters." : null;
        /// <summary>Captures the validated scalar state as versioned JSON.</summary>
        /// <returns>The authored scalar kind and saved value state.</returns>
        public string Capture() { string reason = Validate(); if (reason != null) throw new InvalidOperationException(reason); return JsonUtility.ToJson(Read()); }
        /// <summary>Validates the saved schema and scalar kind and prepares a reversible restore.</summary>
        /// <param name="data">The saved scalar JSON.</param>
        /// <returns>The owned step for applying and reverting the value.</returns>
        public ISaveRestoreStep PrepareRestore(string data)
        {
            var value = JsonUtility.FromJson<ValueData>(data);
            if (value == null || value.schema != 1 || value.kind != _kind || !Finite(value.number) || value.text == null || value.text.Length > 4096 || Validate() != null) throw new ArgumentException("Saved value has an invalid schema, different kind, non-finite number or oversized text.");
            return new ValueStep(this, Read(), value);
        }
        /// <summary>Snapshots the current scalar state in the supported schema.</summary>
        /// <returns>The scalar kind and captured fields.</returns>
        private ValueData Read() => new ValueData { schema = 1, kind = _kind, integer = _integer, number = _number, boolean = _boolean, text = _text };
        /// <summary>Writes the prepared scalar state while its target and kind are still available.</summary>
        /// <param name="value">The prepared scalar data to restore.</param>
        private void Write(ValueData value)
        { if (!this || _kind != value.kind) throw new InvalidOperationException("Scalar target was destroyed or its kind changed."); _integer = value.integer; _number = value.number; _boolean = value.boolean; _text = value.text; }
        /// <summary>Rejects setters that do not match the authored scalar kind.</summary>
        /// <param name="kind">The kind required by the requested setter.</param>
        private void Require(SAVE_VALUE_KIND kind) { if (_kind != kind) throw new InvalidOperationException("This setter requires the authored " + kind + " kind."); }
        /// <summary>Checks whether the numeric field can be stored as finite data.</summary>
        /// <param name="value">The number to validate.</param>
        /// <returns>Whether the number is finite.</returns>
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        /// <summary>Stores the versioned scalar payload and the authored kind.</summary>
        [Serializable] private sealed class ValueData { public int schema; public SAVE_VALUE_KIND kind; public int integer; public float number; public bool boolean; public string text; }
        /// <summary>Owns the reversible before and after values for one scalar restoration.</summary>
        private sealed class ValueStep : ISaveRestoreStep
        {
            private readonly SavedValueParticipant _target;
            private readonly ValueData _before, _after;
            /// <summary>Creates a step scoped to the existing scalar participant.</summary>
            /// <param name="target">The participant that owns the value.</param>
            /// <param name="before">The scalar state before restore.</param>
            /// <param name="after">The validated saved scalar state.</param>
            internal ValueStep(SavedValueParticipant target, ValueData before, ValueData after) { _target = target; _before = before; _after = after; }
            /// <summary>Applies the prepared scalar state to the existing participant.</summary>
            public void Apply() => _target.Write(_after);
            /// <summary>Restores the scalar state captured during preparation.</summary>
            public void Rollback() => _target.Write(_before);
        }
    }
}
