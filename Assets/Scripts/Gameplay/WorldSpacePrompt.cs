using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Represents an interactive world-space hotspot (e.g. Study desk, Closet, Invite Squad).
    /// Handles gentle hover/pulse animation of the anchor dot.
    /// </summary>
    public class WorldSpacePrompt : MonoBehaviour
    {
        [Header("Hotspot Settings")]
        [SerializeField] private string title = "Study";
        [SerializeField] private string description = "Sit at your desk";
        [SerializeField] private Transform anchorDot;

        [Header("Animation")]
        [SerializeField] private bool pulseAnchor = true;
        [SerializeField] private float pulseSpeed = 2.5f;
        [SerializeField] private float pulseScaleAmount = 0.15f;

        private Vector3 initialAnchorScale;

        private void Start()
        {
            if (anchorDot != null)
            {
                initialAnchorScale = anchorDot.localScale;
            }
        }

        private void Update()
        {
            if (pulseAnchor && anchorDot != null)
            {
                float factor = 1.0f + Mathf.Sin(Time.time * pulseSpeed) * pulseScaleAmount;
                anchorDot.localScale = initialAnchorScale * factor;
            }
        }

        public string Title => title;
        public string Description => description;
    }
}
