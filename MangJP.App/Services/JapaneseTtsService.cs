namespace MangJP.App.Services;

public static class JapaneseTtsService
{
    public static void SpeakAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        Task.Run(() =>
        {
            try
            {
                var voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (voiceType == null) return;
                dynamic? voice = Activator.CreateInstance(voiceType);
                if (voice == null) return;

                // Try to pick a Japanese voice if installed on Windows
                dynamic voices = voice.GetVoices("Language=411");
                if (voices.Count > 0)
                {
                    voice.Voice = voices.Item(0);
                }

                voice.Rate = 0;
                voice.Speak(text, 1); // SVSFlagsAsync = 1
            }
            catch
            {
                // TTS is best-effort if Windows Japanese voice is not installed
            }
        });
    }
}
