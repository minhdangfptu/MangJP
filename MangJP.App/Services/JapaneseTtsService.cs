using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace MangJP.App.Services;

public static class JapaneseTtsService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly object MciLock = new();
    private static string? _activeAlias;
    private static int _playVersion;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? returnValue, int returnLength, IntPtr hwndCallback);

    public static string GetSpeakableText(string? term, string? reading)
    {
        if (!string.IsNullOrWhiteSpace(reading) && ContainsJapaneseKana(reading))
            return reading.Trim();
        return (term ?? string.Empty).Trim();
    }

    private static bool ContainsJapaneseKana(string text)
    {
        foreach (char c in text)
        {
            if ((c >= '\u3040' && c <= '\u309F') || (c >= '\u30A0' && c <= '\u30FF'))
                return true;
        }
        return false;
    }

    public static void Stop()
    {
        Interlocked.Increment(ref _playVersion);
        CloseActiveAlias();
    }

    private static void CloseActiveAlias()
    {
        lock (MciLock)
        {
            if (string.IsNullOrEmpty(_activeAlias)) return;
            try
            {
                mciSendString($"stop {_activeAlias}", null, 0, IntPtr.Zero);
                mciSendString($"close {_activeAlias}", null, 0, IntPtr.Zero);
            }
            catch { }
            _activeAlias = null;
        }
    }

    public static void SpeakAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        string clean = text.Trim();
        int myVersion = Interlocked.Increment(ref _playVersion);

        Task.Run(async () =>
        {
            // 1. Prefer natural online Japanese TTS at a clear, unhurried pace (cached locally)
            try
            {
                string cacheDir = Path.Combine(Path.GetTempPath(), "mangjp_tts_cache_v2");
                Directory.CreateDirectory(cacheDir);
                string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clean)))[..16];
                string cachePath = Path.Combine(cacheDir, $"{hash}.mp3");

                if (File.Exists(cachePath) && new FileInfo(cachePath).Length < 512)
                {
                    try { File.Delete(cachePath); } catch { }
                }

                if (!File.Exists(cachePath))
                {
                    string url = $"https://translate.google.com/translate_tts?ie=UTF-8&tl=ja&client=gtx&ttsspeed=1.0&q={Uri.EscapeDataString(clean)}";
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.UserAgent.ParseAdd("Mozilla/5.0");
                    using var resp = await Http.SendAsync(req);
                    if (myVersion != Volatile.Read(ref _playVersion))
                        return;

                    string? contentType = resp.Content.Headers.ContentType?.MediaType;
                    if (resp.IsSuccessStatusCode && (contentType == null || contentType.Contains("audio", StringComparison.OrdinalIgnoreCase)))
                    {
                        byte[] mp3 = await resp.Content.ReadAsByteArrayAsync();
                        if (mp3.Length > 512)
                        {
                            string tmp = cachePath + ".tmp";
                            await File.WriteAllBytesAsync(tmp, mp3);
                            File.Move(tmp, cachePath, overwrite: true);
                        }
                    }
                }

                if (myVersion != Volatile.Read(ref _playVersion))
                    return;

                if (File.Exists(cachePath) && PlayMp3WithMci(cachePath, myVersion))
                    return;
            }
            catch
            {
                // Fall back to offline Windows SAPI5 voice
            }

            if (myVersion == Volatile.Read(ref _playVersion))
                SpeakOfflineSapi(clean, myVersion);
        });
    }

    private static bool PlayMp3WithMci(string filePath, int myVersion)
    {
        string alias = $"mangjp_tts_{myVersion}";
        try
        {
            CloseActiveAlias();
            if (myVersion != Volatile.Read(ref _playVersion))
                return true;

            int openRc;
            lock (MciLock)
            {
                if (myVersion != Volatile.Read(ref _playVersion))
                    return true;
                openRc = mciSendString($"open \"{filePath}\" type mpegvideo alias {alias}", null, 0, IntPtr.Zero);
                if (openRc != 0)
                    return false;
                _activeAlias = alias;
                mciSendString($"setaudio {alias} volume to 1000", null, 0, IntPtr.Zero);
                mciSendString($"set {alias} speed 880", null, 0, IntPtr.Zero);
                mciSendString($"seek {alias} to start", null, 0, IntPtr.Zero);
            }

            // Wait synchronously on the background thread (matches PowerShell sample) so audio buffer never clips
            int playRc = mciSendString($"play {alias} wait", null, 0, IntPtr.Zero);
            lock (MciLock)
            {
                try
                {
                    mciSendString($"close {alias}", null, 0, IntPtr.Zero);
                    if (_activeAlias == alias)
                        _activeAlias = null;
                }
                catch { }
            }
            return playRc == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void SpeakOfflineSapi(string clean, int myVersion)
    {
        if (myVersion != Volatile.Read(ref _playVersion))
            return;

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
                        voice.Rate = 0;
                        voice.Speak(clean, 1);
                    }
                }
            }
        }
        catch
        {
            // Best-effort TTS
        }
    }
}
