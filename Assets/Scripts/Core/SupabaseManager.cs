using System;
using System.Threading.Tasks;
using Supabase;
using UnityEngine;

public class SupabaseManager : MonoBehaviour
{
    public static SupabaseManager Instance { get; private set; }

    [Header("Cấu hình kết nối Supabase (Project: authentication)")]
    [SerializeField] private string supabaseUrl = "https://ovoewuvmnrjfxyzsopbu.supabase.co";
    [SerializeField] private string supabaseKey = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Im92b2V3dXZtbnJqZnh5enNvcGJ1Iiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTUxMzgxNDgsImV4cCI6MjExMDcxNDE0OH0.60u3NCfmgMT6ztjeWnml4iR5GHXmn_drdxLPmPnsHLA";

    public Client Client { get; private set; }
    public bool IsInitialized { get; private set; }

    private Task<bool> _initTask;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    private async void Awake()
    {
        // Giữ nguyên phiên đăng nhập (auth.uid) khi chuyển từ LoginScene sang SampleScene
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(transform.root.gameObject);

        await EnsureInitializedAsync();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            CleanupClient();
            Instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        if (Instance == this)
        {
            CleanupClient();
        }
    }

    /// <summary>
    /// Bảo đảm Supabase Client đã khởi tạo xong; gộp các lời gọi đồng thời và cho phép thử lại nếu lần trước thất bại.
    /// </summary>
    public Task<bool> EnsureInitializedAsync()
    {
        if (IsInitialized && Client != null)
            return Task.FromResult(true);

        if (_initTask != null && !_initTask.IsCompleted)
            return _initTask;

        _initTask = InitializeSupabaseAsync();
        return _initTask;
    }

    private async Task<bool> InitializeSupabaseAsync()
    {
        if (string.IsNullOrWhiteSpace(supabaseUrl) || string.IsNullOrWhiteSpace(supabaseKey) || supabaseKey.StartsWith("<"))
        {
            IsInitialized = false;
            Client = null;
            Debug.LogError("[SupabaseManager] Thiếu Supabase URL hoặc Anon Public Key!");
            return false;
        }

        Client candidateClient = null;
        try
        {
            var options = new SupabaseOptions
            {
                AutoRefreshToken = true,
                AutoConnectRealtime = true
            };

            candidateClient = new Client(supabaseUrl.Trim(), supabaseKey.Trim(), options);
            await candidateClient.InitializeAsync();

            if (this == null)
            {
                ShutdownClient(candidateClient);
                return false;
            }

            Client = candidateClient;
            IsInitialized = true;
            Debug.Log($"[SupabaseManager] Khởi tạo Supabase Client thành công tới endpoint: {supabaseUrl}");
            return true;
        }
        catch (Exception ex)
        {
            ShutdownClient(candidateClient);
            IsInitialized = false;
            Client = null;
            Debug.LogError($"[SupabaseManager] Lỗi khởi tạo Supabase: {ex.Message}");
            return false;
        }
    }

    private void CleanupClient()
    {
        ShutdownClient(Client);
        Client = null;
        IsInitialized = false;
        _initTask = null;
    }

    private static void ShutdownClient(Client client)
    {
        if (client == null) return;
        try { client.Auth?.Shutdown(); } catch { }
        try { client.Realtime?.RemoveAll(); } catch { }
        try { client.Realtime?.Disconnect(); } catch { }
    }
}