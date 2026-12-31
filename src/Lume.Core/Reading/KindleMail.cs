namespace Lume.Core.Reading;

/// <summary>Monta a mensagem para o e-mail do Kindle. O Lume não envia nada: só abre o rascunho.</summary>
public static class KindleMail
{
    /// <summary>Limite de anexo do Gmail; o da Amazon por e-mail é 50 MB.</summary>
    public const long GmailLimit = 25L * 1024 * 1024;

    public static bool IsAddress(string email)
    {
        var at = email.IndexOf('@');
        return at > 0 && at == email.LastIndexOf('@') && email.IndexOf('.', at) > at + 1 && !email.EndsWith('.')
               && !email.Any(c => char.IsWhiteSpace(c) || c is ',' or ';' or '<' or '>' or '?' or '&');
    }

    public static string Gmail(string email, string title) =>
        $"https://mail.google.com/mail/?view=cm&fs=1&to={Uri.EscapeDataString(email)}&su={Uri.EscapeDataString(title)}";

    public static string MailTo(string email, string title) => $"mailto:{Uri.EscapeDataString(email).Replace("%40", "@")}?subject={Uri.EscapeDataString(title)}";
}
