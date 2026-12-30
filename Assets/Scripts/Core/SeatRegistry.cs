#nullable enable
using System;
using System.Collections.Generic;
using CozyFocus.Models;

namespace CozyFocus.Core
{
    /// <summary>
    /// Thông tin tóm tắt của một sinh viên đang hiện diện trong phòng Thư viện (hiển thị trên bảng [TAB]).
    /// </summary>
    public readonly struct RoomMemberEntry : IEquatable<RoomMemberEntry>
    {
        public string UserId { get; }
        public string StudentName { get; }
        public int? SeatId { get; }
        public bool IsLocal { get; }
        public bool IsSeated => SeatId.HasValue && SeatId.Value > 0;

        public RoomMemberEntry(string userId, string studentName, int? seatId, bool isLocal)
        {
            UserId = userId ?? string.Empty;
            StudentName = string.IsNullOrWhiteSpace(studentName) ? "Sinh viên" : studentName.Trim();
            SeatId = seatId.HasValue && seatId.Value > 0 ? seatId : null;
            IsLocal = isLocal;
        }

        public bool Equals(RoomMemberEntry other) =>
            string.Equals(UserId, other.UserId, StringComparison.Ordinal)
            && string.Equals(StudentName, other.StudentName, StringComparison.Ordinal)
            && SeatId == other.SeatId
            && IsLocal == other.IsLocal;

        public override bool Equals(object? obj) => obj is RoomMemberEntry other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(UserId, StudentName, SeatId, IsLocal);
    }

    /// <summary>
    /// Nguồn sự thật duy nhất (C# thuần, không phụ thuộc UnityEngine) quy đổi danh sách
    /// Presence từ server thành bản đồ ghế ngồi hiện tại trong Thư viện (tối đa 20 CCU).
    ///
    /// Quy tắc phân giải xung đột tất định (mọi client tính ra cùng kết quả):
    /// - Khi 2 người cùng claim 1 <c>seat_id</c>: người có <c>sat_at</c> nhỏ hơn (ngồi trước) thắng.
    /// - Nếu <c>sat_at</c> bằng nhau (hoặc thiếu): <c>user_id</c> nhỏ hơn theo <see cref="StringComparison.Ordinal"/> thắng.
    /// </summary>
    public sealed class SeatRegistry
    {
        public const int DefaultMaxCapacity = 20;

        public int MaxCapacity { get; }
        public string LocalUserId { get; private set; }

        private readonly Dictionary<int, SeatOccupancy> _seats = new();
        private readonly List<RoomMemberEntry> _members = new();
        private readonly List<RoomMemberEntry> _scratchMembers = new();
        private readonly Dictionary<int, SeatOccupancy> _scratchSeats = new();
        private readonly HashSet<string> _scratchUsers = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SeatPresencePayload> _scratchByUser = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<int, SeatOccupancy> Seats => _seats;

        /// <summary>Danh sách toàn bộ sinh viên đang ở trong phòng (cả đang ngồi học lẫn đang tìm ghế), đã sắp xếp.</summary>
        public IReadOnlyList<RoomMemberEntry> Members => _members;

        /// <summary>Tổng số sinh viên duy nhất đang hiện diện trong phòng thư viện (cả đứng lẫn ngồi).</summary>
        public int TotalOnlineUsers { get; private set; }

        /// <summary>Số ghế đang có người ngồi.</summary>
        public int SeatedCount => _seats.Count;

        /// <summary>Phòng đã đạt hoặc vượt ngưỡng sức chứa tối đa (20 CCU).</summary>
        public bool IsFull => TotalOnlineUsers >= MaxCapacity;

        /// <summary>Số người khác (không tính bản thân) đang hiện diện trong phòng.</summary>
        public int OtherUsersCount { get; private set; }

        /// <summary>ID ghế mà local player đang giữ thành công theo state server, hoặc <c>null</c>.</summary>
        public int? MySeatId { get; private set; }

        /// <summary>Phát khi bản đồ ghế hoặc tổng số người online thực sự thay đổi.</summary>
        public event Action? OnSeatsChanged;

        public SeatRegistry(string localUserId, int maxCapacity = DefaultMaxCapacity)
        {
            LocalUserId = localUserId ?? string.Empty;
            MaxCapacity = maxCapacity > 0 ? maxCapacity : DefaultMaxCapacity;
        }

        public void SetLocalUserId(string localUserId)
        {
            LocalUserId = localUserId ?? string.Empty;
        }

        public bool IsSeatFree(int seatId) => !_seats.ContainsKey(seatId);

        public bool TryGetOccupant(int seatId, out SeatOccupancy occupant) => _seats.TryGetValue(seatId, out occupant);

        public bool IsSeatMine(int seatId) => MySeatId.HasValue && MySeatId.Value == seatId;

        /// <summary>
        /// Kiểm tra xem local user có vượt ngưỡng phòng đầy hay không.
        /// Nếu đã có mặt trong danh sách online thì không tự chặn mình khi đúng 20/20;
        /// chỉ coi là vượt ngưỡng nếu số người khác đã >= MaxCapacity.
        /// </summary>
        public bool IsOverCapacityForLocalUser() => OtherUsersCount >= MaxCapacity;

        /// <summary>
        /// Áp dụng snapshot Presence mới nhất từ server.
        /// Trả về <c>true</c> nếu bản đồ ghế hoặc số người online có thay đổi.
        /// </summary>
        /// <param name="presences">Danh sách phẳng các payload từ <c>CurrentState</c>.</param>
        /// <param name="localClaimedSeatId">Ghế mà local client vừa yêu cầu ngồi (nếu có), dùng để phát hiện thua tranh chấp.</param>
        /// <param name="lostSeatConflict">Ra <c>true</c> nếu local client yêu cầu ghế nhưng bị người khác ngồi trước chiếm.</param>
        public bool ApplyPresenceSnapshot(
            IReadOnlyList<SeatPresencePayload>? presences,
            int? localClaimedSeatId,
            out bool lostSeatConflict)
        {
            lostSeatConflict = false;
            _scratchSeats.Clear();
            _scratchUsers.Clear();
            _scratchByUser.Clear();

            if (presences != null)
            {
                // Bước 1: Gom theo user_id (nếu 1 user có nhiều meta do reconnect chồng lấn, giữ bản mới nhất).
                for (int i = 0; i < presences.Count; i++)
                {
                    SeatPresencePayload? p = presences[i];
                    if (p == null || string.IsNullOrWhiteSpace(p.UserId))
                        continue;

                    string uid = p.UserId.Trim();
                    _scratchUsers.Add(uid);

                    if (!_scratchByUser.TryGetValue(uid, out SeatPresencePayload? existing))
                    {
                        _scratchByUser[uid] = p;
                    }
                    else
                    {
                        // Ưu tiên bản có sat_at lớn hơn (hành động mới hơn của chính user đó)
                        long existingTs = existing.SatAt ?? -1L;
                        long candidateTs = p.SatAt ?? -1L;
                        if (candidateTs >= existingTs)
                            _scratchByUser[uid] = p;
                    }
                }

                // Bước 2: Phân bổ ghế với quy tắc tranh chấp tất định (sat_at nhỏ hơn thắng).
                foreach (KeyValuePair<string, SeatPresencePayload> kv in _scratchByUser)
                {
                    string uid = kv.Key;
                    SeatPresencePayload p = kv.Value;

                    if (!p.SeatId.HasValue || p.SeatId.Value <= 0)
                        continue;

                    int seatId = p.SeatId.Value;
                    long satAt = p.SatAt.HasValue && p.SatAt.Value > 0 ? p.SatAt.Value : long.MaxValue;
                    bool isMine = !string.IsNullOrEmpty(LocalUserId)
                                  && string.Equals(uid, LocalUserId, StringComparison.Ordinal);

                    var candidate = new SeatOccupancy(seatId, uid, p.StudentName, satAt, isMine);

                    if (!_scratchSeats.TryGetValue(seatId, out SeatOccupancy currentWinner))
                    {
                        _scratchSeats[seatId] = candidate;
                    }
                    else if (IsEarlierWinner(candidate, currentWinner))
                    {
                        _scratchSeats[seatId] = candidate;
                    }
                }
            }

            int newTotalOnline = _scratchUsers.Count;
            int newOtherUsers = _scratchUsers.Contains(LocalUserId)
                ? Math.Max(0, newTotalOnline - 1)
                : newTotalOnline;

            int? newMySeatId = null;
            foreach (KeyValuePair<int, SeatOccupancy> kv in _scratchSeats)
            {
                if (kv.Value.IsMine)
                {
                    newMySeatId = kv.Key;
                    break;
                }
            }

            // Kiểm tra thua xung đột ghế: local đã claim ghế X, nhưng ghế X đang thuộc về người khác
            if (localClaimedSeatId.HasValue
                && _scratchSeats.TryGetValue(localClaimedSeatId.Value, out SeatOccupancy winner)
                && !winner.IsMine)
            {
                lostSeatConflict = true;
            }

            // Bước 3: Dựng danh sách thành viên phòng (ai thắng ghế nào thì gắn ghế đó, còn lại là đang tìm chỗ ngồi)
            _scratchMembers.Clear();
            foreach (KeyValuePair<string, SeatPresencePayload> kv in _scratchByUser)
            {
                string uid = kv.Key;
                SeatPresencePayload p = kv.Value;
                bool isLocal = !string.IsNullOrEmpty(LocalUserId)
                               && string.Equals(uid, LocalUserId, StringComparison.Ordinal);

                int? wonSeatId = null;
                if (p.SeatId.HasValue && p.SeatId.Value > 0
                    && _scratchSeats.TryGetValue(p.SeatId.Value, out SeatOccupancy seatWinner)
                    && string.Equals(seatWinner.UserId, uid, StringComparison.Ordinal))
                {
                    wonSeatId = p.SeatId.Value;
                }

                _scratchMembers.Add(new RoomMemberEntry(uid, p.StudentName, wonSeatId, isLocal));
            }

            _scratchMembers.Sort(CompareRoomMembers);

            bool changed = newTotalOnline != TotalOnlineUsers
                           || newOtherUsers != OtherUsersCount
                           || newMySeatId != MySeatId
                           || !AreSeatMapsEqual(_seats, _scratchSeats)
                           || !AreMemberListsEqual(_members, _scratchMembers);

            if (!changed)
                return false;

            TotalOnlineUsers = newTotalOnline;
            OtherUsersCount = newOtherUsers;
            MySeatId = newMySeatId;

            _seats.Clear();
            foreach (KeyValuePair<int, SeatOccupancy> kv in _scratchSeats)
                _seats[kv.Key] = kv.Value;

            _members.Clear();
            for (int i = 0; i < _scratchMembers.Count; i++)
                _members.Add(_scratchMembers[i]);

            OnSeatsChanged?.Invoke();
            return true;
        }

        public void Clear()
        {
            bool hadData = _seats.Count > 0 || _members.Count > 0 || TotalOnlineUsers > 0 || MySeatId.HasValue;
            _seats.Clear();
            _members.Clear();
            TotalOnlineUsers = 0;
            OtherUsersCount = 0;
            MySeatId = null;

            if (hadData)
                OnSeatsChanged?.Invoke();
        }

        /// <summary>
        /// Trả về <c>true</c> nếu <paramref name="candidate"/> thắng <paramref name="incumbent"/>.
        /// Quy tắc: <c>sat_at</c> nhỏ hơn thắng; nếu bằng nhau thì <c>user_id</c> nhỏ hơn (Ordinal) thắng.
        /// </summary>
        public static bool IsEarlierWinner(SeatOccupancy candidate, SeatOccupancy incumbent)
        {
            if (candidate.SatAtMs != incumbent.SatAtMs)
                return candidate.SatAtMs < incumbent.SatAtMs;

            return string.CompareOrdinal(candidate.UserId, incumbent.UserId) < 0;
        }

        private static bool AreSeatMapsEqual(
            Dictionary<int, SeatOccupancy> a,
            Dictionary<int, SeatOccupancy> b)
        {
            if (a.Count != b.Count)
                return false;

            foreach (KeyValuePair<int, SeatOccupancy> kv in a)
            {
                if (!b.TryGetValue(kv.Key, out SeatOccupancy other) || !kv.Value.Equals(other))
                    return false;
            }

            return true;
        }

        private static int CompareRoomMembers(RoomMemberEntry a, RoomMemberEntry b)
        {
            if (a.IsLocal != b.IsLocal)
                return a.IsLocal ? -1 : 1;

            if (a.IsSeated != b.IsSeated)
                return a.IsSeated ? -1 : 1;

            if (a.IsSeated && b.IsSeated && a.SeatId != b.SeatId)
                return Nullable.Compare(a.SeatId, b.SeatId);

            int nameCmp = string.Compare(a.StudentName, b.StudentName, StringComparison.OrdinalIgnoreCase);
            return nameCmp != 0 ? nameCmp : string.CompareOrdinal(a.UserId, b.UserId);
        }

        private static bool AreMemberListsEqual(List<RoomMemberEntry> a, List<RoomMemberEntry> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i]))
                    return false;
            }

            return true;
        }
    }
}
