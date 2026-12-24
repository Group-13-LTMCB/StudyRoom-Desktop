namespace CozyFocus.Core
{
    /// <summary>
    /// Điểm truy cập dùng chung tới Supabase Client đã khởi tạo bởi <see cref="global::SupabaseManager"/>.
    /// </summary>
    public static class FocusSessionService
    {
        public static Supabase.Client GetRegisteredClient()
            => global::SupabaseManager.Instance != null ? global::SupabaseManager.Instance.Client : null;
    }
}
