using System;
using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Clickable door hotspot in DormRoom (or other rooms) that opens the
    /// VNU Campus Map modal when clicked by the player.
    /// </summary>
    public class CampusMapDoorHotspot : MonoBehaviour
    {
        public static event Action OnCampusMapRequested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            OnCampusMapRequested = null;
        }

        public void TriggerOpenMap()
        {
            OnCampusMapRequested?.Invoke();
        }
    }
}
