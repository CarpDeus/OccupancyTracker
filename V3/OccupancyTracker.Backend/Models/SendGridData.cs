using SendGrid.Helpers.Mail;
namespace OccupancyTracker.Models
{
    public class SendGridData : EmailMessage
    {
        public SendGridMessage GenerateSingleMessage()
        {
            return MailHelper.CreateSingleEmail(new EmailAddress(FromEmailAddress), new EmailAddress(ToEmailAddress), Subject, PlainTextContent, HtmlContent);
        }
    }
}
