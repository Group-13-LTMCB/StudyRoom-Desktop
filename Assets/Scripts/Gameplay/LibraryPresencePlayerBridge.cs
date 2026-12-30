#nullable enable
using CozyFocus.Core;
using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Cầu nối giữa <see cref="ClickToMoveController"/> và <see cref="LibraryPresenceManager"/> trong LibraryRoom:
    /// - Chặn đi tới ghế đã có người ngồi (trả về toast).
    /// - Gọi ClaimSeat khi người chơi ngồi xuống SeatHotspot.
    /// - Gọi VacateSeat khi người chơi đứng dậy.
    /// - Tự động StandUp khi thua tranh chấp ghế.
    /// </summary>
    public sealed class LibraryPresencePlayerBridge : MonoBehaviour
    {
        [SerializeField] private ClickToMoveController? playerController;
        [SerializeField] private LibraryPresenceManager? presenceManager;

        private System.Func<int, bool>? _seatCanClaimGuard;
        private bool _boundPlayer;
        private bool _boundPresence;

        private void OnEnable()
        {
            BindTargets();
        }

        private void Start()
        {
            BindTargets();
        }

        private void OnDisable()
        {
            UnbindTargets();
        }

        private void BindTargets()
        {
            if (playerController == null)
                playerController = FindFirstObjectByType<ClickToMoveController>();
            if (presenceManager == null)
                presenceManager = LibraryPresenceManager.Instance ?? FindFirstObjectByType<LibraryPresenceManager>();

            if (playerController != null && !_boundPlayer)
            {
                _seatCanClaimGuard ??= CanClaimSeat;
                playerController.SeatCanClaimGuard = _seatCanClaimGuard;
                playerController.OnSeatRejected += HandleSeatRejected;
                playerController.OnSeatIdClicked += HandleSeatClaimed;
                playerController.OnSeatVacated += HandleSeatVacated;
                _boundPlayer = true;
            }

            if (presenceManager != null && !_boundPresence)
            {
                presenceManager.OnLocalSeatForceVacated += HandleForceVacate;
                _boundPresence = true;
            }
        }

        private void UnbindTargets()
        {
            if (playerController != null && _boundPlayer)
            {
                if (playerController.SeatCanClaimGuard == _seatCanClaimGuard)
                    playerController.SeatCanClaimGuard = null;
                playerController.OnSeatRejected -= HandleSeatRejected;
                playerController.OnSeatIdClicked -= HandleSeatClaimed;
                playerController.OnSeatVacated -= HandleSeatVacated;
            }
            _boundPlayer = false;

            if (presenceManager != null && _boundPresence)
            {
                presenceManager.OnLocalSeatForceVacated -= HandleForceVacate;
            }
            _boundPresence = false;
        }

        private bool CanClaimSeat(int seatId)
        {
            return presenceManager == null || presenceManager.CanClaimSeat(seatId);
        }

        private void HandleSeatRejected(int seatId)
        {
            presenceManager?.NotifySeatOccupied(seatId);
        }

        private void HandleSeatClaimed(int seatId)
        {
            presenceManager?.ClaimSeat(seatId);
        }

        private void HandleSeatVacated()
        {
            presenceManager?.VacateSeat();
        }

        private void HandleForceVacate()
        {
            if (playerController != null && playerController.IsSeated)
                playerController.StandUp();
        }
    }
}
