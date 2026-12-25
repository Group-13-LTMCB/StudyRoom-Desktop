using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Clickable 2.5D/3D chair hotspot with exact sit position, stand-up position, and table-facing yaw.
    /// Pre-wired on StudyChair (DormRoom) and Seat_01..Seat_20 (LibraryRoom, ready for Task 4.1 Presence).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class SeatHotspot : MonoBehaviour
    {
        [SerializeField] private int seatId = 1;
        [SerializeField] private Transform sitAnchor;
        [SerializeField] private Vector3 standOffset = new Vector3(0f, 0f, -0.45f);
        [SerializeField] private float sitFacingYaw = 0f;

        public int SeatId => seatId;
        public float SitFacingYaw => sitFacingYaw;
        public Vector3 SitPosition => sitAnchor != null ? sitAnchor.position : transform.position;
        public Vector3 StandPosition => transform.position + standOffset;
    }
}
