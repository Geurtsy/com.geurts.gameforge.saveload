// IMPORTANT: Follow the active Geurts technical, code, naming, authoring and folder techniques.
using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Geurts.GameForge.SaveLoad
{
    /// <summary>No-code provider for one explicitly assigned transform's local position, rotation and scale.</summary>
    [AddComponentMenu("Geurts Game Forge/Save and Load/Saved Transform")]
    public sealed class SavedTransformParticipant : MonoBehaviour, ISaveParticipant
    {
        [SerializeField, Tooltip("Stable ID matching one participant in the Save Profile."), BoxGroup("Saved transform"), ValidateInput(nameof(IsValidId), "Use lowercase snake_case.")]
        private string _id = "player_transform";
        [SerializeField, Tooltip("Exact existing transform to capture and restore. Its parent must remain unchanged during restoration."), BoxGroup("Saved transform"), Required]
        private Transform _target;
        public string Id => _id;
        public int SchemaVersion => 1;
        public Transform Target => _target;

        /// <summary>Sets explicit runtime inputs; persistent Editor edits must use the guarded inspector/Undo workflow.</summary>
        /// <param name="id">Stable participant identity.</param>
        /// <param name="target">Exact transform whose local state is owned by this provider.</param>
        public void Configure(string id, Transform target)
        { if (!SaveProfile.ValidId(id) || !target) throw new ArgumentException("Supply a valid ID and an existing transform."); _id = id; _target = target; }

        /// <summary>Checks the authored provider without moving objects or repairing references.</summary>
        /// <returns>An actionable finding, or null for valid inputs.</returns>
        public string Validate() => !SaveProfile.ValidId(_id) ? "Assign a valid participant ID." : !_target ? "Assign the existing transform to save." : null;

        /// <summary>Captures the target's current local transform as versioned JSON.</summary>
        /// <returns>The captured local position, rotation and scale payload.</returns>
        public string Capture() { RequireTarget(); return JsonUtility.ToJson(Read(_target)); }
        /// <summary>Validates saved transform data and snapshots reversible state for the existing target.</summary>
        /// <param name="data">The saved local transform JSON.</param>
        /// <returns>An application and rollback step for the reviewed target and parent.</returns>
        public ISaveRestoreStep PrepareRestore(string data)
        {
            RequireTarget(); var value = JsonUtility.FromJson<TransformData>(data);
            if (value == null || value.schema != 1 || !Finite(value.position) || !Finite(value.scale) || !Finite(value.rotation.x) || !Finite(value.rotation.y) || !Finite(value.rotation.z) || !Finite(value.rotation.w) ||
                Math.Abs(value.rotation.x * value.rotation.x + value.rotation.y * value.rotation.y + value.rotation.z * value.rotation.z + value.rotation.w * value.rotation.w - 1f) > 0.001f)
                throw new ArgumentException("Transform data must contain schema 1 and finite local values with a normalized rotation.");
            return new TransformStep(_target, _target.parent, Read(_target), value);
        }
        /// <summary>Rejects an invalid authored participant or missing target.</summary>
        private void RequireTarget() { string reason = Validate(); if (reason != null) throw new InvalidOperationException(reason); }
        /// <summary>Checks an authored transform participant identity.</summary>
        /// <param name="value">The identity to validate.</param>
        /// <returns>Whether the identity meets the save profile rules.</returns>
        private static bool IsValidId(string value) => SaveProfile.ValidId(value);
        /// <summary>Checks whether one scalar component can be stored as finite data.</summary>
        /// <param name="value">The component to validate.</param>
        /// <returns>Whether the component is finite.</returns>
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        /// <summary>Checks that every component of a saved vector is finite.</summary>
        /// <param name="value">The position or scale to validate.</param>
        /// <returns>Whether all three components are finite.</returns>
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        /// <summary>Snapshots the target's local transform in the supported schema.</summary>
        /// <param name="target">The existing authored transform.</param>
        /// <returns>The captured local transform data.</returns>
        private static TransformData Read(Transform target) => new TransformData { schema = 1, position = target.localPosition, rotation = target.localRotation, scale = target.localScale };
        /// <summary>Stores the versioned local transform payload.</summary>
        [Serializable] private sealed class TransformData { public int schema; public Vector3 position, scale; public Quaternion rotation; }
        /// <summary>Has the target's before and after transforms for an owned reversible restore.</summary>
        private sealed class TransformStep : ISaveRestoreStep
        {
            private readonly Transform _target, _parent;
            private readonly TransformData _before, _after;
            /// <summary>Creates a restore step scoped to the current target and parent.</summary>
            /// <param name="target">The existing transform being restored.</param>
            /// <param name="parent">The parent observed during preparation.</param>
            /// <param name="before">The local transform to restore on rollback.</param>
            /// <param name="after">The validated saved local transform.</param>
            internal TransformStep(Transform target, Transform parent, TransformData before, TransformData after) { _target = target; _parent = parent; _before = before; _after = after; }
            /// <summary>Applies the reviewed local transform data.</summary>
            public void Apply() => Write(_after);
            /// <summary>Restores the local transform captured during preparation.</summary>
            public void Rollback() => Write(_before);
            /// <summary>Writes local values only while the same target and parent can accept them.</summary>
            /// <param name="value">The local transform values to write.</param>
            private void Write(TransformData value)
            {
                if (!_target || _target.parent != _parent) throw new InvalidOperationException("The restore target was destroyed or its parent changed. Recover the game-owned scene explicitly.");
                _target.localPosition = value.position; _target.localRotation = value.rotation; _target.localScale = value.scale;
            }
        }
    }
}
