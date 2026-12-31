using System.Text;

namespace Lume.Core.Model;

public sealed record Run(string Text, bool Bold = false, bool Italic = false, string? NoteRef = null);

/// <summary>
/// Marcação mínima guardada no texto do bloco: **negrito**, *itálico*, [^1] (chamada de nota)
/// e barra invertida para escrever um asterisco, colchete ou barra de verdade.
/// </summary>
public static class InlineMarkup
{
    public static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("*", "\\*").Replace("[^", "\\[^");

    public static List<Run> Parse(string markup)
    {
        var runs = new List<Run>();
        var sb = new StringBuilder();
        bool bold = false, italic = false;

        void Flush()
        {
            if (sb.Length == 0) return;
            runs.Add(new Run(sb.ToString(), bold, italic));
            sb.Clear();
        }

        for (var i = 0; i < markup.Length; i++)
        {
            var ch = markup[i];
            if (ch == '\\' && i + 1 < markup.Length && markup[i + 1] is '\\' or '*' or '[')
            {
                sb.Append(markup[++i]);
            }
            else if (ch == '*' && i + 1 < markup.Length && markup[i + 1] == '*')
            {
                Flush(); bold = !bold; i++;
            }
            else if (ch == '*')
            {
                Flush(); italic = !italic;
            }
            else if (ch == '[' && i + 2 < markup.Length && markup[i + 1] == '^' && markup.IndexOf(']', i + 2) is var end and > 0)
            {
                Flush();
                var id = markup[(i + 2)..end];
                runs.Add(new Run(id, false, false, id));
                i = end;
            }
            else sb.Append(ch);
        }
        Flush();
        return runs;
    }

    /// <summary>Texto puro, sem formatação nem chamadas de nota.</summary>
    public static string ToPlainText(string markup) =>
        string.Concat(Parse(markup).Where(r => r.NoteRef is null).Select(r => r.Text));
}
