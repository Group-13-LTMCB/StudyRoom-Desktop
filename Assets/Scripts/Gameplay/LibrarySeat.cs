#nullable enable
using System;
using CozyFocus.Core;
using CozyFocus.Models;
using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Quản lý trạng thái hiển thị của 1 ghế ngồi trong Thư viện (Trống / Có người / Ghế của tôi):
    /// - Đổi màu vòng sáng dưới chân ghế.
    /// - Bật/tắt <see cref="RemoteSeatOccupant"/> (avatar ngồi + bảng tên) khi có sinh viên khác ngồi.
    /// - Cung cấp thông tin hover cho SeatTooltip.
    /// </summary>
    [RequireComponent(typeof(SeatHotspot))]
    public sealed class LibrarySeat : MonoBehaviour
    {
        public enum SeatVisualState
        {
            Free,
            OccupiedByOther,
            OccupiedByMe
        }

        [SerializeField] private SeatHotspot? hotspot;
        [SerializeField] private Renderer? floorRingRenderer;
        [SerializeField] private RemoteSeatOccupant? remoteOccupant;

        [Header("Cozy Ring Colors")]
        [SerializeField] private Color freeRingColor = new Color(0.40f, 0.73f, 0.42f, 0.55f);       // #66BB6A
        [SerializeField] private Color occupiedRingColor = new Color(0.90f, 0.64f, 0.24f, 0.72f);   // Warm amber
        [SerializeField] private Color mineRingColor = new Color(0.30f, 0.64f, 1.00f, 0.85f);       // Focus blue

        public int SeatId => hotspot != null ? hotspot.SeatId : 0;
        public SeatVisualState State { get; private set; } = SeatVisualState.Free;
        public string? OccupantName { get; private set; }
        public bool IsOccupiedByOther => State == SeatVisualState.OccupiedByOther;

        private MaterialPropertyBlock? _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private LibraryPresenceManager? _manager;
        private string _lastAppliedSignature = string.Empty;

        private void Awake()
        {
            if (hotspot == null)
                hotspot = GetComponent<SeatHotspot>();

            _mpb = new MaterialPropertyBlock();
            ApplyRingColor(freeRingColor, 0.15f);
            if (remoteOccupant != null)
                remoteOccupant.Hide();
        }

        private void OnEnable()
        {
            LibraryPresenceManager.OnInstanceReady -= HandleManagerReady;
            LibraryPresenceManager.OnInstanceReady += HandleManagerReady;
            TryBindManager();
        }

        private void Start()
        {
            TryBindManager();
            RefreshFromRegistry();
        }

        private void OnDisable()
        {
            LibraryPresenceManager.OnInstanceReady -= HandleManagerReady;
            if (_manager != null)
            {
                _manager.OnPresenceUpdated -= RefreshFromRegistry;
                _manager = null;
            }
        }

        private void HandleManagerReady(LibraryPresenceManager readyManager)
        {
            if (_manager == null && readyManager != null)
            {
                _manager = readyManager;
                _manager.OnPresenceUpdated += RefreshFromRegistry;
            }
            RefreshFromRegistry();
        }

        public void SetRemoteOccupant(RemoteSeatOccupant occupant)
        {
            remoteOccupant = occupant;
            remoteOccupant.Hide();
        }

        private void TryBindManager()
        {
            if (_manager != null) return;
            _manager = LibraryPresenceManager.Instance;
            if (_manager != null)
                _manager.OnPresenceUpdated += RefreshFromRegistry;
        }

        public void RefreshFromRegistry()
        {
            if (_manager == null)
                TryBindManager();

            if (_manager == null || _manager.Registry == null || hotspot == null)
                return;

            int id = hotspot.SeatId;
            if (_manager.Registry.TryGetOccupant(id, out SeatOccupancy occ))
            {
                string sig = occ.IsMine ? $"ME:{occ.UserId}" : $"OTHER:{occ.UserId}:{occ.StudentName}";
                if (sig == _lastAppliedSignature) return;
                _lastAppliedSignature = sig;

                if (occ.IsMine)
                {
                    State = SeatVisualState.OccupiedByMe;
                    OccupantName = occ.StudentName;
                    ApplyRingColor(mineRingColor, 0.35f);
                    remoteOccupant?.Hide();
                }
                else
                {
                    State = SeatVisualState.OccupiedByOther;
                    OccupantName = occ.StudentName;
                    ApplyRingColor(occupiedRingColor, 0.25f);
                    remoteOccupant?.Show(hotspot.SitPosition, hotspot.SitFacingYaw, occ.UserId, occ.StudentName);
                }
            }
            else
            {
                if (_lastAppliedSignature == "FREE") return;
                _lastAppliedSignature = "FREE";

                State = SeatVisualState.Free;
                OccupantName = null;
                ApplyRingColor(freeRingColor, 0.15f);
                remoteOccupant?.Hide();
            }
        }

        private void ApplyRingColor(Color color, float emissionBoost)
        {
            if (floorRingRenderer == null) return;
            _mpb ??= new MaterialPropertyBlock();
            floorRingRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, color);
            _mpb.SetColor(ColorId, color);
            _mpb.SetColor(EmissionColorId, color * emissionBoost);
            floorRingRenderer.SetPropertyBlock(_mpb);
        }
    }
}
