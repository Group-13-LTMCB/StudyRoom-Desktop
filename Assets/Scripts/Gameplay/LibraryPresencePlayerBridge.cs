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

        private void OnEnable()
        {
            if (playerController == null)
                playerController = FindFirstObjectByType<ClickToMoveController>();
            if (presenceManager == null)
                presenceManager = LibraryPresenceManager.Instance ?? FindFirstObjectByType<LibraryPresenceManager>();

            if (playerController != null)
            {
                playerController.SeatCanClaimGuard = CanClaimSeat;
                playerController.OnSeatRejected += HandleSeatRejected;
                playerController.OnSeatIdClicked += HandleSeatClaimed;
                playerController.OnSeatVacated += HandleSeatVacated;
            }

            if (presenceManager != null)
            {
                presenceManager.OnLocalSeatForceVacated += HandleForceVacate;
            }
        }

        private void OnDisable()
        {
            if (playerController != null)
            {
                if (playerController.SeatCanClaimGuard == (System.Func<int, bool>)CanClaimSeat)
                    playerController.SeatCanClaimGuard = null;
                playerController.OnSeatRejected -= HandleSeatRejected;
                playerController.OnSeatIdClicked -= HandleSeatClaimed;
                playerController.OnSeatVacated -= HandleSeatVacated;
            }

            if (presenceManager != null)
            {
                presenceManager.OnLocalSeatForceVacated -= HandleForceVacate;
            }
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
