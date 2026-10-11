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

        /// <inheritdoc/>
        public string Capture() { RequireTarget(); return JsonUtility.ToJson(Read(_target)); }
        /// <inheritdoc/>
        public ISaveRestoreStep PrepareRestore(string data)
        {
            RequireTarget(); var value = JsonUtility.FromJson<TransformData>(data);
            if (value == null || value.schema != 1 || !Finite(value.position) || !Finite(value.scale) || !Finite(value.rotation.x) || !Finite(value.rotation.y) || !Finite(value.rotation.z) || !Finite(value.rotation.w) ||
                Math.Abs(value.rotation.x * value.rotation.x + value.rotation.y * value.rotation.y + value.rotation.z * value.rotation.z + value.rotation.w * value.rotation.w - 1f) > 0.001f)
                throw new ArgumentException("Transform data must contain schema 1 and finite local values with a normalized rotation.");
            return new TransformStep(_target, _target.parent, Read(_target), value);
        }
        private void RequireTarget() { string reason = Validate(); if (reason != null) throw new InvalidOperationException(reason); }
        private static bool IsValidId(string value) => SaveProfile.ValidId(value);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static TransformData Read(Transform target) => new TransformData { schema = 1, position = target.localPosition, rotation = target.localRotation, scale = target.localScale };
        [Serializable] private sealed class TransformData { public int schema; public Vector3 position, scale; public Quaternion rotation; }
        private sealed class TransformStep : ISaveRestoreStep
        {
            private readonly Transform _target, _parent;
            private readonly TransformData _before, _after;
            internal TransformStep(Transform target, Transform parent, TransformData before, TransformData after) { _target = target; _parent = parent; _before = before; _after = after; }
            public void Apply() => Write(_after);
            public void Rollback() => Write(_before);
            private void Write(TransformData value)
            {
                if (!_target || _target.parent != _parent) throw new InvalidOperationException("The restore target was destroyed or its parent changed. Recover the game-owned scene explicitly.");
                _target.localPosition = value.position; _target.localRotation = value.rotation; _target.localScale = value.scale;
            }
        }
    }
}
