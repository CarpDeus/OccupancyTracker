using Microsoft.Extensions.DependencyInjection;
using OccupancyTracker.IService;

namespace OccupancyTracker.Service;

public static class EmailConfiguration
{
    public static IServiceCollection AddOccupancyEmail(this IServiceCollection services)
    {
        services.AddHttpClient();
        services.AddSingleton<IEmailSender>(provider =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            var fromAddress = configuration["Email:FromAddress"] ?? "websupport@secure-scalable.solutions";
            if (!System.Net.Mail.MailAddress.TryCreate(fromAddress, out var address) || address.Address != fromAddress)
                throw new InvalidOperationException("Email:FromAddress must be a single email address.");
            var selected = configuration["Email:Provider"] ?? "SendGrid";
            if (selected.Equals("SendGrid", StringComparison.OrdinalIgnoreCase))
                return new SendGridEmailSender(Require(configuration, "SendGridKey"));
            if (selected.Equals("MailGun", StringComparison.OrdinalIgnoreCase))
            {
                var domain = Require(configuration, "Email:MailGun:Domain");
                if (Uri.CheckHostName(domain) != UriHostNameType.Dns)
                    throw new InvalidOperationException("Email:MailGun:Domain must be a DNS hostname.");
                var region = configuration["Email:MailGun:Region"] ?? "US";
                var host = region.Equals("US", StringComparison.OrdinalIgnoreCase) ? "api.mailgun.net"
                    : region.Equals("EU", StringComparison.OrdinalIgnoreCase) ? "api.eu.mailgun.net"
                    : throw new InvalidOperationException("Email:MailGun:Region must be US or EU.");
                return new MailGunEmailSender(provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                    Require(configuration, "Email:MailGun:ApiKey"), domain, host);
            }
            if (selected.Equals("SMTP", StringComparison.OrdinalIgnoreCase))
            {
                var host = Require(configuration, "Email:Smtp:Host");
                var portValue = configuration["Email:Smtp:Port"] ?? "587";
                if (!int.TryParse(portValue, out var port) || port is < 1 or > 65535)
                    throw new InvalidOperationException("Email:Smtp:Port must be between 1 and 65535.");
                var tlsValue = configuration["Email:Smtp:EnableSsl"] ?? "true";
                if (!bool.TryParse(tlsValue, out var enableSsl))
                    throw new InvalidOperationException("Email:Smtp:EnableSsl must be true or false.");
                var username = configuration["Email:Smtp:Username"];
                var password = configuration["Email:Smtp:Password"];
                if (string.IsNullOrWhiteSpace(username) != string.IsNullOrWhiteSpace(password))
                    throw new InvalidOperationException("Email:Smtp:Username and Email:Smtp:Password must both be configured.");
                return new SmtpEmailSender(host, port, enableSsl, username, password);
            }
            throw new InvalidOperationException("Email:Provider must be SendGrid, MailGun, or SMTP.");
        });
        return services;
    }

    private static string Require(IConfiguration configuration, string key) =>
        !string.IsNullOrWhiteSpace(configuration[key]) ? configuration[key]!
            : throw new InvalidOperationException($"{key} must be configured for the selected email provider.");
}
