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

        await InitializeSupabaseAsync();
    }

    private async Task InitializeSupabaseAsync()
    {
        if (string.IsNullOrWhiteSpace(supabaseUrl) || string.IsNullOrWhiteSpace(supabaseKey) || supabaseKey.StartsWith("<"))
        {
            Debug.LogError("[SupabaseManager] Thiếu Supabase URL hoặc Anon Public Key!");
            return;
        }

        try
        {
            var options = new SupabaseOptions
            {
                AutoRefreshToken = true,
                AutoConnectRealtime = true
            };

            Client = new Client(supabaseUrl.Trim(), supabaseKey.Trim(), options);
            await Client.InitializeAsync();

            IsInitialized = true;
            Debug.Log($"[SupabaseManager] Khởi tạo Supabase Client thành công tới endpoint: {supabaseUrl}");
        }
        catch (Exception ex)
        {
            IsInitialized = false;
            Debug.LogError($"[SupabaseManager] Lỗi khởi tạo Supabase: {ex.Message}");
        }
    }
}