package com.mangecosystem.mangjp.core

object JapaneseKanaConverter {
    private val romajiTable = listOf(
        "ltsu" to "っ", "xtsu" to "っ",
        "kya" to "きゃ", "kyu" to "きゅ", "kyo" to "きょ",
        "sha" to "しゃ", "shi" to "し", "shu" to "しゅ", "sho" to "しょ",
        "cha" to "ちゃ", "chi" to "ち", "chu" to "ちゅ", "cho" to "ちょ",
        "nya" to "にゃ", "nyu" to "にゅ", "nyo" to "にょ",
        "hya" to "ひゃ", "hyu" to "ひゅ", "hyo" to "ひょ",
        "mya" to "みゃ", "myu" to "みゅ", "myo" to "みょ",
        "rya" to "りゃ", "ryu" to "りゅ", "ryo" to "りょ",
        "gya" to "ぎゃ", "gyu" to "ぎゅ", "gyo" to "ぎょ",
        "bya" to "びゃ", "byu" to "びゅ", "byo" to "びょ",
        "pya" to "ぴゃ", "pyu" to "ぴゅ", "pyo" to "ぴょ",
        "ja" to "じゃ", "ju" to "じゅ", "jo" to "じょ",
        "jya" to "じゃ", "jyu" to "じゅ", "jyo" to "じょ",
        "tsu" to "つ", "dzu" to "づ", "dji" to "ぢ",
        "fa" to "ふぁ", "fi" to "ふぃ", "fu" to "ふ", "fe" to "ふぇ", "fo" to "ふぉ",
        "ka" to "か", "ki" to "き", "ku" to "く", "ke" to "け", "ko" to "こ",
        "sa" to "さ", "si" to "し", "su" to "す", "se" to "せ", "so" to "そ",
        "ta" to "た", "ti" to "ち", "tu" to "つ", "te" to "て", "to" to "と",
        "na" to "な", "ni" to "に", "nu" to "ぬ", "ne" to "ね", "no" to "の",
        "ha" to "は", "hi" to "ひ", "hu" to "ふ", "he" to "へ", "ho" to "ほ",
        "ma" to "ま", "mi" to "み", "mu" to "む", "me" to "め", "mo" to "も",
        "ya" to "や", "yu" to "ゆ", "yo" to "よ",
        "ra" to "ら", "ri" to "り", "ru" to "る", "re" to "れ", "ro" to "ろ",
        "wa" to "わ", "wi" to "ゐ", "we" to "ゑ", "wo" to "を",
        "ga" to "が", "gi" to "ぎ", "gu" to "ぐ", "ge" to "げ", "go" to "ご",
        "za" to "ざ", "ji" to "じ", "zi" to "じ", "zu" to "ず", "ze" to "ぜ", "zo" to "ぞ",
        "da" to "だ", "di" to "ぢ", "du" to "づ", "de" to "で", "do" to "ど",
        "ba" to "ば", "bi" to "び", "bu" to "ぶ", "be" to "べ", "bo" to "ぼ",
        "pa" to "ぱ", "pi" to "ぴ", "pu" to "ぷ", "pe" to "ぺ", "po" to "ぽ",
        "nn" to "ん", "n'" to "ん",
        "a" to "あ", "i" to "い", "u" to "う", "e" to "え", "o" to "お",
        "-" to "ー"
    )

    fun toHiragana(input: String): String {
        if (input.isEmpty()) return ""
        return romajiToHiragana(katakanaToHiragana(input))
    }

    fun toKatakana(input: String): String {
        if (input.isEmpty()) return ""
        return hiraganaToKatakana(toHiragana(input))
    }

    fun hiraganaToKatakana(input: String): String = buildString(input.length) {
        for (c in input) {
            append(if (c in '\u3041'..'\u3096') (c.code + 0x60).toChar() else c)
        }
    }

    fun katakanaToHiragana(input: String): String = buildString(input.length) {
        for (c in input) {
            append(if (c in '\u30A1'..'\u30F6') (c.code - 0x60).toChar() else c)
        }
    }

    private fun romajiToHiragana(input: String): String {
        val sb = StringBuilder(input.length)
        val lower = input.lowercase()
        var i = 0
        while (i < lower.length) {
            val c = lower[i]
            if (i + 1 < lower.length && c == lower[i + 1] && c in 'a'..'z' && c !in "aeioun") {
                sb.append('っ')
                i++
                continue
            }
            var matched = false
            for ((romaji, hira) in romajiTable) {
                if (lower.startsWith(romaji, i)) {
                    sb.append(hira)
                    i += romaji.length
                    matched = true
                    break
                }
            }
            if (matched) continue
            if (c == 'n' && (i + 1 >= lower.length || (lower[i + 1] !in "aeiouy"))) {
                sb.append('ん')
                i++
                continue
            }
            sb.append(input[i])
            i++
        }
        return sb.toString()
    }
}
