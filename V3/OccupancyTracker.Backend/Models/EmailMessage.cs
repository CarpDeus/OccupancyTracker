namespace OccupancyTracker.Models;

public class EmailMessage
{
    public string FromEmailAddress { get; set; } = "";
    public string? FromName { get; set; }
    public string Subject { get; set; } = "";
    public string ToEmailAddress { get; set; } = "";
    public string? ToName { get; set; }
    public string? PlainTextContent { get; set; }
    public string? HtmlContent { get; set; }
}
