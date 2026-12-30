using System;
using System.Collections.Generic;
using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Marks a named spawn location inside a room scene (e.g. "default", "from_dorm", "from_library").
    /// Also holds the minimal static pending spawn ID across scene transitions.
    /// </summary>
    public class SpawnPoint : MonoBehaviour
    {
        public const string DefaultSpawnId = "default";

        [SerializeField] private string spawnId = DefaultSpawnId;

        private static string _pendingSpawnId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _pendingSpawnId = null;
        }

        public string SpawnId => string.IsNullOrWhiteSpace(spawnId) ? DefaultSpawnId : spawnId.Trim();

        public static string PendingSpawnId => _pendingSpawnId;
        public static bool HasPendingSpawn => !string.IsNullOrWhiteSpace(_pendingSpawnId);

        public static void SetPendingSpawn(string id)
        {
            _pendingSpawnId = string.IsNullOrWhiteSpace(id) ? DefaultSpawnId : id.Trim();
        }

        public static string ConsumePendingSpawn()
        {
            string id = _pendingSpawnId;
            _pendingSpawnId = null;
            return id;
        }

        public static void ClearPendingSpawn()
        {
            _pendingSpawnId = null;
        }

        /// <summary>
        /// Finds the best matching SpawnPoint in the currently loaded scene for the given ID.
        /// </summary>
        public static SpawnPoint FindBestMatch(string requestedId)
        {
            SpawnPoint[] points = FindObjectsByType<SpawnPoint>(FindObjectsSortMode.None);
            if (points == null || points.Length == 0)
                return null;

            var ids = new string[points.Length];
            for (int i = 0; i < points.Length; i++)
                ids[i] = points[i].SpawnId;

            int index = ResolveSpawnIndex(ids, requestedId, DefaultSpawnId);
            return index >= 0 ? points[index] : null;
        }

        /// <summary>
        /// Pure resolution helper: matches requestedId (case-insensitive), then fallbackId,
        /// then index 0 when available; returns -1 if the list is empty.
        /// </summary>
        public static int ResolveSpawnIndex(
            IReadOnlyList<string> availableIds,
            string requestedId,
            string fallbackId = DefaultSpawnId)
        {
            if (availableIds == null || availableIds.Count == 0)
                return -1;

            if (!string.IsNullOrWhiteSpace(requestedId))
            {
                string trimmed = requestedId.Trim();
                for (int i = 0; i < availableIds.Count; i++)
                {
                    if (string.Equals(availableIds[i]?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            if (!string.IsNullOrWhiteSpace(fallbackId))
            {
                string trimmedFallback = fallbackId.Trim();
                for (int i = 0; i < availableIds.Count; i++)
                {
                    if (string.Equals(availableIds[i]?.Trim(), trimmedFallback, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            return 0;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.73f, 0.42f, 0.85f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.2f, 0.35f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.2f, transform.forward * 0.9f);
        }
    }
}
