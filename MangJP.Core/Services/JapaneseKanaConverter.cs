using System.Text;

namespace MangJP.Core.Services;

public static class JapaneseKanaConverter
{
    private static readonly (string Romaji, string Hira)[] RomajiTable =
    [
        // 4-char / 3-char combos first
        ("ltsu", "っ"), ("xtsu", "っ"),
        ("kya", "きゃ"), ("kyu", "きゅ"), ("kyo", "きょ"),
        ("sha", "しゃ"), ("shi", "し"), ("shu", "しゅ"), ("sho", "しょ"),
        ("cha", "ちゃ"), ("chi", "ち"), ("chu", "ちゅ"), ("cho", "ちょ"),
        ("nya", "にゃ"), ("nyu", "にゅ"), ("nyo", "にょ"),
        ("hya", "ひゃ"), ("hyu", "ひゅ"), ("hyo", "ひょ"),
        ("mya", "みゃ"), ("myu", "みゅ"), ("myo", "みょ"),
        ("rya", "りゃ"), ("ryu", "りゅ"), ("ryo", "りょ"),
        ("gya", "ぎゃ"), ("gyu", "ぎゅ"), ("gyo", "ぎょ"),
        ("bya", "びゃ"), ("byu", "びゅ"), ("byo", "びょ"),
        ("pya", "ぴゃ"), ("pyu", "ぴゅ"), ("pyo", "ぴょ"),
        ("ja", "じゃ"), ("ju", "じゅ"), ("jo", "じょ"),
        ("jya", "じゃ"), ("jyu", "じゅ"), ("jyo", "じょ"),
        ("tsu", "つ"), ("dzu", "づ"), ("dji", "ぢ"),
        ("fa", "ふぁ"), ("fi", "ふぃ"), ("fu", "ふ"), ("fe", "ふぇ"), ("fo", "ふぉ"),

        // 2-char syllables
        ("ka", "か"), ("ki", "き"), ("ku", "く"), ("ke", "け"), ("ko", "こ"),
        ("sa", "さ"), ("si", "し"), ("su", "す"), ("se", "せ"), ("so", "そ"),
        ("ta", "た"), ("ti", "ち"), ("tu", "つ"), ("te", "て"), ("to", "と"),
        ("na", "な"), ("ni", "に"), ("nu", "ぬ"), ("ne", "ね"), ("no", "の"),
        ("ha", "は"), ("hi", "ひ"), ("hu", "ふ"), ("he", "へ"), ("ho", "ほ"),
        ("ma", "ま"), ("mi", "み"), ("mu", "む"), ("me", "め"), ("mo", "も"),
        ("ya", "や"), ("yu", "ゆ"), ("yo", "よ"),
        ("ra", "ら"), ("ri", "り"), ("ru", "る"), ("re", "れ"), ("ro", "ろ"),
        ("wa", "わ"), ("wi", "ゐ"), ("we", "ゑ"), ("wo", "を"),
        ("ga", "が"), ("gi", "ぎ"), ("gu", "ぐ"), ("ge", "げ"), ("go", "ご"),
        ("za", "ざ"), ("ji", "じ"), ("zi", "じ"), ("zu", "ず"), ("ze", "ぜ"), ("zo", "ぞ"),
        ("da", "だ"), ("di", "ぢ"), ("du", "づ"), ("de", "で"), ("do", "ど"),
        ("ba", "ば"), ("bi", "び"), ("bu", "ぶ"), ("be", "べ"), ("bo", "ぼ"),
        ("pa", "ぱ"), ("pi", "ぴ"), ("pu", "ぷ"), ("pe", "ぺ"), ("po", "ぽ"),
        ("nn", "ん"), ("n'", "ん"),

        // Single vowels
        ("a", "あ"), ("i", "い"), ("u", "う"), ("e", "え"), ("o", "お"),
        ("-", "ー")
    ];

    public static string ToHiragana(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        string fromKata = KatakanaToHiragana(input);
        return RomajiToHiragana(fromKata);
    }

    public static string ToKatakana(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        string hira = ToHiragana(input);
        return HiraganaToKatakana(hira);
    }

    public static string HiraganaToKatakana(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c >= '\u3041' && c <= '\u3096')
                sb.Append((char)(c + 0x60));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    public static string KatakanaToHiragana(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c >= '\u30A1' && c <= '\u30F6')
                sb.Append((char)(c - 0x60));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static string RomajiToHiragana(string input)
    {
        var sb = new StringBuilder(input.Length);
        string lower = input.ToLowerInvariant();
        int i = 0;

        while (i < lower.Length)
        {
            char c = lower[i];

            // Double consonant -> small tsu (っ), except 'n'
            if (i + 1 < lower.Length
                && c == lower[i + 1]
                && c >= 'a' && c <= 'z'
                && c != 'a' && c != 'i' && c != 'u' && c != 'e' && c != 'o' && c != 'n')
            {
                sb.Append('っ');
                i++;
                continue;
            }

            bool matched = false;
            foreach (var (romaji, hira) in RomajiTable)
            {
                if (i + romaji.Length <= lower.Length
                    && string.CompareOrdinal(lower, i, romaji, 0, romaji.Length) == 0)
                {
                    sb.Append(hira);
                    i += romaji.Length;
                    matched = true;
                    break;
                }
            }

            if (matched)
                continue;

            // Standalone 'n' before consonant or end of string -> ん
            if (c == 'n')
            {
                if (i + 1 >= lower.Length || !IsVowel(lower[i + 1]) && lower[i + 1] != 'y')
                {
                    sb.Append('ん');
                    i++;
                    continue;
                }
            }

            sb.Append(input[i]);
            i++;
        }

        return sb.ToString();
    }

    private static bool IsVowel(char c) => c is 'a' or 'i' or 'u' or 'e' or 'o';
}
