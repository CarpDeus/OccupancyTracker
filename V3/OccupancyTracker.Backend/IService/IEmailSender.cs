using OccupancyTracker.Models;

namespace OccupancyTracker.IService;

public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public sealed record EmailSendResult(bool Success, string Information);
