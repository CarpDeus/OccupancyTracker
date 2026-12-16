using System.Net;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NUnit.Framework;
using OccupancyTracker.IService;
using OccupancyTracker.Models;
using OccupancyTracker.Service;

namespace OccupancyTracker.Tests.Services;

public sealed class EmailSenderTests
{
    [Test]
    [TestCase("sendgrid", typeof(SendGridEmailSender))]
    [TestCase("mailgun", typeof(MailGunEmailSender))]
    [TestCase("smtp", typeof(SmtpEmailSender))]
    public void AddOccupancyEmail_SelectedProvider_ResolvesMatchingSender(string selected, Type expected)
    {
        // Arrange
        var configForTest = new Dictionary<string, string?>
        {
            ["Email:Provider"] = selected,
            ["SendGridKey"] = "test-key",
            ["Email:MailGun:Domain"] = "mail.example.com",
            ["Email:MailGun:ApiKey"] = "test-key",
            ["Email:Smtp:Host"] = "smtp.example.com"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyEmail().BuildServiceProvider();

        // Act
        var sender = services.GetRequiredService<IEmailSender>();

        // Assert
        sender.Should().BeOfType(expected);
    }

    [Test]
    public void AddOccupancyEmail_NoProvider_UsesLegacySendGridKey()
    {
        // Arrange
        var configForTest = new Dictionary<string, string?> { ["SendGridKey"] = "test-key" };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyEmail().BuildServiceProvider();

        // Act
        var sender = services.GetRequiredService<IEmailSender>();

        // Assert
        sender.Should().BeOfType<SendGridEmailSender>();
    }

    [Test]
    [TestCase("Email:Provider", "invalid", "Email:Provider must be SendGrid, MailGun, or SMTP.")]
    [TestCase("Email:MailGun:Domain", "https://invalid/path", "Email:MailGun:Domain must be a DNS hostname.")]
    [TestCase("Email:MailGun:Region", "invalid", "Email:MailGun:Region must be US or EU.")]
    [TestCase("Email:Smtp:Port", "65536", "Email:Smtp:Port must be between 1 and 65535.")]
    [TestCase("Email:Smtp:EnableSsl", "invalid", "Email:Smtp:EnableSsl must be true or false.")]
    [TestCase("Email:Smtp:Username", "user", "Email:Smtp:Username and Email:Smtp:Password must both be configured.")]
    public void AddOccupancyEmail_InvalidConfiguration_Throws(string key, string value, string expected)
    {
        // Arrange
        var configForTest = new Dictionary<string, string?>
        {
            ["Email:Provider"] = key.StartsWith("Email:MailGun") ? "MailGun" : "SMTP",
            ["Email:MailGun:Domain"] = "mail.example.com",
            ["Email:MailGun:ApiKey"] = "test-key",
            ["Email:Smtp:Host"] = "smtp.example.com",
            [key] = value
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyEmail().BuildServiceProvider();

        // Act
        Action resolve = () => services.GetRequiredService<IEmailSender>();

        // Assert
        resolve.Should().Throw<InvalidOperationException>().WithMessage(expected);
    }

    [Test]
    [TestCase("SendGrid", "SendGridKey")]
    [TestCase("MailGun", "Email:MailGun:Domain")]
    [TestCase("SMTP", "Email:Smtp:Host")]
    public void AddOccupancyEmail_MissingRequiredSettings_Throws(string provider, string missingKey)
    {
        // Arrange
        var configForTest = new Dictionary<string, string?> { ["Email:Provider"] = provider };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyEmail().BuildServiceProvider();
        var expected = $"{missingKey} must be configured for the selected email provider.";

        // Act
        Action resolve = () => services.GetRequiredService<IEmailSender>();

        // Assert
        resolve.Should().Throw<InvalidOperationException>().WithMessage(expected);
    }

    [Test]
    public async Task SendAsync_MailGunMessage_PostsAuthenticatedMessageToSelectedRegion()
    {
        // Arrange
        const string expectedUri = "https://api.eu.mailgun.net/v3/mail.example.com/messages";
        const string expectedAuth = "Basic YXBpOnRlc3Qta2V5";
        const string expectedFrom = "\"Sender\" <from@example.com>";
        const string expectedTo = "\"Recipient\" <to@example.com>";
        var handler = new CapturingHandler(HttpStatusCode.Accepted);
        using var http = new HttpClient(handler);
        var sender = new MailGunEmailSender(http, "test-key", "mail.example.com", "api.eu.mailgun.net");
        var message = new EmailMessage
        {
            FromEmailAddress = "from@example.com", FromName = "Sender", ToEmailAddress = "to@example.com",
            ToName = "Recipient", Subject = "Subject & more", PlainTextContent = "Plain text", HtmlContent = "<p>HTML</p>"
        };

        // Act
        var result = await sender.SendAsync(message, CancellationToken.None);

        // Assert
        var fields = QueryHelpers.ParseQuery(handler.Body);
        (result.Success, handler.Method, handler.Uri, handler.Authorization, fields["from"].ToString(),
            fields["to"].ToString(), fields["subject"].ToString(), fields["text"].ToString(), fields["html"].ToString())
            .Should().Be((true, HttpMethod.Post, expectedUri, expectedAuth, expectedFrom, expectedTo, "Subject & more", "Plain text", "<p>HTML</p>"));
    }

    [Test]
    public async Task SendAsync_MailGunRejectedMessage_ReturnsFailureWithoutResponseBody()
    {
        // Arrange
        const string expected = "MailGun: Unauthorized";
        var handler = new CapturingHandler(HttpStatusCode.Unauthorized);
        using var http = new HttpClient(handler);
        var sender = new MailGunEmailSender(http, "test-key", "mail.example.com", "api.mailgun.net");
        var message = new EmailMessage
        {
            FromEmailAddress = "from@example.com", FromName = "Sender", ToEmailAddress = "to@example.com",
            ToName = "", Subject = "Subject", PlainTextContent = "Text", HtmlContent = "<p>Text</p>"
        };

        // Act
        var result = await sender.SendAsync(message, CancellationToken.None);

        // Assert
        result.Should().Be(new EmailSendResult(false, expected));
    }

    [Test]
    [TestCase("US", "https://api.mailgun.net/v3/mail.example.com/messages")]
    [TestCase("EU", "https://api.eu.mailgun.net/v3/mail.example.com/messages")]
    public async Task SendAsync_ConfiguredMailGunRegion_UsesMatchingEndpoint(string region, string expectedUri)
    {
        // Arrange
        var configForTest = new Dictionary<string, string?>
        {
            ["Email:Provider"] = "MailGun", ["Email:MailGun:Domain"] = "mail.example.com",
            ["Email:MailGun:ApiKey"] = "test-key", ["Email:MailGun:Region"] = region
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        var handler = new CapturingHandler(HttpStatusCode.Accepted);
        using var http = new HttpClient(handler);
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(http);
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyEmail()
            .AddSingleton(httpFactory.Object).BuildServiceProvider();
        var message = new EmailMessage
        {
            FromEmailAddress = "from@example.com", ToEmailAddress = "to@example.com",
            Subject = "Subject", PlainTextContent = "Text"
        };

        // Act
        await services.GetRequiredService<IEmailSender>().SendAsync(message, CancellationToken.None);

        // Assert
        handler.Uri.Should().Be(expectedUri);
        httpFactory.Verify(x => x.CreateClient(It.IsAny<string>()), Times.Once);
    }

    [Test]
    public async Task SendAsync_SmtpMessage_SendsBothContentTypesAndEnvelope()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var received = new StringBuilder();
        var server = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            await using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 localhost ESMTP");
            while (await reader.ReadLineAsync(timeout.Token) is { } line)
            {
                received.AppendLine(line);
                if (line.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase))
                    await writer.WriteLineAsync("250 localhost");
                else if (line.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("354 Start mail input");
                    while (await reader.ReadLineAsync(timeout.Token) is { } data && data != ".")
                        received.AppendLine(data);
                    await writer.WriteLineAsync("250 accepted");
                }
                else if (line.Equals("QUIT", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("221 bye");
                    break;
                }
                else
                    await writer.WriteLineAsync("250 OK");
            }
        });
        var configForTest = new Dictionary<string, string?>
        {
            ["Email:Provider"] = "SMTP", ["Email:Smtp:Host"] = "127.0.0.1",
            ["Email:Smtp:Port"] = port.ToString(), ["Email:Smtp:EnableSsl"] = "false"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyEmail().BuildServiceProvider();
        var sender = services.GetRequiredService<IEmailSender>();
        var message = new EmailMessage
        {
            FromEmailAddress = "from@example.com", FromName = "Sender", ToEmailAddress = "to@example.com",
            ToName = "Recipient", Subject = "Subject", PlainTextContent = "Plain text", HtmlContent = "<p>HTML</p>"
        };
        var encodedText = Convert.ToBase64String(Encoding.UTF8.GetBytes(message.PlainTextContent));
        var encodedHtml = Convert.ToBase64String(Encoding.UTF8.GetBytes(message.HtmlContent));

        // Act
        var result = await sender.SendAsync(message, timeout.Token);
        await server;

        // Assert
        (result.Success, received.ToString()).Should().Match<(bool, string)>(x =>
            x.Item1 && x.Item2.Contains("MAIL FROM:<from@example.com>") && x.Item2.Contains("RCPT TO:<to@example.com>") &&
            x.Item2.Contains("text/plain") && x.Item2.Contains("text/html") && x.Item2.Contains(encodedText) && x.Item2.Contains(encodedHtml));
    }

    private sealed class CapturingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? Uri { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri?.AbsoluteUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent("private provider response") };
        }
    }
}
