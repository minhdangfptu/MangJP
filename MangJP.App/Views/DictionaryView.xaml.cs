using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Clipboard;
using Orientation = System.Windows.Controls.Orientation;

namespace MangJP.App.Views;

public partial class DictionaryView : System.Windows.Controls.UserControl
{
    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    }) { Timeout = TimeSpan.FromSeconds(10) };

    private readonly GeminiParserService _gemini = new();
    private readonly List<StudyItem> _results = [];
    private readonly Dictionary<string, List<StudyItem>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _lookupCts;
    private List<StudyDeck> _existingDecks = [];
    private string? _selectedExistingDeckId;
    private bool _createNewDeckMode;

    public Func<AppSettings>? GetSettings { get; set; }
    public Func<IEnumerable<StudyItem>>? GetExistingItems { get; set; }
    public Func<IEnumerable<StudyDeck>>? GetExistingDecks { get; set; }
    public Action<StudyItem, string?, string?>? OnSaveWord { get; set; }
    public Action<string>? OnAnalyzeKanjiRequested { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public DictionaryView()
    {
        InitializeComponent();
        DictNewDeckTitleBox.Text = $"Từ điển {DateTime.Now:dd/MM/yyyy}";
        RenderDeckDropdown();
    }

    public void SetExistingDecks(List<StudyDeck> decks)
    {
        _existingDecks = decks.OrderByDescending(d => d.CreatedAt).ToList();
        if (_selectedExistingDeckId != null && _existingDecks.All(d => d.Id != _selectedExistingDeckId))
            _selectedExistingDeckId = null;

        UpdateSelectedDeckUi();
        RenderDeckDropdown();
    }

    public void LookupWord(string query)
    {
        string clean = query?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(clean)) return;
        DictSearchBox.Text = clean;
        _ = LookupTextAsync(clean);
    }

    private void OnToggleDeckPopupClick(object sender, RoutedEventArgs e)
    {
        DictDeckPickerPopup.IsOpen = !DictDeckPickerPopup.IsOpen;
        if (DictDeckPickerPopup.IsOpen)
        {
            DictDeckSearchBox.Text = string.Empty;
            RenderDeckDropdown();
            Dispatcher.BeginInvoke(() => DictDeckSearchBox.Focus());
        }
    }

    private void OnDeckSearchChanged(object sender, TextChangedEventArgs e) => RenderDeckDropdown();

    private void RenderDeckDropdown()
    {
        DictDeckDropdownList.Children.Clear();

        void AddOption(string? deckId, bool isNewMode, string title, string? subtitle = null)
        {
            bool isSelected = _createNewDeckMode == isNewMode && _selectedExistingDeckId == deckId;
            var btn = new Button
            {
                Cursor = System.Windows.Input.Cursors.Hand,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 2),
                BorderThickness = new Thickness(0)
            };

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border), "Bd");
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            borderFactory.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 7));
            borderFactory.SetResourceReference(Border.BackgroundProperty, isSelected ? "AccentSoftBg" : "BgCard");

            var presenterFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            presenterFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Left);
            presenterFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenterFactory);
            template.VisualTree = borderFactory;

            if (!isSelected)
            {
                var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, FindResource("BgCardHover")) { TargetName = "Bd" });
                template.Triggers.Add(hoverTrigger);
            }
            btn.Template = template;

            var stack = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            var t = new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = isSelected ? FontWeights.Bold : FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, isSelected ? "AccentSoftFg" : "TextPrimary");
            stack.Children.Add(t);

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = new TextBlock
                {
                    Text = subtitle,
                    FontSize = 10.5,
                    Margin = new Thickness(0, 1, 0, 0),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left
                };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                stack.Children.Add(sub);
            }

            btn.Content = stack;
            btn.Click += (_, _) =>
            {
                _selectedExistingDeckId = deckId;
                _createNewDeckMode = isNewMode;
                DictDeckPickerPopup.IsOpen = false;
                UpdateSelectedDeckUi();
                RenderDeckDropdown();
            };
            DictDeckDropdownList.Children.Add(btn);
        }

        AddOption(null, false, "⚡ Tự động (Buổi học hôm nay / Từ điển)");
        AddOption(null, true, "➕ Tạo bộ từ mới");

        string query = DictDeckSearchBox.Text.Trim();
        var filtered = string.IsNullOrWhiteSpace(query)
            ? _existingDecks
            : _existingDecks.Where(d => VietnameseSearchHelper.MatchesQuery(query, d.Title)).ToList();

        foreach (var d in filtered)
            AddOption(d.Id, false, d.Title, $"Ngày tạo: {d.CreatedAt:dd/MM/yyyy}");
    }

    private void UpdateSelectedDeckUi()
    {
        if (_createNewDeckMode)
        {
            DictTargetDeckLabel.Text = "➕ Tạo bộ từ mới";
            DictNewDeckTitleBox.Visibility = Visibility.Visible;
            return;
        }

        DictNewDeckTitleBox.Visibility = Visibility.Collapsed;
        var selected = _selectedExistingDeckId == null
            ? null
            : _existingDecks.FirstOrDefault(d => d.Id == _selectedExistingDeckId);
        DictTargetDeckLabel.Text = selected?.Title ?? "⚡ Tự động (Hôm nay / Từ điển)";
    }

    private void OnSearchKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = LookupTextAsync(DictSearchBox.Text);
        }
        else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Clipboard.ContainsImage())
        {
            e.Handled = true;
            var img = Clipboard.GetImage();
            if (img == null) return;
            using var ms = new MemoryStream();
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            enc.Save(ms);
            _ = LookupImageAsync(ms.ToArray(), "image/png");
        }
    }

    private void OnPickImageClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn ảnh chứa từ vựng tiếng Nhật",
            Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
        };
        if (dlg.ShowDialog() == true)
        {
            string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            string mime = ext is ".jpg" or ".jpeg" ? "image/jpeg" : ext == ".webp" ? "image/webp" : "image/png";
            _ = LookupImageAsync(File.ReadAllBytes(dlg.FileName), mime);
        }
    }

    private void OnLookupClick(object sender, RoutedEventArgs e)
    {
        _ = LookupTextAsync(DictSearchBox.Text);
    }

    private async Task LookupImageAsync(byte[] bytes, string mime)
    {
        var settings = GetSettings?.Invoke() ?? new AppSettings();
        DictLookupBtn.IsEnabled = false;
        DictPickImgBtn.IsEnabled = false;
        DictProgressBar.Visibility = Visibility.Visible;
        DictStatusText.Text = "⏳ Gemini AI đang nhận diện từ vựng từ ảnh...";

        try
        {
            var res = await _gemini.ParseAsync(settings.GeminiApiKey, settings.GeminiModel, DictSearchBox.Text, bytes, mime);
            _results.Clear();
            if (res.Success)
            {
                _results.AddRange(res.Items);
                DictStatusText.Text = $"✅ Tìm thấy {_results.Count} từ vựng từ ảnh:";
            }
            else
            {
                DictStatusText.Text = res.ErrorMessage ?? "Không nhận diện được từ vựng.";
            }
            RenderResults();
        }
        finally
        {
            DictProgressBar.Visibility = Visibility.Collapsed;
            DictLookupBtn.IsEnabled = true;
            DictPickImgBtn.IsEnabled = true;
        }
    }

    private async Task LookupTextAsync(string query)
    {
        string clean = query.Trim();
        if (string.IsNullOrWhiteSpace(clean))
        {
            ShowToast?.Invoke("Vui lòng nhập từ cần tra.", false);
            return;
        }

        _lookupCts?.Cancel();
        _lookupCts?.Dispose();
        _lookupCts = new CancellationTokenSource();
        var ct = _lookupCts.Token;

        if (_cache.TryGetValue(clean, out var cached))
        {
            _results.Clear();
            _results.AddRange(cached.Select(x => new StudyItem
            {
                Type = x.Type,
                Term = x.Term,
                Reading = x.Reading,
                Meaning = x.Meaning,
                Note = x.Note
            }));
            DictStatusText.Text = $"⚡ Tìm thấy {_results.Count} kết quả cho \"{clean}\" (đã tra gần đây):";
            RenderResults();
            return;
        }

        DictLookupBtn.IsEnabled = false;
        DictProgressBar.Visibility = Visibility.Visible;
        DictStatusText.Text = $"⏳ Đang tra từ \"{clean}\" (Từ điển trực tuyến + Dịch nhanh)...";
        _results.Clear();
        RenderResults();

        try
        {
            var rawEntries = new List<(string Term, string Reading, string EngJoined, string Pos)>();

            // 1. Query Jisho with 5.5s timeout so slow Jisho responses don't hang the UI
            try
            {
                using var jishoCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                jishoCts.CancelAfter(TimeSpan.FromSeconds(5.5));
                string url = $"https://jisho.org/api/v1/search/words?keyword={Uri.EscapeDataString(clean)}";
                string json = await Http.GetStringAsync(url, jishoCts.Token);

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataArr))
                {
                    foreach (var entry in dataArr.EnumerateArray().Take(4))
                    {
                        string term = "";
                        string reading = "";
                        if (entry.TryGetProperty("japanese", out var jpArr) && jpArr.GetArrayLength() > 0)
                        {
                            var first = jpArr[0];
                            term = first.TryGetProperty("word", out var w) ? w.GetString() ?? "" : "";
                            reading = first.TryGetProperty("reading", out var r) ? r.GetString() ?? "" : "";
                            if (string.IsNullOrWhiteSpace(term)) term = reading;
                        }

                        var engMeanings = new List<string>();
                        string pos = "";
                        if (entry.TryGetProperty("senses", out var sensesArr) && sensesArr.GetArrayLength() > 0)
                        {
                            var s0 = sensesArr[0];
                            if (s0.TryGetProperty("english_definitions", out var defs))
                            {
                                foreach (var d in defs.EnumerateArray().Take(3))
                                    if (d.GetString() is { Length: > 0 } s) engMeanings.Add(s);
                            }
                            if (s0.TryGetProperty("parts_of_speech", out var posArr) && posArr.GetArrayLength() > 0)
                                pos = posArr[0].GetString() ?? "";
                        }

                        if (!string.IsNullOrWhiteSpace(term))
                            rawEntries.Add((term, reading, string.Join(", ", engMeanings), pos));
                    }
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Jisho timed out (>5.5s); fall back below
            }

            // 2. Translate all entries IN PARALLEL instead of sequentially (10x faster)
            if (rawEntries.Count > 0)
            {
                using var transCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                transCts.CancelAfter(TimeSpan.FromSeconds(4));

                var transTasks = rawEntries.Select(e => TranslateEnToViAsync(e.EngJoined, transCts.Token)).ToArray();
                string[] viMeanings = await Task.WhenAll(transTasks);

                for (int i = 0; i < rawEntries.Count; i++)
                {
                    var e = rawEntries[i];
                    string vi = viMeanings[i];
                    _results.Add(new StudyItem
                    {
                        Type = StudyItemType.Vocabulary,
                        Term = e.Term,
                        Reading = e.Reading,
                        Meaning = string.IsNullOrWhiteSpace(vi) ? e.EngJoined : vi,
                        Note = string.IsNullOrWhiteSpace(e.Pos) ? e.EngJoined : $"{e.Pos} · {e.EngJoined}"
                    });
                }
            }

            // 3. Fallback to Gemini AI if Jisho returned nothing or timed out
            if (_results.Count == 0 && !ct.IsCancellationRequested)
            {
                var settings = GetSettings?.Invoke() ?? new AppSettings();
                if (!string.IsNullOrWhiteSpace(settings.GeminiApiKey))
                {
                    DictStatusText.Text = "⏳ Jisho phản hồi chậm / không có kết quả, đang tra nhanh bằng Gemini AI...";
                    var aiRes = await _gemini.ParseAsync(settings.GeminiApiKey, settings.GeminiModel, clean);
                    if (aiRes.Success) _results.AddRange(aiRes.Items);
                }
            }

            if (_results.Count > 0)
            {
                _cache[clean] = _results.Select(x => new StudyItem
                {
                    Type = x.Type,
                    Term = x.Term,
                    Reading = x.Reading,
                    Meaning = x.Meaning,
                    Note = x.Note
                }).ToList();
            }

            DictStatusText.Text = _results.Count > 0
                ? $"✅ Tìm thấy {_results.Count} kết quả cho \"{clean}\":"
                : $"Không tìm thấy kết quả nào cho \"{clean}\".";
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer search
        }
        catch (Exception ex)
        {
            DictStatusText.Text = $"Lỗi tra từ: {ex.Message}";
        }
        finally
        {
            DictProgressBar.Visibility = Visibility.Collapsed;
            DictLookupBtn.IsEnabled = true;
            RenderResults();
        }
    }

    private static async Task<string> TranslateEnToViAsync(string eng, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(eng)) return "";
        try
        {
            string url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=vi&dt=t&q={Uri.EscapeDataString(eng)}";
            string raw = await Http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(raw);
            var arr = doc.RootElement[0];
            var sb = new System.Text.StringBuilder();
            foreach (var seg in arr.EnumerateArray())
                sb.Append(seg[0].GetString());
            return sb.ToString().Trim();
        }
        catch
        {
            return eng;
        }
    }

    private void RenderResults()
    {
        DictResultsPanel.Children.Clear();
        var existingItems = GetExistingItems?.Invoke() ?? [];
        var existingDecks = GetExistingDecks?.Invoke() ?? [];
        StudyItemDeduplicator.MarkDuplicates(_results, existingItems, existingDecks);

        foreach (var item in _results.ToList())
        {
            bool isDup = item.IsDuplicate;
            var row = new Border
            {
                BorderThickness = new Thickness(isDup ? 1 : 0.75),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            row.SetResourceReference(Border.BackgroundProperty, isDup ? "WarningBg" : "BgSubCard");
            row.SetResourceReference(Border.BorderBrushProperty, isDup ? "WarningFg" : "BorderDivider");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            string header = string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term
                ? item.Term
                : $"{item.Term} ({item.Reading})";
            var headerRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var headerTb = new TextBlock
            {
                Text = header,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            headerTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            headerRow.Children.Add(headerTb);

            if (isDup && !string.IsNullOrWhiteSpace(item.DuplicateSourceInfo))
            {
                var dupBadge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(0.75),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(10, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = item.DuplicateSourceInfo
                };
                dupBadge.SetResourceReference(Border.BackgroundProperty, "BgCard");
                dupBadge.SetResourceReference(Border.BorderBrushProperty, "WarningFg");
                var dupTb = new TextBlock
                {
                    Text = item.DuplicateSourceInfo,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    MaxWidth = 210,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                dupTb.SetResourceReference(TextBlock.ForegroundProperty, "WarningFg");
                dupBadge.Child = dupTb;
                headerRow.Children.Add(dupBadge);
            }
            info.Children.Add(headerRow);
            info.Children.Add(new TextBlock
            {
                Text = item.Meaning,
                FontSize = 13,
                Foreground = (Brush)FindResource("TextSecondary"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            if (!string.IsNullOrWhiteSpace(item.Note))
            {
                info.Children.Add(new TextBlock
                {
                    Text = item.Note,
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("TextMuted"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            Grid.SetColumn(info, 0);
            grid.Children.Add(info);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (GeminiParserService.ExtractUniqueKanji(item.Term).Count > 0)
            {
                var kanjiBtn = new Button
                {
                    Content = "🔍 Kanji",
                    Style = (Style)FindResource("MiniActionButtonStyle"),
                    ToolTip = "Phân tích bộ thủ, âm On/Kun, mẹo nhớ và từ ghép Kanji",
                    Margin = new Thickness(0, 0, 6, 0)
                };
                kanjiBtn.Click += (_, _) => OnAnalyzeKanjiRequested?.Invoke(item.Term);
                actions.Children.Add(kanjiBtn);
            }

            var speakBtn = new Button { Content = "🔊", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 6, 0) };
            speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
            actions.Children.Add(speakBtn);

            var saveBtn = new Button
            {
                Content = isDup ? "✓ Đã có" : "💾 Lưu",
                Style = (Style)FindResource(isDup ? "GhostButtonStyle" : "PrimaryButtonStyle"),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 6, 0),
                IsEnabled = !isDup
            };
            saveBtn.Click += (_, _) =>
            {
                string? newDeckTitle = _createNewDeckMode
                    ? (string.IsNullOrWhiteSpace(DictNewDeckTitleBox.Text) ? $"Từ điển {DateTime.Now:dd/MM/yyyy}" : DictNewDeckTitleBox.Text.Trim())
                    : null;
                OnSaveWord?.Invoke(item, _createNewDeckMode ? null : _selectedExistingDeckId, newDeckTitle);
                RenderResults();
            };
            actions.Children.Add(saveBtn);

            var skipBtn = new Button { Content = "✕ Bỏ qua", Style = (Style)FindResource("GhostButtonStyle"), Padding = new Thickness(10, 6, 10, 6) };
            skipBtn.Click += (_, _) =>
            {
                _results.Remove(item);
                RenderResults();
            };
            actions.Children.Add(skipBtn);

            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);

            row.Child = grid;
            DictResultsPanel.Children.Add(row);
        }
    }
}
