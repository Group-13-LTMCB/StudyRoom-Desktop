<div align="center">

# VNU Focus: Pomodoro

**Không gian học tập 3D Low-poly tích hợp đồng hồ Pomodoro và phòng học chung trực tuyến**

[![Unity](https://img.shields.io/badge/Unity-6%20(URP)-000000?style=flat-square&logo=unity)](https://unity.com/)
[![C#](https://img.shields.io/badge/C%23-.NET%20Standard%202.1-512BD4?style=flat-square&logo=csharp)](https://learn.microsoft.com/dotnet/csharp/)
[![Supabase](https://img.shields.io/badge/Supabase-Auth%20%7C%20Database%20%7C%20Realtime-3ECF8E?style=flat-square&logo=supabase)](https://supabase.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%20Desktop-0078D6?style=flat-square)](https://github.com/Group-13-LTMCB/StudyRoom-Desktop)

</div>

---

## 1. Giới thiệu & Tính năng

**VNU Focus: Pomodoro** là ứng dụng hỗ trợ tập trung học tập trên máy tính, kết hợp đồng hồ đếm ngược Pomodoro với không gian 3D ấm cúng lấy cảm hứng từ kí túc xá và thư viện sinh viên. Người dùng điều khiển nhân vật 3D chọn chỗ ngồi học, tích lũy điểm thưởng và học chung cùng những người dùng khác theo thời gian thực.

- **Đồng hồ Pomodoro & Điểm rèn luyện:** Thiết lập phiên tập trung từ `1–90 phút` theo chủ đề học tập, nhận điểm thưởng khi hoàn thành đúng thời lượng.
- **Phòng Kí túc xá (`DormRoom`):** Không gian tự học cá nhân yên tĩnh, hỗ trợ đổi thời tiết/ánh sáng (*Sáng nắng*, *Hoàng hôn*, *Đêm mưa*), bật/tắt đèn bàn và nhạc nền Lofi thư giãn.
- **Thư viện học chung (`LibraryRoom`):** Phòng Co-working trực tuyến tối đa **20 chỗ ngồi**, hiển thị trực tiếp nhân vật và tên của những người đang cùng ngồi học trong phòng.
- **Trò chuyện trực tuyến tạm thời:** Khung chat gọn góc màn hình dành cho người trong Thư viện; tin nhắn chỉ lưu tạm trên bộ nhớ và tự động biến mất sau 10 phút để tránh xao nhãng.
- **Tài khoản & Ghi nhớ phiên:** Hỗ trợ đăng ký/khôi phục mật khẩu qua mã OTP Email và tự động đăng nhập lại ở lần mở tiếp theo.

---

## 2. Công nghệ sử dụng

- **Game Engine & Đồ họa:** Unity 6 (`6000.6.9f1`) — Universal Render Pipeline (URP), `NavMesh` Click-to-Move.
- **Ngôn ngữ & Giao diện:** C# (`.NET Standard 2.1`), Unity UI Toolkit (`UXML`, `USS`, `Painter2D`).
- **Backend & Đồng bộ mạng:** [Supabase](https://supabase.com/) (`supabase-csharp v8.11.0`)
  - **Supabase Auth:** Đăng nhập, xác thực Email OTP và quản lý JWT.
  - **PostgreSQL & RPC:** Lưu hồ sơ người dùng, lịch sử phiên học và tính điểm thưởng trên server.
  - **Supabase Realtime (WebSocket):** Đồng bộ vị trí ghế ngồi (*Presence*) và tin nhắn phòng học (*Broadcast*).

---

## 3. Sơ đồ tổng quan

<p align="center">
  <img src="docs/vnu-focus-overview.svg" alt="Sơ đồ tổng quan kiến trúc VNU Focus" width="680" />
</p>

---

## 4. Cấu trúc thư mục

```text
StudyRoom-Desktop/
├── Assets/
│   ├── Art/ & Backgrounds/     # Vật liệu 3D, hình nền và ảnh thu nhỏ bản đồ
│   ├── KayKit_* / kenney_* ... # Các gói mô hình 3D nội thất và nhân vật Low-poly
│   ├── Packages/               # Thư viện Supabase C# SDK
│   ├── Prefabs/                # Prefab dùng chung (AudioManager, SystemMenu)
│   ├── Resources/Audio/        # Nhạc nền Lofi và hiệu ứng âm thanh (SFX)
│   ├── Scenes/
│   │   ├── LoginScene.unity    # Màn hình đăng nhập
│   │   ├── DormRoom.unity      # Phòng Kí túc xá 3D (học cá nhân)
│   │   └── LibraryRoom.unity   # Phòng Thư viện 3D (học chung 20 ghế & chat)
│   ├── Scripts/
│   │   ├── Models/             # Cấu trúc dữ liệu người dùng, phiên học, ghế ngồi, tin nhắn
│   │   ├── Network/            # Kết nối kênh WebSocket Realtime (Presence & Broadcast)
│   │   ├── Audio/              # Quản lý trạng thái và lưu cài đặt âm thanh
│   │   ├── Core/               # Xử lý đăng nhập, đồng hồ Pomodoro và quản lý phòng
│   │   ├── Gameplay/           # Điều khiển di chuyển nhân vật, ghế ngồi, camera, ánh sáng
│   │   ├── UI/                 # Điều khiển giao diện UI Toolkit
│   │   └── Editor/             # Công cụ hỗ trợ dựng scene 3D trong Unity Editor
│   ├── Tests/EditMode/         # Unit Tests kiểm thử logic cốt lõi
│   └── UI/                     # File giao diện (.uxml, .uss) và phông chữ
├── docs/                       # Sơ đồ kiến trúc tổng quan (.svg)
├── ProjectSettings/            # Cấu hình Unity Project & Build Settings
└── supabase/migrations/        # File SQL khởi tạo bảng dữ liệu trên Supabase
```

---

## Tải về & Chạy dự án

> **Trải nghiệm nhanh (không cần cài Unity):** Tải bản đóng gói sẵn `.zip` (chứa file `.exe` cho Windows) tại mục **Releases** của repository (khi bản phát hành được đăng tải).

**Mở và biên dịch từ mã nguồn:**
1. **Clone repository:**
   ```bash
   git clone https://github.com/Group-13-LTMCB/StudyRoom-Desktop.git
   cd StudyRoom-Desktop
   ```
2. **Mở bằng Unity:**
   - Cài đặt **Unity Hub** và phiên bản **Unity `6000.6.9f1`** (hoặc `Unity 6000.0+` có hỗ trợ URP).
   - Chọn **Add project from disk** trỏ tới thư mục `StudyRoom-Desktop`.
   - Mở scene `Assets/Scenes/LoginScene.unity` và nhấn **Play (▶)** (hoặc vào `File > Build Profiles > Windows` để xuất bản chạy độc lập `.exe`).
