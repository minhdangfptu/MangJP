using System.Text.Json;
using MangJP.Core.Models;
using MongoDB.Driver;

namespace MangJP.Core.Services;

public sealed record AdminSystemOverview(
    bool IsMongoConnected,
    int TotalDecks,
    int TotalItems,
    int TotalNotes,
    long LocalStorageBytes,
    int BackupFileCount,
    List<UserAccount> Users,
    List<SupportTicketItem> Tickets);

public sealed class AdminService
{
    private readonly DatabaseStore _store;
    private readonly string _baseDir;
    private readonly string _usersPath;
    private readonly string _ticketsPath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AdminService(DatabaseStore store)
    {
        _store = store;
        _baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MangJP");
        Directory.CreateDirectory(_baseDir);
        _usersPath = Path.Combine(_baseDir, "users.json");
        _ticketsPath = Path.Combine(_baseDir, "support_tickets.json");
    }

    public async Task<AdminSystemOverview> LoadOverviewAsync(AppSettings settings)
    {
        return await Task.Run(() =>
        {
            var usersMap = new Dictionary<string, UserAccount>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in LoadLocalUsers())
                usersMap[u.Id] = u;

            var ticketsMap = new Dictionary<string, SupportTicketItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in LoadLocalTickets())
                ticketsMap[t.Id] = t;

            bool mongoOk = false;
            int totalDecks = 0;
            int totalItems = 0;
            int totalNotes = 0;

            try
            {
                var db = _store.TryGetMongoDatabase(settings);
                if (db != null)
                {
                    var usersCol = db.GetCollection<UserAccount>("users");
                    foreach (var u in usersCol.Find(_ => true).ToList())
                        usersMap[u.Id] = u;

                    var ticketsCol = db.GetCollection<SupportTicketItem>("support_tickets");
                    foreach (var t in ticketsCol.Find(_ => true).ToList())
                        ticketsMap[t.Id] = t;

                    totalDecks = (int)db.GetCollection<StudyDeck>("decks").CountDocuments(_ => true);
                    totalItems = (int)db.GetCollection<StudyItem>("items").CountDocuments(_ => true);
                    totalNotes = (int)db.GetCollection<LessonNote>("lesson_notes").CountDocuments(_ => true);
                    mongoOk = true;
                }
            }
            catch
            {
                mongoOk = false;
            }

            if (!mongoOk)
            {
                foreach (var dbFile in Directory.GetFiles(_baseDir, "database*.json"))
                {
                    try
                    {
                        var parsed = JsonSerializer.Deserialize<MangJpDatabase>(File.ReadAllText(dbFile), JsonOptions);
                        if (parsed == null) continue;
                        totalDecks += parsed.Decks.Count;
                        totalItems += parsed.Items.Count;
                        totalNotes += parsed.LessonNotes.Count;
                    }
                    catch { }
                }
            }

            long storageBytes = 0;
            int bakCount = 0;
            foreach (var f in Directory.GetFiles(_baseDir, "*", SearchOption.TopDirectoryOnly))
            {
                var fi = new FileInfo(f);
                storageBytes += fi.Length;
                if (fi.Extension.Equals(".bak", StringComparison.OrdinalIgnoreCase))
                    bakCount++;
            }

            var users = usersMap.Values
                .OrderByDescending(u => u.CreatedAt)
                .ToList();
            var tickets = ticketsMap.Values
                .OrderByDescending(t => t.CreatedAtUtc)
                .ToList();

            return new AdminSystemOverview(
                mongoOk,
                totalDecks,
                totalItems,
                totalNotes,
                storageBytes,
                bakCount,
                users,
                tickets);
        });
    }

    public async Task<(bool Success, string Message)> ResetUserPasswordAsync(AppSettings settings, string userId, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            return (false, "Mật khẩu mới phải từ 6 ký tự trở lên.");

        return await Task.Run(() =>
        {
            string newHash = AuthService.HashPassword(newPassword);
            bool updatedAny = false;

            try
            {
                var db = _store.TryGetMongoDatabase(settings);
                if (db != null)
                {
                    var col = db.GetCollection<UserAccount>("users");
                    var res = col.UpdateOne(
                        u => u.Id == userId,
                        Builders<UserAccount>.Update
                            .Set(u => u.PasswordHash, newHash)
                            .Set(u => u.ResetOtpHash, string.Empty)
                            .Set(u => u.ResetOtpExpiryUtc, null));
                    if (res.MatchedCount > 0) updatedAny = true;
                }
            }
            catch { }

            var localUsers = LoadLocalUsers();
            var target = localUsers.FirstOrDefault(u => u.Id == userId);
            if (target != null)
            {
                target.PasswordHash = newHash;
                target.ResetOtpHash = string.Empty;
                target.ResetOtpExpiryUtc = null;
                SaveLocalUsers(localUsers);
                updatedAny = true;
            }

            return updatedAny
                ? (true, "✅ Đã đặt lại mật khẩu người dùng thành công.")
                : (false, "Không tìm thấy người dùng để cập nhật.");
        });
    }

    public async Task<(bool Success, string Message)> DeleteUserAsync(AppSettings settings, string userId)
    {
        return await Task.Run(() =>
        {
            try
            {
                var db = _store.TryGetMongoDatabase(settings);
                db?.GetCollection<UserAccount>("users").DeleteOne(u => u.Id == userId);
            }
            catch { }

            var localUsers = LoadLocalUsers();
            localUsers.RemoveAll(u => u.Id == userId);
            SaveLocalUsers(localUsers);
            return (true, "🗑 Đã xóa tài khoản người dùng.");
        });
    }

    public async Task<(bool Success, string Message)> UpdateTicketStatusAsync(AppSettings settings, string ticketId, string status)
    {
        return await Task.Run(() =>
        {
            try
            {
                var db = _store.TryGetMongoDatabase(settings);
                db?.GetCollection<SupportTicketItem>("support_tickets").UpdateOne(
                    t => t.Id == ticketId,
                    Builders<SupportTicketItem>.Update.Set(t => t.Status, status));
            }
            catch { }

            var tickets = LoadLocalTickets();
            var target = tickets.FirstOrDefault(t => t.Id == ticketId);
            if (target != null)
            {
                target.Status = status;
                SaveLocalTickets(tickets);
            }

            return (true, $"✅ Đã cập nhật trạng thái thành \"{status}\".");
        });
    }

    public async Task<(bool Success, string Message)> DeleteTicketAsync(AppSettings settings, string ticketId)
    {
        return await Task.Run(() =>
        {
            try
            {
                var db = _store.TryGetMongoDatabase(settings);
                db?.GetCollection<SupportTicketItem>("support_tickets").DeleteOne(t => t.Id == ticketId);
            }
            catch { }

            var tickets = LoadLocalTickets();
            tickets.RemoveAll(t => t.Id == ticketId);
            SaveLocalTickets(tickets);
            return (true, "🗑 Đã xóa phản hồi.");
        });
    }

    public (int FilesRemoved, long BytesFreed) CleanupBackupsAndLogs()
    {
        int removed = 0;
        long bytes = 0;

        foreach (var bak in Directory.GetFiles(_baseDir, "*.bak", SearchOption.TopDirectoryOnly))
        {
            try
            {
                bytes += new FileInfo(bak).Length;
                File.Delete(bak);
                removed++;
            }
            catch { }
        }

        string logPath = Path.Combine(_baseDir, "startup.log");
        if (File.Exists(logPath))
        {
            try
            {
                bytes += new FileInfo(logPath).Length;
                File.WriteAllText(logPath, string.Empty);
                removed++;
            }
            catch { }
        }

        return (removed, bytes);
    }

    private List<UserAccount> LoadLocalUsers()
    {
        if (!File.Exists(_usersPath)) return [];
        try { return JsonSerializer.Deserialize<List<UserAccount>>(File.ReadAllText(_usersPath), JsonOptions) ?? []; }
        catch { return []; }
    }

    private void SaveLocalUsers(List<UserAccount> users) =>
        File.WriteAllText(_usersPath, JsonSerializer.Serialize(users, JsonOptions));

    private List<SupportTicketItem> LoadLocalTickets()
    {
        if (!File.Exists(_ticketsPath)) return [];
        try { return JsonSerializer.Deserialize<List<SupportTicketItem>>(File.ReadAllText(_ticketsPath), JsonOptions) ?? []; }
        catch { return []; }
    }

    private void SaveLocalTickets(List<SupportTicketItem> tickets) =>
        File.WriteAllText(_ticketsPath, JsonSerializer.Serialize(tickets, JsonOptions));
}
