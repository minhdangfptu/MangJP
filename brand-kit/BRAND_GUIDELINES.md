# MăngJP — Hướng dẫn sử dụng Bộ nhận diện (Logo Guidelines)

> Thuộc hệ sinh thái **Măng Định Ecosystems** · Áp dụng chính thức từ **MDJP_Ver_1.9.20**

## 1. Logo chính thức & Phương án dự phòng
- **Ý tưởng chính (Hướng C — Ấn triện Măng · Hanko Seal):** Con dấu vuông bo tròn kiểu triện Nhật Bản (Hanko) khắc khoảng âm búp măng 2 đốt đang vươn lên hướng về mặt trời mọc — kết hợp tinh thần tăng trưởng (*Măng*), văn hóa Nhật (*JP*) và tính cô đọng của một phần mềm hiện đại.
- **Phương án dự phòng (Hướng A — Măng Nhật · Hinomaru Shoot):** Lưu đầy đủ tại `direction-a-backup/` (SVG, PNG và `mangjp-a.ico`) nếu bạn muốn đổi sang biểu tượng tách khối tự do không khung.
- **Các phiên bản chuẩn:**
  - `mangjp-symbol-color-tile.svg` / `.ico` / `.png`: Nền đỏ `#E11D48`, ruột trắng `#FFFFFF` — dùng cho App Icon Windows, Taskbar, Splash, Sidebar, Avatar.
  - `mangjp-symbol-color.svg`: Nền đỏ `#E11D48` đục lỗ trong suốt thực (`fill-rule="evenodd"`) — dùng trên nền sáng đồng nhất hoặc in ấn 1 màu.
  - `mangjp-lockup-horizontal-*.svg` & `mangjp-lockup-stacked-color.svg`: Khóa ngang & khóa dọc, chữ **MăngJP** đã chuyển thành vector path hoàn toàn (không phụ thuộc font).
  - `mangjp-symbol-small.svg`: Tối ưu riêng cho kích thước nhỏ `16–24 px` (nới rộng mặt trời & khe đốt để không bị bít nét).

## 2. Vùng an toàn (Clear Space)
- Giữ khoảng trống tối thiểu xung quanh logo bằng **0.25 × chiều rộng ấn triện** (tương đương độ rộng mặt trời `r = 24` nhân đôi, ~`54` đơn vị trên lưới `256`) để không bị rối khi đặt cạnh chữ hoặc viền thẻ.

## 3. Kích thước tối thiểu (Minimum Size)
| Phiên bản | Màn hình (Screen) | In ấn (Print) |
|---|---|---|
| Lockup ngang (`mangjp-lockup-horizontal`) | Tối thiểu rộng `110 px` | Tối thiểu rộng `28 mm` |
| Biểu tượng đơn (`mangjp-symbol`) | Tối thiểu `16 px` *(dùng bản `-small` / `.ico`)* | Tối thiểu `7 mm` |

## 4. Bảng màu thương hiệu
| Tên màu | HEX | RGB | CMYK (ước lượng) | Pantone (gợi ý) | Công dụng |
|---|---|---|---|---|---|
| **Măng Crimson** | `#E11D48` | `225, 29, 72` | `4, 95, 62, 0` | `192 C` | Màu chủ đạo logo, nút CTA, Light Mode |
| **Sakura Rose** | `#F43F5E` | `244, 63, 94` | `0, 86, 51, 0` | `191 C` | Dark Mode UI Accent, Hover state |
| **Midnight Ink** | `#0F172A` | `15, 23, 42` | `88, 76, 53, 68` | `532 C` | Chữ wordmark, nền tối sidebar, bản đơn sắc đậm |
| **Washi White** | `#FFFFFF` | `255, 255, 255` | `0, 0, 0, 0` | — | Bản đảo màu trên nền đỏ/tối, ruột ấn triện |

**Phối màu được duyệt:** Full colour trên nền trắng · App tile đỏ `#E11D48` trên cả nền sáng & tối · Đảo màu trắng `#FFFFFF` trên nền `#E11D48` hoặc `#0F172A` · Đơn sắc đen `#161616` trên giấy trắng.

## 5. Typography
- **Wordmark:** Dựng từ `Segoe UI Bold` (đã convert sang **vector path outline** trong mọi file SVG giao hàng).
- **UI & Tài liệu:** `Segoe UI` (tiếng Việt) kết hợp `Yu Gothic UI` (tiếng Nhật).

## 6. Những điều cần tránh (Don'ts)
- Không kéo dãn, bóp méo tỷ lệ logo hoặc xoay nghiêng ấn triện.
- Không thêm hiệu ứng đổ bóng nặng, viền ngoài (stroke) hoặc gradient cầu vồng lên logo chuẩn.
- Không thay thế wordmark bằng cách gõ font khác sai khoảng cách ký tự so với bản khóa chuẩn.
- Không đặt bản đục lỗ trong suốt (`mangjp-symbol-color.svg`) lên ảnh nền sẫm rối mắt — hãy dùng bản `mangjp-symbol-color-tile` hoặc `mangjp-symbol-white`.

## 7. Cấu trúc thư mục & Chuyển đổi nhanh với Phương án Backup
- **Đang áp dụng vào app:** [MangJP.png](file:///d:/Projects/MăngJP/MangJP.App/Assets/MangJP.png) & [MangJP.ico](file:///d:/Projects/MăngJP/MangJP.App/Assets/MangJP.ico) dùng **Hướng C**.
- **Muốn chuyển sang Phương án A (Backup):** chỉ cần copy `direction-a-backup/png/mangjp-a-512.png` → `MangJP.App/Assets/MangJP.png` và `direction-a-backup/mangjp-a.ico` → `MangJP.App/Assets/MangJP.ico`, sau đó build lại app.
