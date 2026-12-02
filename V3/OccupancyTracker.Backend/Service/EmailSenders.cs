using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using OccupancyTracker.IService;
using OccupancyTracker.Models;
using SendGrid;
using SendGrid.Helpers.Mail;

namespace OccupancyTracker.Service;

public sealed class SendGridEmailSender(string apiKey) : IEmailSender
{
    private readonly SendGridClient client = new(apiKey);

    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var mail = MailHelper.CreateSingleEmail(new EmailAddress(message.FromEmailAddress, message.FromName),
            new EmailAddress(message.ToEmailAddress, message.ToName), message.Subject, message.PlainTextContent, message.HtmlContent);
        var response = await client.SendEmailAsync(mail, cancellationToken);
        return new(response.IsSuccessStatusCode, response.IsSuccessStatusCode ? "Email sent" : $"SendGrid: {response.StatusCode}");
    }
}

public sealed class MailGunEmailSender(HttpClient client, string apiKey, string domain, string host) : IEmailSender
{
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{host}/v3/{Uri.EscapeDataString(domain)}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"api:{apiKey}")));
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["from"] = new MailAddress(message.FromEmailAddress, message.FromName).ToString(),
            ["to"] = new MailAddress(message.ToEmailAddress, message.ToName).ToString(),
            ["subject"] = message.Subject,
            ["text"] = message.PlainTextContent ?? "",
            ["html"] = message.HtmlContent ?? ""
        });
        using var response = await client.SendAsync(request, cancellationToken);
        return new(response.IsSuccessStatusCode, response.IsSuccessStatusCode ? "Email sent" : $"MailGun: {response.StatusCode}");
    }
}

public sealed class SmtpEmailSender(string host, int port, bool enableSsl, string? username, string? password) : IEmailSender
{
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        using var mail = new MailMessage
        {
            From = new MailAddress(message.FromEmailAddress, message.FromName),
            Subject = (message.Subject ?? "").Replace('\r', ' ').Replace('\n', ' ')
        };
        mail.To.Add(new MailAddress(message.ToEmailAddress, message.ToName));
        if (!string.IsNullOrEmpty(message.PlainTextContent))
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.PlainTextContent, Encoding.UTF8, "text/plain"));
        if (!string.IsNullOrEmpty(message.HtmlContent))
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlContent, Encoding.UTF8, "text/html"));
        using var client = new SmtpClient(host, port) { EnableSsl = enableSsl };
        if (!string.IsNullOrWhiteSpace(username))
            client.Credentials = new NetworkCredential(username, password);
        await client.SendMailAsync(mail, cancellationToken);
        return new(true, "Email sent");
    }
}
