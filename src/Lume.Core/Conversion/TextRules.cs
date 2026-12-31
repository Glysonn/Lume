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

    private static readonly HashSet<string> Pronouns = new(StringComparer.OrdinalIgnoreCase) { "se", "me", "te", "lhe", "lhes", "nos", "vos", "lo", "la", "los", "las" };
    private static readonly HashSet<string> ShortPronouns = new(StringComparer.OrdinalIgnoreCase) { "o", "a", "os", "as", "no", "na" };
    private static readonly HashSet<string> CompoundStarts = new(StringComparer.OrdinalIgnoreCase) { "meia", "salva", "porta", "guarda", "tira", "quebra", "passa", "bate" };

    /// <summary>Jeito de palavra composta ou de verbo com pronome ("arco-íris", "calou-se", "abraçando-a"): o hífen fica.</summary>
    public static bool IsCompound(string left, string right, HashSet<string> vocabulary)
    {
        if (Prefixes.Contains(left) || CompoundStarts.Contains(left)) return true;
        if (Pronouns.Contains(right)) return left.Length > 2 || "áéêíóô".Contains(char.ToLowerInvariant(left[^1]));
        if (ShortPronouns.Contains(right)) return VerbEndRegex().IsMatch(left);
        return Enclitics.Contains(right) && vocabulary.Contains(left);
    }

    [GeneratedRegex(@"(?:ndo|ou|eu|iu|am|em|va|ia|[áéêíóô])$", RegexOptions.IgnoreCase)]
    private static partial Regex VerbEndRegex();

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

    public static IEnumerable<(string Before, string After)> ReadingErrors(string plain, IReadOnlyDictionary<string, int> counts)
    {
        foreach (Match m in Regex.Matches(plain, @"[\p{L}\d]+"))
        {
            var w = m.Value;
            // "rn" lido no lugar de "m": só quando a forma é única no livro ("tornar" e "retornar" são palavras de verdade)
            if (w.Contains("rn") && !w.Contains("torn", StringComparison.OrdinalIgnoreCase) && counts.GetValueOrDefault(w.ToLowerInvariant()) <= 1
                && counts.ContainsKey(w.Replace("rn", "m").ToLowerInvariant()))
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

    /// <summary>Travessão seguido de verbo de fala, sinal de que o parágrafo é uma fala.</summary>
    [GeneratedRegex(@" — (?:disse|perguntou|respondeu|replicou|sugeriu|explicou|continuou|resmungou|exclamou|gritou|ordenou|insistiu|afirmou|observou|acrescentou|concordou|argumentou|corrigiu|suspirou|vociferou|zombou|murmurou|sussurrou|retrucou)\b")]
    public static partial Regex DialogueTagRegex();
}
