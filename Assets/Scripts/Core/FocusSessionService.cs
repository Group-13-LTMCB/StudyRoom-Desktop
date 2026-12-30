namespace CozyFocus.Core
{
    /// <summary>
    /// Điểm truy cập dùng chung tới Supabase Client đã khởi tạo bởi <see cref="global::SupabaseManager"/>.
    /// </summary>
    public static class FocusSessionService
    {
        public static Supabase.Client GetRegisteredClient()
        {
            var manager = global::SupabaseManager.Instance;
            return manager != null && manager.IsInitialized ? manager.Client : null;
        }
    }
}
