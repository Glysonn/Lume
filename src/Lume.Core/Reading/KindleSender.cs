using System.Net;
using System.Net.Mail;

namespace Lume.Core.Reading;

/// <summary>Manda o livro anexado pelo Gmail. É o único momento em que o Lume usa a internet.</summary>
public static class KindleSender
{
    public static MailMessage Message(string from, string to, string title, string file)
    {
        var message = new MailMessage(from, to) { Subject = title, Body = "" };
        var name = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim();
        message.Attachments.Add(new Attachment(file, "application/epub+zip") { Name = (name.Length == 0 ? "livro" : name) + ".epub" });
        return message;
    }

    /// <param name="appPassword">Senha de app do Google, não a senha da conta.</param>
    public static async Task Send(string from, string appPassword, string to, string title, string file)
    {
        using var message = Message(from, to, title, file);
        using var client = new SmtpClient("smtp.gmail.com", 587)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(from, appPassword.Replace(" ", "")),
            Timeout = 120_000
        };
        await client.SendMailAsync(message);
    }
}
