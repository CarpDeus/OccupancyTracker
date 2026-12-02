using OccupancyTracker.IRepository;
using OccupancyTracker.Models;
using OccupancyTracker.IService;
using System.Text.Json;

namespace OccupancyTracker.Service
{
    /// <summary>
    /// Background service for processing occupancy-related emails.
    /// </summary>
    public class OccupancyEmailProcessor : BackgroundService
    {
        private readonly IRepositorySessionFactory _contextFactory;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<OccupancyEmailProcessor> _logger;
        private PeriodicTimer _timer = new PeriodicTimer(new TimeSpan(0, 0, 30));

        /// <summary>
        /// Initializes a new instance of the <see cref="OccupancyEmailProcessor"/> class.
        /// </summary>
        /// <param name="contextFactory">The factory to create repository sessions.</param>
        /// <param name="emailSender">The configured email sender.</param>
        /// <param name="logger">The logger for delivery failures.</param>
        public OccupancyEmailProcessor(IRepositorySessionFactory contextFactory, IEmailSender emailSender, ILogger<OccupancyEmailProcessor> logger)
        {
            _contextFactory = contextFactory;
            _emailSender = emailSender;
            _logger = logger;
        }

        /// <summary>
        /// Executes the background email processing task.
        /// </summary>
        /// <param name="stoppingToken">Token to signal the task to stop.</param>
        /// <returns>A task that represents the asynchronous operation.</returns>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (await _timer.WaitForNextTickAsync(stoppingToken)
                && !stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessEmailsAsync(1, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested &&
                    ex is HttpRequestException or System.Net.Mail.SmtpException or TimeoutException or TaskCanceledException)
                {
                    _logger.LogError(ex, "Email delivery failed; the queue will be retried on the next tick.");
                }
            }
        }

        /// <summary>
        /// Processes the emails in the queue.
        /// </summary>
        /// <param name="emailProcessorPointerId">The ID of the email processor pointer.</param>
        /// <param name="stoppingToken">Token to signal the task to stop.</param>
        internal async Task ProcessEmailsAsync(int emailProcessorPointerId, CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                using var context = _contextFactory.Create();
                var emailProcessorPointer = await context.EmailProcessorPointers.FirstOrDefaultAsync(x => x.EmailProcessorPointersId == emailProcessorPointerId, stoppingToken);
                if (emailProcessorPointer == null)
                {
                    break;
                }

                var emailProcessorQueue = await context.EmailProcessorQueue.FirstOrDefaultAsync(
                    x => x.EmailProcessorQueueId > emailProcessorPointer.EmailProcessorQueueId,
                    x => x.EmailProcessorQueueId, cancellationToken: stoppingToken);
                if (emailProcessorQueue == null || string.IsNullOrEmpty(emailProcessorQueue.EmailProcessorData))
                {
                    break;
                }

                var message = JsonSerializer.Deserialize<EmailMessage>(emailProcessorQueue.EmailProcessorData)
                    ?? throw new InvalidOperationException("Queued email data is null.");
                var response = await _emailSender.SendAsync(message, stoppingToken);

                emailProcessorPointer.EmailProcessorQueueId = emailProcessorQueue.EmailProcessorQueueId;
                context.EmailProcessorPointers.Update(emailProcessorPointer);
                var emailProcessorHistory = new EmailProcessorHistory
                {
                    EmailProcessorQueueId = emailProcessorQueue.EmailProcessorQueueId,
                    EmailProcessorPointersId = emailProcessorPointerId,
                    CurrentStatus = response.Success ? (short)0 : (short)-1,
                    CreatedDate = DateTime.Now,
                    OtherInformation = response.Information
                };

                context.EmailProcessorHistory.Add(emailProcessorHistory);
                await context.SaveChangesAsync(stoppingToken);
            }
        }
    }
}
