using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;

namespace MangJP.App.Services;

public static class JapaneseTtsService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static MediaPlayer? _player;

    public static void SpeakAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        string clean = text.Trim();
        Task.Run(async () =>
        {
            // 1. Prefer natural online Japanese TTS at a clear, unhurried pace (cached locally)
            try
            {
                string cacheDir = Path.Combine(Path.GetTempPath(), "mangjp_tts_cache");
                Directory.CreateDirectory(cacheDir);
                string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clean)))[..16];
                string cachePath = Path.Combine(cacheDir, $"{hash}.mp3");

                if (!File.Exists(cachePath))
                {
                    string url = $"https://translate.google.com/translate_tts?ie=UTF-8&tl=ja&client=tw-ob&ttsspeed=0.82&q={Uri.EscapeDataString(clean)}";
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.UserAgent.ParseAdd("Mozilla/5.0");
                    using var resp = await Http.SendAsync(req);
                    if (resp.IsSuccessStatusCode)
                    {
                        byte[] mp3 = await resp.Content.ReadAsByteArrayAsync();
                        if (mp3.Length > 0)
                            await File.WriteAllBytesAsync(cachePath, mp3);
                    }
                }

                if (File.Exists(cachePath))
                {
                    System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                    {
                        _player?.Stop();
                        _player?.Close();
                        _player = new MediaPlayer();
                        _player.Open(new Uri(cachePath));
                        _player.SpeedRatio = 0.92;
                        _player.Play();
                    });
                    return;
                }
            }
            catch
            {
                // Fall back to offline Windows SAPI5 voice
            }

            // 2. Offline fallback: Windows Japanese voice at slower rate (-2)
            try
            {
                var voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (voiceType != null)
                {
                    dynamic? voice = Activator.CreateInstance(voiceType);
                    if (voice != null)
                    {
                        dynamic voices = voice.GetVoices("Language=411");
                        if (voices.Count > 0)
                        {
                            voice.Voice = voices.Item(0);
                            voice.Rate = -2;
                            voice.Speak(clean, 1);
                        }
                    }
                }
            }
            catch
            {
                // Best-effort TTS
            }
        });
    }
}
