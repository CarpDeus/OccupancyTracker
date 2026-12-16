using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using OccupancyTracker.IService;
using OccupancyTracker.Models;
using OccupancyTracker.Repository;
using OccupancyTracker.Service;

namespace OccupancyTracker.Tests.Services;

public sealed class OccupancyEmailProcessorTests
{
    [Test]
    public async Task ProcessEmailsAsync_QueuedMessages_ProcessesInOrderAndRecordsOutcomes()
    {
        // Arrange
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<OccupancyContext>().UseSqlite(connection).Options;
        var factory = new Mock<IDbContextFactory<OccupancyContext>>();
        factory.Setup(x => x.CreateDbContext()).Returns(() => new OccupancyContext(options));
        await using (var context = new OccupancyContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.EmailProcessorPointers.Add(new EmailProcessorPointers { EmailProcessorPointersId = 1 });
            context.EmailProcessorQueue.AddRange(
                new EmailProcessorQueue { EmailProcessorQueueId = 2, EmailProcessorData = JsonSerializer.Serialize(new SendGridData { Subject = "second" }) },
                new EmailProcessorQueue { EmailProcessorQueueId = 1, EmailProcessorData = JsonSerializer.Serialize(new SendGridData { Subject = "first" }) });
            await context.SaveChangesAsync();
        }
        var delivered = new List<string>();
        var sender = new Mock<IEmailSender>();
        sender.Setup(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailMessage message, CancellationToken _) =>
            {
                delivered.Add(message.Subject);
                return message.Subject == "first" ? new EmailSendResult(true, "Email sent") : new EmailSendResult(false, "Rejected");
            });
        var processor = new OccupancyEmailProcessor(new RepositorySessionFactory(factory.Object), sender.Object, NullLogger<OccupancyEmailProcessor>.Instance);

        // Act
        await processor.ProcessEmailsAsync(1, CancellationToken.None);

        // Assert
        await using var verify = new OccupancyContext(options);
        var pointer = await verify.EmailProcessorPointers.SingleAsync();
        var history = await verify.EmailProcessorHistory.OrderBy(x => x.EmailProcessorQueueId).ToListAsync();
        (delivered, pointer.EmailProcessorQueueId, history.Select(x => (x.EmailProcessorQueueId, x.CurrentStatus, x.OtherInformation)))
            .Should().BeEquivalentTo((new[] { "first", "second" }, 2L,
                new[] { (1L, (short)0, "Email sent"), (2L, (short)-1, "Rejected") }), options => options.WithStrictOrdering());
        sender.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task ProcessEmailsAsync_TransportFailure_DoesNotAdvanceQueue()
    {
        // Arrange
        const string expectedMessage = "Connection failed";
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<OccupancyContext>().UseSqlite(connection).Options;
        var factory = new Mock<IDbContextFactory<OccupancyContext>>();
        factory.Setup(x => x.CreateDbContext()).Returns(() => new OccupancyContext(options));
        await using (var context = new OccupancyContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.EmailProcessorPointers.Add(new EmailProcessorPointers { EmailProcessorPointersId = 1 });
            context.EmailProcessorQueue.Add(new EmailProcessorQueue
            {
                EmailProcessorQueueId = 1, EmailProcessorData = JsonSerializer.Serialize(new SendGridData { Subject = "first" })
            });
            await context.SaveChangesAsync();
        }
        var sender = new Mock<IEmailSender>();
        sender.Setup(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException(expectedMessage));
        var processor = new OccupancyEmailProcessor(new RepositorySessionFactory(factory.Object), sender.Object, NullLogger<OccupancyEmailProcessor>.Instance);

        // Act
        Func<Task> process = () => processor.ProcessEmailsAsync(1, CancellationToken.None);

        // Assert
        await process.Should().ThrowAsync<HttpRequestException>().WithMessage(expectedMessage);
        await using var verify = new OccupancyContext(options);
        ((await verify.EmailProcessorPointers.SingleAsync()).EmailProcessorQueueId, await verify.EmailProcessorHistory.CountAsync())
            .Should().Be((0L, 0));
        sender.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
