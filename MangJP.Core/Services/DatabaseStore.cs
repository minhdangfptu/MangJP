using System.Text.Json;
using System.Text.Json.Serialization;
using MangJP.Core.Models;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace MangJP.Core.Services;

public sealed class DatabaseStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _baseDir;
    private readonly string _dbPath;
    private readonly string _settingsPath;

    private static readonly object ClientLock = new();
    private readonly object _syncLock = new();
    private static MongoClient? _cachedClient;
    private static string? _cachedConnectionString;

    public bool IsCloudConnected { get; private set; }
    public string LastSyncMessage { get; private set; } = "Chưa kết nối MongoDB";

    public DatabaseStore(string? baseDirectory = null)
    {
        _baseDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MangJP");
        _dbPath = Path.Combine(_baseDir, "database.json");
        _settingsPath = Path.Combine(_baseDir, "settings.json");
    }

    public static bool IsValidMongoUri(string? uri) =>
        !string.IsNullOrWhiteSpace(uri)
        && (uri.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase)
            || uri.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase))
        && !uri.Contains("<db_username>", StringComparison.OrdinalIgnoreCase)
        && !uri.Contains("<password>", StringComparison.OrdinalIgnoreCase);

    private string GetDbPath(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.CurrentUserId)
            ? _dbPath
            : Path.Combine(_baseDir, $"database_{settings.CurrentUserId}.json");

    private static string ResolveUserId(AppSettings settings) =>
        !string.IsNullOrWhiteSpace(settings.CurrentUserId)
            ? settings.CurrentUserId
            : settings.CurrentUsername.Trim().ToLowerInvariant();

    public MangJpDatabase LoadDatabase()
    {
        lock (_syncLock)
        {
            Directory.CreateDirectory(_baseDir);
            var settings = LoadSettings();

            if (string.IsNullOrWhiteSpace(settings.CurrentUsername))
            {
                IsCloudConnected = false;
                LastSyncMessage = "💾 Lưu trên máy (Chế độ khách)";
                return LoadLocalOrSeed(settings);
            }

            string userId = ResolveUserId(settings);
            if (IsValidMongoUri(settings.MongoConnectionString))
            {
                try
                {
                    var mongoDb = LoadFromMongo(settings.MongoConnectionString, settings.MongoDatabaseName, userId);
                    if (mongoDb.Decks.Count == 0 && mongoDb.Items.Count == 0 && mongoDb.LessonNotes.Count == 0)
                    {
                        var localOrSeeded = LoadLocalOrSeed(settings);
                        SaveToMongo(localOrSeeded, settings.MongoConnectionString, settings.MongoDatabaseName, userId);
                        SaveLocal(localOrSeeded, settings);
                        IsCloudConnected = true;
                        LastSyncMessage = "☁ Đã lưu trực tuyến";
                        return localOrSeeded;
                    }

                    // Safety guard: if MongoDB unexpectedly returned 0 items while decks exist and local backup has items,
                    // do not silently wipe local items; keep local items and re-sync them.
                    var localExisting = LoadLocalOrSeed(settings);
                    if (mongoDb.Items.Count == 0 && localExisting.Items.Count > 0)
                    {
                        mongoDb.Items = localExisting.Items;
                        SaveToMongo(mongoDb, settings.MongoConnectionString, settings.MongoDatabaseName, userId);
                    }

                    SaveLocal(mongoDb, settings);
                    IsCloudConnected = true;
                    LastSyncMessage = "☁ Đã lưu trực tuyến";
                    return mongoDb;
                }
                catch (Exception ex)
                {
                    IsCloudConnected = false;
                    LastSyncMessage = $"💾 Ngoại tuyến (lỗi kết nối trực tuyến: {ex.Message})";
                }
            }
            else
            {
                IsCloudConnected = false;
                LastSyncMessage = "💾 Lưu trên máy (chưa cấu hình đồng bộ)";
            }

            return LoadLocalOrSeed(settings);
        }
    }

    public Task SaveDatabaseAsync(MangJpDatabase db) => Task.Run(() => SaveDatabase(db));

    public void SaveDatabase(MangJpDatabase db)
    {
        lock (_syncLock)
        {
            var snapshot = new MangJpDatabase
            {
                Decks = db.Decks.ToList(),
                Items = db.Items.ToList(),
                LessonNotes = db.LessonNotes.ToList(),
                StudyLogs = db.StudyLogs.Select(l => new StudyDayLog { Date = l.Date, ReviewCount = l.ReviewCount, CorrectCount = l.CorrectCount }).ToList(),
                DailyStreak = db.DailyStreak,
                LastStudyDate = db.LastStudyDate,
                TotalReviewsToday = db.TotalReviewsToday,
                ReviewsTodayDate = db.ReviewsTodayDate
            };

            var settings = LoadSettings();
            SaveLocal(snapshot, settings);

            if (string.IsNullOrWhiteSpace(settings.CurrentUsername))
            {
                IsCloudConnected = false;
                LastSyncMessage = "💾 Lưu trên máy (Chế độ khách)";
                return;
            }
            if (!IsValidMongoUri(settings.MongoConnectionString))
                return;

            string userId = ResolveUserId(settings);
            try
            {
                SaveToMongo(snapshot, settings.MongoConnectionString, settings.MongoDatabaseName, userId);
                IsCloudConnected = true;
                LastSyncMessage = "☁ Đã lưu trực tuyến";
            }
            catch (Exception ex)
            {
                IsCloudConnected = false;
                LastSyncMessage = $"💾 Lỗi đồng bộ trực tuyến: {ex.Message}";
            }
        }
    }

    public async Task<(bool Success, string Message)> SubmitSupportTicketAsync(
        AppSettings settings,
        string category,
        string title,
        string description,
        string diagnostics)
    {
        var ticket = new SupportTicketItem
        {
            UserId = ResolveUserId(settings),
            Username = string.IsNullOrWhiteSpace(settings.CurrentUsername) ? "guest" : settings.CurrentUsername,
            Email = settings.CurrentEmail,
            Category = category,
            Title = title,
            Description = description,
            Diagnostics = diagnostics,
            Status = "Mới",
            CreatedAtUtc = DateTime.UtcNow
        };

        try
        {
            Directory.CreateDirectory(_baseDir);
            string localTicketsPath = Path.Combine(_baseDir, "support_tickets.json");
            List<SupportTicketItem> existing = [];
            if (File.Exists(localTicketsPath))
            {
                try
                {
                    existing = JsonSerializer.Deserialize<List<SupportTicketItem>>(File.ReadAllText(localTicketsPath), JsonOptions) ?? [];
                }
                catch { existing = []; }
            }
            existing.Add(ticket);
            File.WriteAllText(localTicketsPath, JsonSerializer.Serialize(existing, JsonOptions));

            if (IsValidMongoUri(settings.MongoConnectionString))
            {
                var client = CreateMongoClient(settings.MongoConnectionString);
                var db = client.GetDatabase(string.IsNullOrWhiteSpace(settings.MongoDatabaseName)
                    ? "HocNhatCungMangJP"
                    : settings.MongoDatabaseName.Trim());
                await db.GetCollection<SupportTicketItem>("support_tickets").InsertOneAsync(ticket);
                return (true, "✅ Đã gửi phản hồi lên hệ thống hỗ trợ trực tuyến MăngJP!");
            }

            return (true, "💾 Đã lưu phản hồi trên máy (hãy sao chép nội dung hoặc kết nối mạng để gửi trực tiếp).");
        }
        catch (Exception ex)
        {
            return (false, $"Đã lưu trên máy, chưa gửi được trực tuyến: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message)> TestMongoConnectionAsync(string connectionString, string databaseName)
    {
        if (!IsValidMongoUri(connectionString))
            return (false, "Chuỗi kết nối chưa hợp lệ hoặc vẫn còn placeholder <db_username>.");

        try
        {
            var client = CreateMongoClient(connectionString);
            var db = client.GetDatabase(string.IsNullOrWhiteSpace(databaseName) ? "HocNhatCungMangJP" : databaseName.Trim());
            await db.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
            return (true, "Kết nối đồng bộ trực tuyến thành công!");
        }
        catch (Exception ex)
        {
            return (false, $"Kết nối thất bại: {ex.Message}");
        }
    }

    // AES-256-CBC encrypted default cluster URI (decoded automatically when user settings are blank).
    private const string EmbeddedUriKeyB64 = "hRbOTQ1ePvmlsg5gCBNLxXQ3lZgYnxd2C1F3b4eFST8=";
    private const string EmbeddedUriIvB64 = "9rREr6dW5pLOUMzVlkgdIQ==";
    private const string EmbeddedUriCipherB64 = "XzHAoDurNCcFgTPda9bzqvNhleLmd+v6gngSz6Zl8dT8HDGw1znbfF3EmKQrWE05yHKNBLVgkbGNjqNg7pNxEY2owQMxxdFT+rgn3PYlbCPKeIMsfpHRKFhUrCfBXl5e";

    public static string GetEmbeddedMongoConnectionString()
    {
        try
        {
            using var aes = System.Security.Cryptography.Aes.Create();
            aes.Key = Convert.FromBase64String(EmbeddedUriKeyB64);
            aes.IV = Convert.FromBase64String(EmbeddedUriIvB64);
            aes.Mode = System.Security.Cryptography.CipherMode.CBC;
            aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
            byte[] cipher = Convert.FromBase64String(EmbeddedUriCipherB64);
            byte[] plain = aes.CreateDecryptor().TransformFinalBlock(cipher, 0, cipher.Length);
            string uri = System.Text.Encoding.UTF8.GetString(plain).Trim();
            return IsValidMongoUri(uri) ? uri : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public AppSettings LoadSettings()
    {
        Directory.CreateDirectory(_baseDir);
        if (!File.Exists(_settingsPath))
        {
            var defaults = new AppSettings
            {
                MongoConnectionString = GetEmbeddedMongoConnectionString()
            };
            SaveSettings(defaults);
            return defaults;
        }

        try
        {
            string json = File.ReadAllText(_settingsPath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            bool needsSave = false;
            if (!IsValidMongoUri(loaded.MongoConnectionString))
            {
                string embedded = GetEmbeddedMongoConnectionString();
                if (IsValidMongoUri(embedded))
                {
                    loaded.MongoConnectionString = embedded;
                    needsSave = true;
                }
            }
            if (string.IsNullOrWhiteSpace(loaded.GeminiApiKey))
            {
                loaded.GeminiApiKey = new AppSettings().GeminiApiKey;
            }
            if (string.IsNullOrWhiteSpace(loaded.GeminiModel) || loaded.GeminiModel == "gemini-2.5-flash")
            {
                loaded.GeminiModel = "gemini-3-flash-preview";
            }
            if (!loaded.MigratedFrom38Flash && loaded.GeminiModel == "gemini-3.8-flash")
            {
                loaded.GeminiModel = "gemini-3-flash-preview";
                loaded.MigratedFrom38Flash = true;
                needsSave = true;
            }
            else if (!loaded.MigratedFrom38Flash)
            {
                loaded.MigratedFrom38Flash = true;
            }
            if (needsSave)
            {
                SaveSettings(loaded);
            }
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        Directory.CreateDirectory(_baseDir);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_settingsPath, json);
    }

    private MangJpDatabase LoadLocalOrSeed(AppSettings? settings = null)
    {
        settings ??= LoadSettings();
        string path = GetDbPath(settings);
        if (!File.Exists(path))
        {
            var seeded = CreateStarterDatabase();
            SaveLocal(seeded, settings);
            return seeded;
        }

        try
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<MangJpDatabase>(json, JsonOptions) ?? new MangJpDatabase();
        }
        catch
        {
            return new MangJpDatabase();
        }
    }

    private void SaveLocal(MangJpDatabase db, AppSettings? settings = null)
    {
        Directory.CreateDirectory(_baseDir);
        settings ??= LoadSettings();
        string path = GetDbPath(settings);
        string json = JsonSerializer.Serialize(db, JsonOptions);
        File.WriteAllText(path, json);
        if (db.Items.Count > 0)
            File.WriteAllText(path + ".bak", json);
    }

    public IMongoDatabase? TryGetMongoDatabase(AppSettings settings)
    {
        if (!IsValidMongoUri(settings.MongoConnectionString)) return null;
        var client = CreateMongoClient(settings.MongoConnectionString);
        return client.GetDatabase(string.IsNullOrWhiteSpace(settings.MongoDatabaseName)
            ? "HocNhatCungMangJP"
            : settings.MongoDatabaseName.Trim());
    }

    public async Task<SystemAppConfig?> GetSystemAppConfigAsync(AppSettings settings)
    {
        var db = TryGetMongoDatabase(settings);
        if (db == null) return null;
        var col = db.GetCollection<SystemAppConfig>("app_config");
        return await col.Find(c => c.Id == "global").FirstOrDefaultAsync();
    }

    public async Task<(bool Synced, SystemAppConfig? Config, string Message)> SyncSystemGeminiConfigAsync(AppSettings settings)
    {
        try
        {
            var cfg = await GetSystemAppConfigAsync(settings);
            if (cfg == null)
                return (false, null, "Chưa có cấu hình Gemini API trên DB.");

            bool changed = false;
            if (!string.IsNullOrWhiteSpace(cfg.GeminiApiKey) && settings.GeminiApiKey != cfg.GeminiApiKey.Trim())
            {
                settings.GeminiApiKey = cfg.GeminiApiKey.Trim();
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(cfg.GeminiModel) && settings.GeminiModel != cfg.GeminiModel.Trim())
            {
                settings.GeminiModel = cfg.GeminiModel.Trim();
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(cfg.GoogleSearchApiKey) && settings.GoogleSearchApiKey != cfg.GoogleSearchApiKey.Trim())
            {
                settings.GoogleSearchApiKey = cfg.GoogleSearchApiKey.Trim();
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(cfg.GoogleSearchEngineId) && settings.GoogleSearchEngineId != cfg.GoogleSearchEngineId.Trim())
            {
                settings.GoogleSearchEngineId = cfg.GoogleSearchEngineId.Trim();
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(cfg.PixabayApiKey) && settings.PixabayApiKey != cfg.PixabayApiKey.Trim())
            {
                settings.PixabayApiKey = cfg.PixabayApiKey.Trim();
                changed = true;
            }
            if (changed)
                SaveSettings(settings);

            return (true, cfg, "✅ Đã đồng bộ Gemini API từ DB.");
        }
        catch (Exception ex)
        {
            return (false, null, $"Lỗi đọc cấu hình Gemini từ DB: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message)> SaveSystemAppConfigAsync(
        AppSettings settings,
        string geminiApiKey,
        string geminiModel,
        string updatedBy = "admin",
        string? googleSearchApiKey = null,
        string? googleSearchEngineId = null,
        string? pixabayApiKey = null)
    {
        string cleanKey = geminiApiKey.Trim();
        string cleanModel = string.IsNullOrWhiteSpace(geminiModel) ? "gemini-3-flash-preview" : geminiModel.Trim();
        string cleanGKey = (googleSearchApiKey ?? settings.GoogleSearchApiKey ?? string.Empty).Trim();
        string cleanGCx = (googleSearchEngineId ?? settings.GoogleSearchEngineId ?? string.Empty).Trim();
        string cleanPixabay = (pixabayApiKey ?? settings.PixabayApiKey ?? string.Empty).Trim();

        try
        {
            var db = TryGetMongoDatabase(settings);
            if (db == null)
                return (false, "Chưa kết nối được MongoDB để lưu cấu hình hệ thống.");

            var col = db.GetCollection<SystemAppConfig>("app_config");
            var cfg = new SystemAppConfig
            {
                Id = "global",
                GeminiApiKey = cleanKey,
                GeminiModel = cleanModel,
                GoogleSearchApiKey = cleanGKey,
                GoogleSearchEngineId = cleanGCx,
                PixabayApiKey = cleanPixabay,
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedBy = updatedBy
            };
            await col.ReplaceOneAsync(c => c.Id == "global", cfg, new ReplaceOptions { IsUpsert = true });

            settings.GeminiApiKey = cleanKey;
            settings.GeminiModel = cleanModel;
            settings.GoogleSearchApiKey = cleanGKey;
            settings.GoogleSearchEngineId = cleanGCx;
            settings.PixabayApiKey = cleanPixabay;
            SaveSettings(settings);

            return (true, "✅ Đã lưu cấu hình API lên DB và áp dụng cho toàn hệ thống!");
        }
        catch (Exception ex)
        {
            return (false, $"❌ Lỗi lưu cấu hình lên DB: {ex.Message}");
        }
    }

    private string KanjiCachePath => Path.Combine(_baseDir, "kanji_cache.json");

    public async Task<KanjiAnalysis?> GetKanjiAnalysisAsync(AppSettings settings, string kanji)
    {
        string key = kanji.Trim();
        if (string.IsNullOrWhiteSpace(key)) return null;

        var localList = LoadKanjiCacheLocal();
        var local = localList.FirstOrDefault(k => k.Kanji == key);
        if (local != null) return local;

        try
        {
            var db = TryGetMongoDatabase(settings);
            if (db != null)
            {
                var col = db.GetCollection<KanjiAnalysis>("kanji_analysis");
                var remote = await col.Find(k => k.Id == key || k.Kanji == key).FirstOrDefaultAsync();
                if (remote != null)
                {
                    remote.Id = key;
                    remote.Kanji = key;
                    UpsertKanjiCacheLocal(localList, remote);
                    return remote;
                }
            }
        }
        catch { /* offline fallback */ }

        return null;
    }

    public async Task SaveKanjiAnalysisAsync(AppSettings settings, KanjiAnalysis analysis)
    {
        string key = analysis.Kanji.Trim();
        if (string.IsNullOrWhiteSpace(key)) return;

        analysis.Id = key;
        analysis.Kanji = key;
        analysis.UpdatedAtUtc = DateTime.UtcNow;

        var localList = LoadKanjiCacheLocal();
        UpsertKanjiCacheLocal(localList, analysis);

        try
        {
            var db = TryGetMongoDatabase(settings);
            if (db != null)
            {
                var col = db.GetCollection<KanjiAnalysis>("kanji_analysis");
                await col.ReplaceOneAsync(k => k.Id == key, analysis, new ReplaceOptions { IsUpsert = true });
            }
        }
        catch { /* keep local cache */ }
    }

    private List<KanjiAnalysis> LoadKanjiCacheLocal()
    {
        try
        {
            if (!File.Exists(KanjiCachePath)) return [];
            return JsonSerializer.Deserialize<List<KanjiAnalysis>>(File.ReadAllText(KanjiCachePath), JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void UpsertKanjiCacheLocal(List<KanjiAnalysis> list, KanjiAnalysis item)
    {
        try
        {
            Directory.CreateDirectory(_baseDir);
            list.RemoveAll(k => k.Kanji == item.Kanji);
            list.Add(item);
            File.WriteAllText(KanjiCachePath, JsonSerializer.Serialize(list, JsonOptions));
        }
        catch { }
    }

    private static MongoClient CreateMongoClient(string connectionString)
    {
        string normalized = connectionString.Trim();
        lock (ClientLock)
        {
            if (_cachedClient != null && string.Equals(_cachedConnectionString, normalized, StringComparison.Ordinal))
                return _cachedClient;

            var settings = MongoClientSettings.FromConnectionString(normalized);
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
            settings.ConnectTimeout = TimeSpan.FromSeconds(5);
            _cachedClient = new MongoClient(settings);
            _cachedConnectionString = normalized;
            return _cachedClient;
        }
    }

    private static MangJpDatabase LoadFromMongo(string connectionString, string dbName, string userId)
    {
        var client = CreateMongoClient(connectionString);
        var database = client.GetDatabase(string.IsNullOrWhiteSpace(dbName) ? "HocNhatCungMangJP" : dbName.Trim());

        var decksCol = database.GetCollection<StudyDeck>("decks");
        var itemsCol = database.GetCollection<StudyItem>("items");
        var notesCol = database.GetCollection<LessonNote>("lesson_notes");
        var statsCol = database.GetCollection<UserStatsDoc>("user_stats");

        var decks = decksCol.Find(x => x.UserId == userId).ToList();
        var items = itemsCol.Find(x => x.UserId == userId).ToList();
        var lessonNotes = notesCol.Find(x => x.UserId == userId).ToList();
        var stats = statsCol.Find(x => x.Id == userId).FirstOrDefault();

        // One-time legacy migration: if this user has no data yet and no other user has claimed legacy docs, adopt them
        if (decks.Count == 0 && items.Count == 0 && lessonNotes.Count == 0)
        {
            bool anyOwnedExists = decksCol.CountDocuments(x => x.UserId != null && x.UserId != string.Empty) > 0;
            if (!anyOwnedExists)
            {
                decks = decksCol.Find(x => x.UserId == null || x.UserId == string.Empty).ToList();
                items = itemsCol.Find(x => x.UserId == null || x.UserId == string.Empty).ToList();
                lessonNotes = notesCol.Find(x => x.UserId == null || x.UserId == string.Empty).ToList();
                stats ??= statsCol.Find(x => x.Id == "default").FirstOrDefault();

                if (decks.Count > 0 || items.Count > 0 || lessonNotes.Count > 0)
                {
                    foreach (var d in decks) d.UserId = userId;
                    foreach (var i in items) i.UserId = userId;
                    foreach (var n in lessonNotes) n.UserId = userId;
                    decksCol.DeleteMany(x => x.UserId == null || x.UserId == string.Empty);
                    if (decks.Count > 0) decksCol.InsertMany(decks);
                    itemsCol.DeleteMany(x => x.UserId == null || x.UserId == string.Empty);
                    if (items.Count > 0) itemsCol.InsertMany(items);
                    notesCol.DeleteMany(x => x.UserId == null || x.UserId == string.Empty);
                    if (lessonNotes.Count > 0) notesCol.InsertMany(lessonNotes);
                }
            }
        }

        foreach (var d in decks)
        {
            if (d.CreatedAt.Kind == DateTimeKind.Utc) d.CreatedAt = d.CreatedAt.ToLocalTime();
        }
        foreach (var i in items)
        {
            if (i.NextReviewAt is { Kind: DateTimeKind.Utc } nr) i.NextReviewAt = nr.ToLocalTime();
            if (i.LastReviewedAt is { Kind: DateTimeKind.Utc } lr) i.LastReviewedAt = lr.ToLocalTime();
        }
        foreach (var n in lessonNotes)
        {
            n.StudyDate = (n.StudyDate.Kind == DateTimeKind.Utc ? n.StudyDate.ToLocalTime() : n.StudyDate).Date;
            if (n.UpdatedAt.Kind == DateTimeKind.Utc) n.UpdatedAt = n.UpdatedAt.ToLocalTime();
        }

        return new MangJpDatabase
        {
            Decks = decks,
            Items = items,
            LessonNotes = lessonNotes,
            StudyLogs = stats?.StudyLogs ?? [],
            DailyStreak = stats?.DailyStreak ?? 0,
            LastStudyDate = stats?.LastStudyDate,
            TotalReviewsToday = stats?.TotalReviewsToday ?? 0,
            ReviewsTodayDate = stats?.ReviewsTodayDate
        };
    }

    private static void SaveToMongo(MangJpDatabase db, string connectionString, string dbName, string userId)
    {
        var client = CreateMongoClient(connectionString);
        var database = client.GetDatabase(string.IsNullOrWhiteSpace(dbName) ? "HocNhatCungMangJP" : dbName.Trim());

        var decksCol = database.GetCollection<StudyDeck>("decks");
        var itemsCol = database.GetCollection<StudyItem>("items");
        var notesCol = database.GetCollection<LessonNote>("lesson_notes");
        var statsCol = database.GetCollection<UserStatsDoc>("user_stats");

        foreach (var d in db.Decks) d.UserId = userId;
        foreach (var i in db.Items) i.UserId = userId;
        var originalStudyDates = db.LessonNotes.Select(n => n.StudyDate.Date).ToList();
        foreach (var n in db.LessonNotes)
        {
            n.UserId = userId;
            var d = n.StudyDate.Date;
            // Store as noon UTC so calendar date never shifts across timezones
            n.StudyDate = new DateTime(d.Year, d.Month, d.Day, 12, 0, 0, DateTimeKind.Utc);
        }

        // Atomic upsert first, then prune only removed IDs (never DeleteMany before InsertMany)
        SyncCollection(decksCol, db.Decks, d => d.Id, x => x.UserId == userId);
        SyncCollection(itemsCol, db.Items, i => i.Id, x => x.UserId == userId);
        SyncCollection(notesCol, db.LessonNotes, n => n.Id, x => x.UserId == userId);

        for (int idx = 0; idx < db.LessonNotes.Count; idx++)
            db.LessonNotes[idx].StudyDate = originalStudyDates[idx];

        var statsDoc = new UserStatsDoc
        {
            Id = userId,
            DailyStreak = db.DailyStreak,
            LastStudyDate = db.LastStudyDate,
            TotalReviewsToday = db.TotalReviewsToday,
            ReviewsTodayDate = db.ReviewsTodayDate,
            StudyLogs = db.StudyLogs
        };
        statsCol.ReplaceOne(x => x.Id == userId, statsDoc, new ReplaceOptions { IsUpsert = true });
    }

    private static void SyncCollection<T>(
        IMongoCollection<T> col,
        List<T> docs,
        Func<T, string> getId,
        System.Linq.Expressions.Expression<Func<T, bool>> userFilter)
    {
        if (docs.Count > 0)
        {
            var writes = docs
                .Select(doc => new ReplaceOneModel<T>(
                    Builders<T>.Filter.Eq("_id", getId(doc)),
                    doc) { IsUpsert = true })
                .ToList();
            col.BulkWrite(writes, new BulkWriteOptions { IsOrdered = false });
        }

        var activeIds = docs.Select(getId).ToHashSet(StringComparer.Ordinal);
        var staleFilter = Builders<T>.Filter.And(
            Builders<T>.Filter.Where(userFilter),
            Builders<T>.Filter.Nin("_id", activeIds));
        col.DeleteMany(staleFilter);
    }

    private sealed class UserStatsDoc
    {
        [BsonId]
        public string Id { get; set; } = "default";
        public int DailyStreak { get; set; }
        public DateTime? LastStudyDate { get; set; }
        public int TotalReviewsToday { get; set; }
        public DateTime? ReviewsTodayDate { get; set; }
        public List<StudyDayLog> StudyLogs { get; set; } = [];
    }

    private static MangJpDatabase CreateStarterDatabase()
    {
        var now = DateTime.Now;
        var deck = new StudyDeck
        {
            Title = "[Dữ liệu mẫu] Bộ từ vựng — Giao tiếp & Ngữ pháp cơ bản",
            Description = "Dữ liệu mẫu để bạn trải nghiệm ngay Flashcard, Trắc nghiệm, Ghép thẻ & Ôn tập.",
            CreatedAt = now
        };

        var items = new List<StudyItem>
        {
            new()
            {
                DeckId = deck.Id, Type = StudyItemType.Vocabulary,
                Term = "覚える", Reading = "おぼえる", Meaning = "ghi nhớ, nhớ",
                ExampleJp = "毎日新しい単語を十個覚えます。",
                ExampleVi = "Mỗi ngày tôi nhớ 10 từ vựng mới.",
                Note = "Tha động từ nhóm 2",
                Status = MasteryStatus.Forgotten, NextReviewAt = now.AddMinutes(-5)
            },
            new()
            {
                DeckId = deck.Id, Type = StudyItemType.Vocabulary,
                Term = "復習する", Reading = "ふくしゅうする", Meaning = "ôn tập",
                ExampleJp = "寝る前に今日の文法を復習します。",
                ExampleVi = "Trước khi ngủ tôi ôn lại ngữ pháp hôm nay.",
                Note = "Danh từ + する",
                Status = MasteryStatus.Learning, Repetitions = 1, IntervalDays = 1,
                NextReviewAt = now.AddHours(-1)
            },
            new()
            {
                DeckId = deck.Id, Type = StudyItemType.Vocabulary,
                Term = "頑張る", Reading = "がんばる", Meaning = "cố gắng, nỗ lực",
                ExampleJp = "日本語の試験に向けて頑張りましょう！",
                ExampleVi = "Hãy cùng cố gắng cho kỳ thi tiếng Nhật nào!",
                Note = "Động từ nhóm 1",
                Status = MasteryStatus.New
            },
            new()
            {
                DeckId = deck.Id, Type = StudyItemType.Grammar,
                Term = "〜てしまう", Reading = "〜てしまう", Meaning = "lỡ làm gì / hoàn thành xong",
                ExampleJp = "大事な約束を忘れてしまった。",
                ExampleVi = "Tôi lỡ quên mất cuộc hẹn quan trọng rồi.",
                Note = "Thường mang sắc thái tiếc nuối hoặc hoàn tất",
                Status = MasteryStatus.New
            },
            new()
            {
                DeckId = deck.Id, Type = StudyItemType.Vocabulary,
                Term = "習慣", Reading = "しゅうかん", Meaning = "thói quen",
                ExampleJp = "早起きの習慣をつけたいです。",
                ExampleVi = "Tôi muốn tạo thói quen dậy sớm.",
                Note = "Kanji: TẬP QUÁN",
                Status = MasteryStatus.Mastered, Repetitions = 4, IntervalDays = 14,
                NextReviewAt = now.AddDays(10)
            },
            new()
            {
                DeckId = deck.Id, Type = StudyItemType.Note,
                Term = "は vs が", Reading = "わ vs が", Meaning = "chủ đề câu vs chủ ngữ mới",
                ExampleJp = "私が田中です。(Tôi là Tanaka - nhấn mạnh ai)",
                ExampleVi = "は giới thiệu chủ đề đã biết; が nhấn mạnh thông tin mới.",
                Note = "Ghi chú ngữ pháp cốt lõi N5-N4",
                Status = MasteryStatus.New
            }
        };

        var sampleNote = new LessonNote
        {
            StudyDate = now.Date,
            StudyTime = "20:00 - 21:30",
            Title = "[Dữ liệu mẫu] Buổi 1 — Ôn trợ từ は/が & Mẫu 〜てしまう",
            YoutubeLink1 = "https://www.youtube.com/",
            ContentPlainText = "Dữ liệu mẫu buổi học:\n• Phân biệt は (chủ đề) và が (chủ ngữ mới)\n• Mẫu 〜てしまう diễn tả lỡ làm gì hoặc hoàn thành trọn vẹn",
            Homework = "Đặt 5 câu với 〜てしまう và ôn lại bộ từ mẫu.",
            NextSessionPlan = "Học ngữ pháp 〜ておく và luyện nghe N4.",
            UpdatedAt = now
        };

        return new MangJpDatabase
        {
            Decks = [deck],
            Items = items,
            LessonNotes = [sampleNote]
        };
    }
}
