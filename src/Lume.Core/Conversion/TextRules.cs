using System.Text.RegularExpressions;

namespace Lume.Core.Conversion;

/// <summary>Regras de texto em português: hífens, travessões e erros comuns de leitura.</summary>
public static partial class TextRules
{
    private static readonly HashSet<string> Enclitics = new(StringComparer.OrdinalIgnoreCase)
    { "se", "me", "te", "lhe", "lhes", "nos", "vos", "o", "a", "os", "as", "lo", "la", "los", "las", "no", "na", "mo", "ma", "lha", "lho", "ia", "ei", "ás", "emos", "ão", "iam" };

    private static readonly HashSet<string> Prefixes = new(StringComparer.OrdinalIgnoreCase)
    { "arco", "guarda", "bem", "mal", "recém", "ex", "vice", "pré", "pós", "pró", "sem", "além", "aquém", "beija", "segunda", "terça", "quarta", "quinta", "sexta", "meio", "grão", "grã", "anti", "auto", "super", "inter" };

    public static HashSet<string> Vocabulary(IEnumerable<string> texts)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in texts)
            foreach (Match m in WordRegex().Matches(t))
                set.Add(m.Value);
        return set;
    }

    /// <summary>Decide o que fazer com "left-" no fim de uma linha seguido de "right".</summary>
    public static (bool KeepHyphen, bool Doubtful) JoinAtLineEnd(string left, string right, HashSet<string> vocabulary)
    {
        if (vocabulary.Contains(left + "-" + right)) return (true, false);
        if (vocabulary.Contains(left + right)) return (false, false);
        if (Prefixes.Contains(left)) return (true, true);
        if (Enclitics.Contains(right)) return (true, true);
        return (false, false);
    }

    /// <summary>Traços que o PDF troca por outros caracteres viram travessão no começo de fala.</summary>
    public static string NormalizeDashes(string line)
    {
        line = line.Replace('\u0097', '—').Replace('―', '—').Replace("\uF02D", "—");
        return LeadingDashRegex().Replace(line, "— ");
    }

    [GeneratedRegex(@"^\s*(?:--|–|‒|−|-(?=\s))\s*")]
    private static partial Regex LeadingDashRegex();

    [GeneratedRegex(@"[\p{L}]+(?:-[\p{L}]+)*")]
    public static partial Regex WordRegex();

    /// <summary>Hífen no meio de uma linha: "En-tão" ou "nú- mero".</summary>
    [GeneratedRegex(@"(?<![\p{L}-])(\p{L}+)-( ?)(\p{Ll}+)(?![\p{L}-])")]
    public static partial Regex InnerHyphenRegex();

    public static IEnumerable<(string Before, string After)> ReadingErrors(string plain, HashSet<string> vocabulary)
    {
        foreach (Match m in Regex.Matches(plain, @"[\p{L}\d]+"))
        {
            var w = m.Value;
            if (w.Contains("rn") && vocabulary.Contains(w.Replace("rn", "m")))
                yield return (w, w.Replace("rn", "m"));
            else if (Regex.IsMatch(w, @"\p{L}[01]\p{L}"))
                yield return (w, w.Replace('0', 'o').Replace('1', 'l'));
        }
        foreach (Match m in Regex.Matches(plain, @"(?<!\p{L})(de|a|o|que|e|em|um|uma|do|da) \1(?!\p{L})"))
            yield return (m.Value, m.Groups[1].Value);
        foreach (Match m in Regex.Matches(plain, @"\p{L}+ +([,;:!?])"))
            yield return (m.Value, m.Value.Replace(" ", ""));
    }

    [GeneratedRegex(@"\b(disse|disseram|perguntou|respondeu|gritou|falou|murmurou|exclamou|sussurrou|retrucou|pediu)\b", RegexOptions.IgnoreCase)]
    public static partial Regex SpeechVerbRegex();
}
