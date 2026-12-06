using System;
using UnityEngine;

namespace PostSchool.Interaction
{
    /// <summary>
    /// Marks a prop the player can inspect. Descriptions are placeholders until the owner approves final text.
    /// </summary>
    public sealed class Inspectable : MonoBehaviour
    {
        [SerializeField] private string _propId = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField, TextArea] private string _placeholderDescription = string.Empty;

        public event Action<Inspectable> Inspected;

        public string PropId => _propId;

        public string DisplayName => _displayName;

        public string Description => _placeholderDescription;

        public void Configure(string propId, string displayName, string placeholderDescription)
        {
            if (string.IsNullOrWhiteSpace(propId))
            {
                throw new ArgumentException("Inspectable ids must be non-empty.", nameof(propId));
            }

            _propId = propId;
            _displayName = displayName ?? string.Empty;
            _placeholderDescription = placeholderDescription ?? string.Empty;
        }

        private void Awake()
        {
            // Intentionally no propId check here: Inspectables added at runtime (Q, N, Curtain Trigger,
            // schoolbag, set_square) are configured via Configure() immediately after AddComponent(),
            // and Configure() already throws on null/empty ids. Awake() runs before Configure() on
            // active GameObjects, so a check here would falsely report every runtime-created Inspectable.
            // Inspector-placed Inspectables rely on the SerializeField _propId being set by the author.
        }

        public void Inspect()
        {
            Inspected?.Invoke(this);
        }
    }
}
