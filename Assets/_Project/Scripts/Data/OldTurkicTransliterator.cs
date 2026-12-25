using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace IssizOrman.Data
{
    /// <summary>
    /// Authentic classical Orhun (Old Turkic / Göktürk, Kül Tigin &amp; Bilge Kağan 38-damga standard, U+10C00..U+10C48)
    /// transliterator and Right-to-Left (RTL) visual formatter for Unity TextMeshPro.
    ///
    /// Implements:
    /// - Strictly the 38 authentic classical Orhun damgas (4 vowels, 10 back/front harmonic pairs, 5 neutral consonants,
    ///   4 vowel-carrying syllable damgas, and 5 consonant-cluster ligatures; zero Yenisei variants).
    /// - Syllable-level Turkish vowel harmony (handles harmonic shifts in compound &amp; loan words).
    /// - Historical Orhun vowel omission rules (a/e, ı/i, o/u, ö/ü) and compact traditional ':' word separation.
    /// - Surrogate-pair-safe logical order + line-aware Visual-RTL formatting (top-to-bottom, right-to-left)
    ///   plus Valheim-style RTL-Orhun -&gt; LTR TR/EN wave decoding with zero broken TMP rich-text tags.
    /// </summary>
    public static class OldTurkicTransliterator
    {
        private static readonly CultureInfo TrCulture = new CultureInfo("tr-TR");

        private enum VowelClass
        {
            None = 0,
            AE,
            II,
            OU,
            OEU
        }

        // =====================================================================
        // 38 Authentic Classical Orhun Damgas (UTF-16 surrogate pairs)
        // Verified against Unicode Old Turkic block (U+10C00..U+10C48)
        // =====================================================================

        // 4 Vowels
        private const string V_AE  = "\U00010C00"; // 𐰀 ORKHON A  (a / e)
        private const string V_II  = "\U00010C03"; // 𐰃 ORKHON I  (ı / i)
        private const string V_OU  = "\U00010C06"; // 𐰆 ORKHON O  (o / u)
        private const string V_OEU = "\U00010C07"; // 𐰇 ORKHON OE (ö / ü)

        // 10 Back/Front Harmonic Consonant Pairs (20 damgas)
        private const string C_B1  = "\U00010C09"; // 𐰉 ORKHON AB  (b¹ back)
        private const string C_B2  = "\U00010C0B"; // 𐰋 ORKHON AEB (b² front)
        private const string C_G1  = "\U00010C0D"; // 𐰍 ORKHON AG  (g¹/ğ¹ back)
        private const string C_G2  = "\U00010C0F"; // 𐰏 ORKHON AEG (g²/ğ² front)
        private const string C_D1  = "\U00010C11"; // 𐰑 ORKHON AD  (d¹ back)
        private const string C_D2  = "\U00010C13"; // 𐰓 ORKHON AED (d² front)
        private const string C_Y1  = "\U00010C16"; // 𐰖 ORKHON AY  (y¹ back)
        private const string C_Y2  = "\U00010C18"; // 𐰘 ORKHON AEY (y² front)
        private const string C_K1  = "\U00010C34"; // 𐰴 ORKHON AQ  (k¹/q back)
        private const string C_K2  = "\U00010C1A"; // 𐰚 ORKHON AEK (k² front)
        private const string C_L1  = "\U00010C1E"; // 𐰞 ORKHON AL  (l¹ back)
        private const string C_L2  = "\U00010C20"; // 𐰠 ORKHON AEL (l² front)
        private const string C_N1  = "\U00010C23"; // 𐰣 ORKHON AN  (n¹ back)
        private const string C_N2  = "\U00010C24"; // 𐰤 ORKHON AEN (n² front)
        private const string C_R1  = "\U00010C3A"; // 𐰺 ORKHON AR  (r¹ back)
        private const string C_R2  = "\U00010C3C"; // 𐰼 ORKHON AER (r² front)
        private const string C_S1  = "\U00010C3D"; // 𐰽 ORKHON AS  (s¹ back)
        private const string C_S2  = "\U00010C3E"; // 𐰾 ORKHON AES (s² front)
        private const string C_T1  = "\U00010C43"; // 𐱃 ORKHON AT  (t¹ back)
        private const string C_T2  = "\U00010C45"; // 𐱅 ORKHON AET (t² front)

        // 5 Neutral Consonants
        private const string C_Z   = "\U00010C14"; // 𐰔 ORKHON EZ  (z)
        private const string C_M   = "\U00010C22"; // 𐰢 ORKHON EM  (m)
        private const string C_P   = "\U00010C2F"; // 𐰯 ORKHON EP  (p)
        private const string C_CH  = "\U00010C32"; // 𐰲 ORKHON EC  (ç)
        private const string C_SH  = "\U00010C41"; // 𐱁 ORKHON ESH (ş)

        // 4 Special Vowel-Carrying Syllable Damgas
        private const string S_OQ  = "\U00010C38"; // 𐰸 ORKHON OQ  (ok / uk / ko / ku)
        private const string S_OEK = "\U00010C1C"; // 𐰜 ORKHON OEK (ök / ük / kö / kü)
        private const string S_IQ  = "\U00010C36"; // 𐰶 ORKHON IQ  (ık / kı)
        private const string S_IC  = "\U00010C31"; // 𐰱 ORKHON IC  (iç / çi)

        // 5 Special Consonant-Cluster Ligatures
        private const string L_LT  = "\U00010C21"; // 𐰡 ORKHON ELT (lt / ld — back-harmonic)
        private const string L_NT  = "\U00010C26"; // 𐰦 ORKHON ENT (nt / nd)
        private const string L_NC  = "\U00010C28"; // 𐰨 ORKHON ENC (nç / nc)
        private const string L_NY  = "\U00010C2A"; // 𐰪 ORKHON ENY (ny)
        private const string L_NG  = "\U00010C2D"; // 𐰭 ORKHON ENG (ng / nğ)

        private static readonly string[] FlickerRunes =
        {
            C_T2, C_K1, C_R2, C_N1, C_S1, C_B2, C_Y1, C_M, C_SH, C_L1,
            S_OQ, S_OEK, S_IQ, S_IC, L_NG, L_NT, L_LT, C_D2, C_G2, V_OU
        };

        /// <summary>
        /// Backward-compatible alias for <see cref="ToOldTurkicLogical"/>.
        /// Returns logical reading order (first word -&gt; last word, first rune -&gt; last rune) separated by ':'.
        /// </summary>
        public static string ToOldTurkic(string input)
        {
            return ToOldTurkicLogical(input);
        }

        /// <summary>
        /// Transliterates Turkish / Latin text into authentic Orhun / Göktürk script in logical reading order
        /// (first letter -&gt; last letter, first word -&gt; last word), separated by the traditional Orhun colon ':'.
        /// </summary>
        public static string ToOldTurkicLogical(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length * 2);
            string[] lines = input.Replace("\r\n", "\n").Split('\n');

            for (int l = 0; l < lines.Length; l++)
            {
                if (l > 0)
                    sb.Append('\n');

                List<string> rawWords = ExtractSourceWords(lines[l]);
                bool firstWordInLine = true;
                for (int w = 0; w < rawWords.Count; w++)
                {
                    string runicWord = TransliterateWord(rawWords[w]);
                    if (string.IsNullOrEmpty(runicWord))
                        continue;

                    if (!firstWordInLine)
                        sb.Append(':');

                    sb.Append(runicWord);
                    firstWordInLine = false;
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Transliterates Turkish / Latin text into authentic Right-to-Left (RTL) visual display order for TextMeshPro
        /// (with <c>isRightToLeftText = false</c>): every line reads right-to-left (first word on the right, last word
        /// on the left; each word's runes right-to-left) and wrapped lines flow top-to-bottom.
        /// </summary>
        /// <param name="input">Source Turkish / Latin text.</param>
        /// <param name="maxGlyphsPerLine">
        /// Optional soft wrap limit in Unicode codepoints per visual line (&lt;= 0 disables auto-wrapping, preserving only explicit '\n').
        /// </param>
        public static string ToOldTurkicVisualRtl(string input, int maxGlyphsPerLine = 0)
        {
            string logical = ToOldTurkicLogical(input);
            return FormatLogicalToVisualRtl(logical, maxGlyphsPerLine);
        }

        /// <summary>
        /// Converts a logical-order Old Turkic string (auto-transliterated or author <c>gokturkOverride</c>)
        /// into line-aware Visual-RTL display order for TextMeshPro without touching <c>isRightToLeftText</c>.
        /// </summary>
        public static string FormatLogicalToVisualRtl(string logicalRunic, int maxGlyphsPerLine = 0)
        {
            if (string.IsNullOrWhiteSpace(logicalRunic))
                return string.Empty;

            string[] paragraphs = logicalRunic.Replace("\r\n", "\n").Split('\n');
            var outputLines = new List<string>(paragraphs.Length * 2);

            for (int p = 0; p < paragraphs.Length; p++)
            {
                List<string> logicalWords = SplitLogicalRunicWords(paragraphs[p]);
                if (logicalWords.Count == 0)
                {
                    if (p > 0)
                        outputLines.Add(string.Empty);
                    continue;
                }

                if (maxGlyphsPerLine <= 0)
                {
                    outputLines.Add(BuildVisualRtlLine(logicalWords, 0, logicalWords.Count));
                    continue;
                }

                // Group words into visual lines in logical reading order (Line 1 = earliest words, Line 2 = next words...)
                // so the top line starts at the top-right and flows left, continuing right-to-left on subsequent lines.
                int startIdx = 0;
                int currentGlyphCount = 0;

                for (int i = 0; i < logicalWords.Count; i++)
                {
                    int wordGlyphs = CountCodepoints(logicalWords[i]);
                    int addedCost = (i > startIdx ? 1 : 0) + wordGlyphs; // +1 for ':' separator

                    if (i > startIdx && currentGlyphCount + addedCost > maxGlyphsPerLine)
                    {
                        outputLines.Add(BuildVisualRtlLine(logicalWords, startIdx, i));
                        startIdx = i;
                        currentGlyphCount = wordGlyphs;
                    }
                    else
                    {
                        currentGlyphCount += addedCost;
                    }
                }

                if (startIdx < logicalWords.Count)
                {
                    outputLines.Add(BuildVisualRtlLine(logicalWords, startIdx, logicalWords.Count));
                }
            }

            return string.Join("\n", outputLines);
        }

        /// <summary>
        /// Extracts individual runic words from a logical Old Turkic string and returns each word's glyphs
        /// in Visual-RTL order (right-to-left per word) for word-by-word Valheim wave decoding.
        /// </summary>
        public static List<List<string>> ExtractVisualRtlRuneWords(string logicalRunic)
        {
            var result = new List<List<string>>();
            if (string.IsNullOrWhiteSpace(logicalRunic))
                return result;

            string[] lines = logicalRunic.Replace("\r\n", "\n").Split('\n');
            for (int l = 0; l < lines.Length; l++)
            {
                List<string> words = SplitLogicalRunicWords(lines[l]);
                for (int w = 0; w < words.Count; w++)
                {
                    List<string> glyphs = SplitCodepoints(words[w]);
                    if (glyphs.Count > 0)
                    {
                        glyphs.Reverse();
                        result.Add(glyphs);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Reverses a string while keeping UTF-16 surrogate pairs (e.g., U+10C00..U+10C48) intact.
        /// </summary>
        public static string ReverseCodepoints(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            List<string> cps = SplitCodepoints(text);
            cps.Reverse();
            return string.Concat(cps);
        }

        /// <summary>
        /// Splits a string containing UTF-16 surrogate pairs (e.g., U+10C00 Old Turkic)
        /// into intact Unicode scalar elements so characters are never corrupted mid-transition.
        /// </summary>
        public static List<string> SplitCodepoints(string text)
        {
            var elements = new List<string>();
            if (string.IsNullOrEmpty(text))
                return elements;

            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    elements.Add(text.Substring(i, 2));
                    i++;
                }
                else
                {
                    elements.Add(text[i].ToString());
                }
            }

            return elements;
        }

        /// <summary>
        /// Builds a rich-text frame for Valheim/Tunic-style RTL-Orhun -&gt; LTR TR/EN decoding:
        /// - progress01 &lt;= 0.001: 100% authentic Visual-RTL Orhun inscription (Stage 1)
        /// - 0.001 &lt; progress01 &lt; 0.999: word-by-word wave dissolving Visual-RTL Orhun words &amp; ':' into crisp LTR target words
        ///   with a warm golden spark front and zero broken &lt;color&gt; tags or reversed Latin text (Stage 2)
        /// - progress01 &gt;= 0.999: 100% crisp localized target text (Stage 3)
        /// </summary>
        public static string BuildWaveDecodedRichText(
            string visualRtlStage1,
            List<List<string>> rtlRuneWords,
            string targetText,
            float progress01,
            float timeSeconds,
            string decodedHex = "#EFE6D0",
            string runeHex = "#68BFC4",
            string sparkHex = "#DFAA5B")
        {
            if (string.IsNullOrEmpty(targetText))
                return string.Empty;

            if (progress01 >= 0.999f)
                return targetText;

            if (progress01 <= 0.001f && !string.IsNullOrEmpty(visualRtlStage1))
                return $"<color={runeHex}>{visualRtlStage1}</color>";

            List<WaveToken> tokens = TokenizeTargetText(targetText);
            if (tokens.Count == 0)
                return targetText;

            // Compute total non-whitespace glyph slots across all target words
            int totalSlots = 0;
            int totalWords = 0;
            for (int i = 0; i < tokens.Count; i++)
            {
                if (!tokens[i].IsSeparator)
                {
                    tokens[i].SlotStart = totalSlots;
                    tokens[i].WordIndex = totalWords++;
                    totalSlots += tokens[i].Glyphs.Count;
                }
            }

            if (totalSlots == 0)
                return targetText;

            int runeWordCount = rtlRuneWords != null ? rtlRuneWords.Count : 0;
            float wavePos = progress01 * (totalSlots + 3.2f);
            int waveSeed = Mathf.FloorToInt(timeSeconds * 20f);

            var sb = new StringBuilder(targetText.Length * 18);
            string activeColor = null;

            void SwitchColor(string hex)
            {
                if (activeColor == hex)
                    return;
                if (activeColor != null)
                    sb.Append("</color>");
                sb.Append("<color=").Append(hex).Append('>');
                activeColor = hex;
            }

            for (int t = 0; t < tokens.Count; t++)
            {
                WaveToken tok = tokens[t];
                if (tok.IsSeparator)
                {
                    if (tok.Raw == "\n")
                    {
                        sb.Append('\n');
                        continue;
                    }

                    // If both neighboring words are still ahead of the wave (pure undecoded Orhun),
                    // show Orhun ':' + space so TMP wraps cleanly at word boundaries without splitting runes.
                    bool prevUndecoded = t > 0 && !tokens[t - 1].IsSeparator && tokens[t - 1].SlotStart > wavePos + 1.4f;
                    bool nextUndecoded = t + 1 < tokens.Count && !tokens[t + 1].IsSeparator && tokens[t + 1].SlotStart > wavePos + 1.4f;
                    if (prevUndecoded && nextUndecoded)
                    {
                        SwitchColor(runeHex);
                        sb.Append(": ");
                    }
                    else
                    {
                        sb.Append(tok.Raw);
                    }
                    continue;
                }

                int wordEndSlot = tok.SlotStart + tok.Glyphs.Count - 1;

                // Case 1: Word is completely decoded behind the wave -> crisp LTR target word
                if (wordEndSlot < wavePos - 2.0f)
                {
                    SwitchColor(decodedHex);
                    sb.Append(tok.Raw);
                    continue;
                }

                // Case 2: Word is completely ahead of the wave -> intact Visual-RTL Orhun word
                if (tok.SlotStart > wavePos + 1.4f)
                {
                    SwitchColor(runeHex);
                    if (runeWordCount > 0)
                    {
                        int mappedIdx = totalWords > 1
                            ? Mathf.Clamp(Mathf.RoundToInt(((float)tok.WordIndex / (totalWords - 1)) * (runeWordCount - 1)), 0, runeWordCount - 1)
                            : 0;
                        List<string> rGlyphs = rtlRuneWords[mappedIdx];
                        for (int g = 0; g < rGlyphs.Count; g++)
                            sb.Append(rGlyphs[g]);
                    }
                    else
                    {
                        for (int g = 0; g < tok.Glyphs.Count; g++)
                            sb.Append(FlickerRunes[(tok.SlotStart + g) % FlickerRunes.Length]);
                    }
                    continue;
                }

                // Case 3: Word is currently intersecting the Valheim golden spark front
                List<string> activeRuneWord = null;
                if (runeWordCount > 0)
                {
                    int mappedIdx = totalWords > 1
                        ? Mathf.Clamp(Mathf.RoundToInt(((float)tok.WordIndex / (totalWords - 1)) * (runeWordCount - 1)), 0, runeWordCount - 1)
                        : 0;
                    activeRuneWord = rtlRuneWords[mappedIdx];
                }

                int glyphCount = tok.Glyphs.Count;
                for (int g = 0; g < glyphCount; g++)
                {
                    int slot = tok.SlotStart + g;
                    float dist = slot - wavePos;

                    if (dist < -1.8f)
                    {
                        SwitchColor(decodedHex);
                        sb.Append(tok.Glyphs[g]);
                    }
                    else if (dist <= 1.4f)
                    {
                        SwitchColor(sparkHex);
                        bool showRune = ((slot * 7 + waveSeed) & 1) == 0 && dist > -0.6f;
                        if (showRune)
                        {
                            int rIdx = Mathf.Abs(slot * 13 + waveSeed) % FlickerRunes.Length;
                            sb.Append(FlickerRunes[rIdx]);
                        }
                        else
                        {
                            sb.Append(tok.Glyphs[g]);
                        }
                    }
                    else
                    {
                        SwitchColor(runeHex);
                        if (activeRuneWord != null && activeRuneWord.Count > 0)
                        {
                            int rMap = Mathf.Clamp(Mathf.FloorToInt(((float)g / glyphCount) * activeRuneWord.Count), 0, activeRuneWord.Count - 1);
                            sb.Append(activeRuneWord[rMap]);
                        }
                        else
                        {
                            sb.Append(FlickerRunes[slot % FlickerRunes.Length]);
                        }
                    }
                }
            }

            if (activeColor != null)
                sb.Append("</color>");

            return sb.ToString();
        }

        // =====================================================================
        // Core Authentic Orhun Word Transliteration Engine
        // =====================================================================

        private static string TransliterateWord(string rawWord)
        {
            if (string.IsNullOrWhiteSpace(rawWord))
                return string.Empty;

            // Lowercase in Turkish locale (so 'İ' -> 'i' front, 'I' -> 'ı' back) and keep only alphabetic letters
            string lowered = rawWord.ToLower(TrCulture);
            var cleanSb = new StringBuilder(lowered.Length);
            for (int k = 0; k < lowered.Length; k++)
            {
                char ch = lowered[k];
                if (char.IsLetter(ch))
                    cleanSb.Append(ch);
            }

            string word = cleanSb.ToString();
            int len = word.Length;
            if (len == 0)
                return string.Empty;

            // Step 1: Syllabify using Turkish phonology so disharmonic / compound words get exact per-syllable harmony
            SyllabifyWord(word, out int[] sylOf, out bool[] sylIsFront, out VowelClass[] sylVowelClass);

            var sb = new StringBuilder(len * 2);
            int i = 0;

            while (i < len)
            {
                char c = word[i];
                char next = i + 1 < len ? word[i + 1] : '\0';
                char next2 = i + 2 < len ? word[i + 2] : '\0';
                int syl = sylOf[i];
                bool isFront = sylIsFront[syl];

                // -------------------------------------------------------------
                // 1. Classical Orhun Consonant-Cluster Ligatures
                // -------------------------------------------------------------
                if (c == 'n' && (next == 'g' || next == 'ğ'))
                {
                    sb.Append(L_NG);
                    i += 2;
                    continue;
                }
                if (c == 'n' && (next == 't' || next == 'd'))
                {
                    sb.Append(L_NT);
                    i += 2;
                    continue;
                }
                if (c == 'n' && (next == 'ç' || next == 'c'))
                {
                    sb.Append(L_NC);
                    i += 2;
                    continue;
                }
                if (c == 'n' && next == 'y')
                {
                    sb.Append(L_NY);
                    i += 2;
                    continue;
                }
                // Per Talât Tekin: lt/ld (𐰡) is used in back-harmonic contexts; front contexts use l² + d²/t²
                if (c == 'l' && (next == 't' || next == 'd') && !isFront && !sylIsFront[sylOf[i + 1]])
                {
                    sb.Append(L_LT);
                    i += 2;
                    continue;
                }

                // -------------------------------------------------------------
                // 2. Vowel-Carrying CV Syllable Damgas (ko/ku, kö/kü, kı, çi)
                //    Consumes both consonant and vowel so no redundant vowel is emitted.
                // -------------------------------------------------------------
                if ((c == 'k' || c == 'q') && (next == 'o' || next == 'u' || next == 'û'))
                {
                    sb.Append(S_OQ);
                    i += 2;
                    continue;
                }
                if ((c == 'k' || c == 'q') && (next == 'ö' || next == 'ü'))
                {
                    sb.Append(S_OEK);
                    i += 2;
                    continue;
                }
                if ((c == 'k' || c == 'q') && next == 'ı')
                {
                    sb.Append(S_IQ);
                    i += 2;
                    continue;
                }
                if (c == 'ç' && (next == 'i' || next == 'î'))
                {
                    sb.Append(S_IC);
                    i += 2;
                    continue;
                }

                // -------------------------------------------------------------
                // 3. Vowel-Carrying VC Syllable Damgas (ok/uk, ök/ük, ık, iç)
                //    Triggers only when the consonant is NOT followed by a vowel
                //    (i.e. true tautosyllabic coda: ok -> 𐰸, soğuk -> 𐰽𐰆𐰍𐰸, balık -> 𐰉𐰞𐰶, iç -> 𐰱;
                //     while o-ku -> 𐰆𐰸 and bu-ka -> 𐰉𐰆𐰴𐰀 stay syllabically faithful).
                // -------------------------------------------------------------
                bool nextIsCoda = i + 1 < len && (next2 == '\0' || !IsVowel(next2));
                if (nextIsCoda)
                {
                    if ((c == 'o' || c == 'u' || c == 'û') && (next == 'k' || next == 'q'))
                    {
                        sb.Append(S_OQ);
                        i += 2;
                        continue;
                    }
                    if ((c == 'ö' || c == 'ü') && (next == 'k' || next == 'q'))
                    {
                        sb.Append(S_OEK);
                        i += 2;
                        continue;
                    }
                    if (c == 'ı' && (next == 'k' || next == 'q'))
                    {
                        sb.Append(S_IQ);
                        i += 2;
                        continue;
                    }
                    if ((c == 'i' || c == 'î') && next == 'ç')
                    {
                        sb.Append(S_IC);
                        i += 2;
                        continue;
                    }
                }

                // -------------------------------------------------------------
                // 4. Vowels (with Authentic Orhun Omission Rules)
                // -------------------------------------------------------------
                VowelClass vClass = GetVowelClass(c);
                if (vClass != VowelClass.None)
                {
                    if (ShouldEmitVowel(word, i, syl, vClass, sylVowelClass))
                    {
                        switch (vClass)
                        {
                            case VowelClass.AE:  sb.Append(V_AE);  break;
                            case VowelClass.II:  sb.Append(V_II);  break;
                            case VowelClass.OU:  sb.Append(V_OU);  break;
                            case VowelClass.OEU: sb.Append(V_OEU); break;
                        }
                    }
                    i++;
                    continue;
                }

                // -------------------------------------------------------------
                // 5. Consonants (10 Harmonic Pairs + 5 Neutral Damgas)
                // -------------------------------------------------------------
                switch (c)
                {
                    case 'b': sb.Append(isFront ? C_B2 : C_B1); break;
                    case 'd': sb.Append(isFront ? C_D2 : C_D1); break;
                    case 'g':
                    case 'ğ': sb.Append(isFront ? C_G2 : C_G1); break;
                    case 'k':
                    case 'q':
                    case 'h': sb.Append(isFront ? C_K2 : C_K1); break;
                    case 'l': sb.Append(isFront ? C_L2 : C_L1); break;
                    case 'n': sb.Append(isFront ? C_N2 : C_N1); break;
                    case 'r': sb.Append(isFront ? C_R2 : C_R1); break;
                    case 's': sb.Append(isFront ? C_S2 : C_S1); break;
                    case 't': sb.Append(isFront ? C_T2 : C_T1); break;
                    case 'y': sb.Append(isFront ? C_Y2 : C_Y1); break;

                    // 5 Neutral Consonants (+ modern Turkish/loan phonetic approximations)
                    case 'c':
                    case 'ç': sb.Append(C_CH); break;
                    case 'm': sb.Append(C_M);  break;
                    case 'f':
                    case 'p':
                    case 'v':
                    case 'w': sb.Append(C_P);  break;
                    case 'j':
                    case 'ş': sb.Append(C_SH); break;
                    case 'z': sb.Append(C_Z);  break;
                    case 'x':
                        sb.Append(isFront ? C_K2 : C_K1);
                        sb.Append(isFront ? C_S2 : C_S1);
                        break;
                }

                i++;
            }

            return sb.ToString();
        }

        private static bool ShouldEmitVowel(
            string word,
            int index,
            int sylIndex,
            VowelClass vClass,
            VowelClass[] sylVowelClass)
        {
            int len = word.Length;

            // Single-letter word or word-final open vowel: ALWAYS written
            if (len == 1 || index == len - 1)
                return true;

            // Vowel hiatus (adjacent to another vowel): keep explicit
            if ((index > 0 && IsVowel(word[index - 1])) || (index + 1 < len && IsVowel(word[index + 1])))
                return true;

            if (vClass == VowelClass.AE)
            {
                // Initial a/e: written before a single neutral consonant (e.g. ama -> 𐰀𐰢𐰀, az -> 𐰀𐰔, eşik -> 𐰀𐱁𐰃𐰚)
                // where omission would remove vowel presence/clarity; omitted before harmonic consonants & ligatures
                // (e.g. ad -> 𐰑, at -> 𐱃, er -> 𐰼, and -> 𐰦, arkana -> 𐰺𐰴𐰣𐰀).
                if (index == 0)
                    return IsNeutralConsonantChar(word[1]);

                // Medial a/e inside consonant frames: omitted (e.g. tengri -> 𐱅𐰭𐰼𐰃, kağan -> 𐰴𐰍𐰣, baş -> 𐰉𐱁)
                return false;
            }

            // ı/i, o/u, ö/ü: always written in the first syllable
            if (sylIndex == 0)
                return true;

            // In subsequent closed medial syllables: write whenever vowel class shifts from previous syllable
            // (e.g. yazıt, demir, bilmiyorum, avucum); omit redundant repetition of the same class
            // (e.g. kılıç -> 𐰶𐰞𐰲, tigin -> 𐱅𐰃𐰏𐰤, bodun -> 𐰉𐰆𐰑𐰣, oğul -> 𐰆𐰍𐰞).
            VowelClass prevClass = sylVowelClass[sylIndex - 1];
            return vClass != prevClass;
        }

        private static void SyllabifyWord(
            string word,
            out int[] sylOf,
            out bool[] sylIsFront,
            out VowelClass[] sylVowelClass)
        {
            int len = word.Length;
            sylOf = new int[len];

            var vowelIndices = new List<int>(6);
            for (int i = 0; i < len; i++)
            {
                if (IsVowel(word[i]))
                    vowelIndices.Add(i);
            }

            int sylCount = vowelIndices.Count;
            if (sylCount == 0)
            {
                sylIsFront = new[] { false };
                sylVowelClass = new[] { VowelClass.None };
                return;
            }

            sylIsFront = new bool[sylCount];
            sylVowelClass = new VowelClass[sylCount];
            int[] sylStarts = new int[sylCount];

            sylStarts[0] = 0;
            for (int s = 0; s < sylCount; s++)
            {
                char v = word[vowelIndices[s]];
                sylIsFront[s] = IsFrontVowel(v);
                sylVowelClass[s] = GetVowelClass(v);

                if (s > 0)
                {
                    int gap = vowelIndices[s] - vowelIndices[s - 1] - 1;
                    // Standard Turkish syllabification: single intervocalic C -> onset of next syllable (V-CV);
                    // multiple intervocalic Cs -> last C is onset of next syllable (VC-CV / VCC-CV).
                    sylStarts[s] = gap >= 1 ? vowelIndices[s] - 1 : vowelIndices[s];
                }
            }

            int currentSyl = 0;
            for (int i = 0; i < len; i++)
            {
                while (currentSyl + 1 < sylCount && i >= sylStarts[currentSyl + 1])
                    currentSyl++;
                sylOf[i] = currentSyl;
            }
        }

        // =====================================================================
        // Tokenization & Visual-RTL Line Helpers
        // =====================================================================

        private static List<string> ExtractSourceWords(string line)
        {
            var words = new List<string>();
            if (string.IsNullOrEmpty(line))
                return words;

            var current = new StringBuilder();
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (char.IsLetter(c))
                {
                    current.Append(c);
                }
                else if (c == '\'' || c == '\u2019')
                {
                    // Turkish apostrophe (e.g. "Alp'e"): join suffix directly onto the root word
                    continue;
                }
                else
                {
                    if (current.Length > 0)
                    {
                        words.Add(current.ToString());
                        current.Clear();
                    }
                }
            }

            if (current.Length > 0)
                words.Add(current.ToString());

            return words;
        }

        private static List<string> SplitLogicalRunicWords(string logicalLine)
        {
            var words = new List<string>();
            if (string.IsNullOrWhiteSpace(logicalLine))
                return words;

            string[] raw = logicalLine.Split(new[] { ':', ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < raw.Length; i++)
            {
                string trimmed = raw[i].Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    words.Add(trimmed);
            }

            return words;
        }

        private static string BuildVisualRtlLine(List<string> logicalWords, int startInclusive, int endExclusive)
        {
            var sb = new StringBuilder();
            for (int i = endExclusive - 1; i >= startInclusive; i--)
            {
                if (i < endExclusive - 1)
                    sb.Append(':');
                sb.Append(ReverseCodepoints(logicalWords[i]));
            }
            return sb.ToString();
        }

        private static int CountCodepoints(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;
                count++;
            }
            return count;
        }

        private sealed class WaveToken
        {
            public string Raw;
            public bool IsSeparator;
            public List<string> Glyphs;
            public int SlotStart;
            public int WordIndex;
        }

        private static List<WaveToken> TokenizeTargetText(string text)
        {
            var tokens = new List<WaveToken>();
            string normalized = text.Replace("\r\n", "\n");

            int i = 0;
            while (i < normalized.Length)
            {
                char c = normalized[i];
                if (c == '\n')
                {
                    tokens.Add(new WaveToken { Raw = "\n", IsSeparator = true });
                    i++;
                }
                else if (c == ' ' || c == '\t')
                {
                    int start = i;
                    while (i < normalized.Length && (normalized[i] == ' ' || normalized[i] == '\t'))
                        i++;
                    tokens.Add(new WaveToken { Raw = normalized.Substring(start, i - start), IsSeparator = true });
                }
                else
                {
                    int start = i;
                    while (i < normalized.Length && normalized[i] != ' ' && normalized[i] != '\t' && normalized[i] != '\n')
                        i++;
                    string rawWord = normalized.Substring(start, i - start);
                    tokens.Add(new WaveToken
                    {
                        Raw = rawWord,
                        IsSeparator = false,
                        Glyphs = SplitCodepoints(rawWord)
                    });
                }
            }

            return tokens;
        }

        private static VowelClass GetVowelClass(char c)
        {
            switch (c)
            {
                case 'a':
                case 'e':
                case 'â':
                    return VowelClass.AE;
                case 'ı':
                case 'i':
                case 'î':
                    return VowelClass.II;
                case 'o':
                case 'u':
                case 'û':
                    return VowelClass.OU;
                case 'ö':
                case 'ü':
                    return VowelClass.OEU;
                default:
                    return VowelClass.None;
            }
        }

        private static bool IsVowel(char c)
        {
            return GetVowelClass(c) != VowelClass.None;
        }

        private static bool IsFrontVowel(char c)
        {
            return c == 'e' || c == 'i' || c == 'î' || c == 'ö' || c == 'ü';
        }

        private static bool IsNeutralConsonantChar(char c)
        {
            return c == 'ç' || c == 'c' || c == 'm' || c == 'p' || c == 'f' || c == 'v' || c == 'w' || c == 'ş' || c == 'j' || c == 'z';
        }
    }
}
