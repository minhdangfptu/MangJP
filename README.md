# MăngJP — Ứng dụng học tiếng Nhật thông minh trên Windows

Ứng dụng Windows Desktop (.NET 10 WPF) lấy cảm hứng từ **Quizlet Premium** và giao diện hiện đại của **Không thể quên (QuickVault)**, tích hợp **Gemini Free API** và **Spaced Repetition (SRS)**.

## Tính năng nổi bật
1. **Nhập bài học hàng ngày bằng AI (Ảnh hoặc Chữ)**:
   - Dán văn bản thô, ghi chú bài học, hoặc kéo thả / dán ảnh (`Ctrl+V`) từ sách/màn hình.
   - Tích hợp **Gemini Free API** (`gemini-2.5-flash`) tự động phân tích và tách thành **Từ vựng, Kanji, Ngữ pháp, Ví dụ, Ghi chú**.
   - Hỗ trợ **Tách nhanh Offline** cho danh sách dạng `Từ - Cách đọc - Nghĩa`.
2. **Đấu trường học tập chuẩn Quizlet Premium**:
   - **Flashcard**: Lật thẻ (`Space`), phát âm tiếng Nhật, tự chấm 4 mức độ SRS (`1-4`).
   - **Trắc nghiệm**: 4 đáp án thông minh, phím tắt `1-4`, hiện câu ví dụ & ghi chú.
   - **Điền từ**: Nhập Kanji hoặc Hiragana, có nút gợi ý.
   - **Kết hợp (Learn Mode)**: Vòng 1 trắc nghiệm → Vòng 2 tự điền; trả lời sai tự động lùi lại để ôn tiếp.
   - **Game Ghép thẻ tốc độ (Match)**: Ghép 6 cặp Nhật–Việt với đồng hồ bấm giờ, combo & lưu kỷ lục.
3. **Spaced Repetition (SRS) & Thông báo System Tray**:
   - Tự động phân loại **Chưa nhớ (Học lại sau 10 phút)** và **Đã nhớ (Ôn theo chu kỳ 1 → 3 → 6 → 14+ ngày)**.
   - Chạy nền ở **System Tray** và gửi thông báo Windows khi có từ chưa nhớ hoặc đến hạn ôn tập.

## Cách build & chạy
```powershell
dotnet build -c Release
dotnet run --project MangJP.Tests\MangJP.Tests.csproj -c Release
dotnet run --project MangJP.App\MangJP.App.csproj -c Release
```

## License & Code Signing
- Distributed under the [MIT License](LICENSE).
- Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/). See our [Code Signing Policy](CODE_SIGNING_POLICY.md).
