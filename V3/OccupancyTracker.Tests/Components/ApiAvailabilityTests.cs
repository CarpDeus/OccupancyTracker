using System.Net;
using System.Net.Http.Json;
using Bunit;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using OccupancyTracker.Components;
using OccupancyTracker.Service;

namespace OccupancyTracker.Tests.Components;

public sealed class ApiAvailabilityTests
{
    [Test]
    public async Task WaitsForApiAndUpdatesWhenAvailabilityChanges()
    {
        const string waitingMessage = "Waiting for the API";
        const string applicationContent = "Application content";

        // Arrange
        using var context = new BunitContext();
        using var secondContext = new BunitContext();
        using var handler = new ReadinessHandler();
        var firstCounter = new InitializationCounter();
        var secondCounter = new InitializationCounter();
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(factory => factory.CreateClient("readiness"))
            .Returns(() => new HttpClient(handler) { BaseAddress = new Uri("http://api/") });
        var readiness = new ApiReadinessMonitor(
            clients.Object,
            NullLogger<ApiReadinessClient>.Instance,
            TimeSpan.FromMilliseconds(20));
        context.Services.AddSingleton(readiness);
        secondContext.Services.AddSingleton(readiness);
        context.Services.AddSingleton<NavigatorService>();
        secondContext.Services.AddSingleton<NavigatorService>();
        await readiness.StartAsync(CancellationToken.None);
        try
        {
            // Act
            var component = context.Render<ApiAvailability>(parameters =>
                parameters.AddChildContent(builder => RenderContent(builder, firstCounter, applicationContent)));
            var secondComponent = secondContext.Render<ApiAvailability>(parameters =>
                parameters.AddChildContent(builder => RenderContent(builder, secondCounter, applicationContent)));

            // Assert
            component.Markup.Should().Contain(waitingMessage)
                .And.Contain("Real-Time Building Utilization &amp; Capacity Monitoring")
                .And.NotContain(applicationContent);
            secondComponent.Markup.Should().Contain(waitingMessage).And.NotContain(applicationContent);
            handler.Ready = true;
            component.WaitForAssertion(() =>
            {
                component.Markup.Should().Contain(applicationContent).And.NotContain(waitingMessage);
                firstCounter.Initializations.Should().Be(1);
            }, TimeSpan.FromSeconds(2));
            secondComponent.WaitForAssertion(() =>
            {
                secondComponent.Markup.Should().Contain(applicationContent).And.NotContain(waitingMessage);
                secondCounter.Initializations.Should().Be(1);
            }, TimeSpan.FromSeconds(2));

            handler.Ready = false;
            component.WaitForAssertion(() =>
            {
                component.Markup.Should().Contain(waitingMessage);
                component.Find("div[hidden]").TextContent.Should().Contain(applicationContent);
            }, TimeSpan.FromSeconds(2));
            secondComponent.WaitForAssertion(() =>
            {
                secondComponent.Markup.Should().Contain(waitingMessage);
                secondComponent.Find("div[hidden]").TextContent.Should().Contain(applicationContent);
            }, TimeSpan.FromSeconds(2));

            handler.Ready = true;
            component.WaitForAssertion(() =>
            {
                component.Markup.Should().Contain(applicationContent).And.NotContain(waitingMessage);
                firstCounter.Initializations.Should().Be(2);
            }, TimeSpan.FromSeconds(2));
            secondComponent.WaitForAssertion(() =>
            {
                secondComponent.Markup.Should().Contain(applicationContent).And.NotContain(waitingMessage);
                secondCounter.Initializations.Should().Be(2);
            }, TimeSpan.FromSeconds(2));
            clients.Verify(factory => factory.CreateClient("readiness"), Times.AtLeastOnce);
        }
        finally
        {
            await readiness.StopAsync(CancellationToken.None);
        }
    }

    private static void RenderContent(RenderTreeBuilder builder, InitializationCounter counter, string content)
    {
        builder.AddMarkupContent(0, $"<p>{content}</p>");
        builder.OpenComponent<InitializationProbe>(1);
        builder.AddAttribute(2, nameof(InitializationProbe.Counter), counter);
        builder.CloseComponent();
    }

    private sealed class InitializationProbe : ComponentBase
    {
        [Parameter] public InitializationCounter Counter { get; set; } = default!;

        protected override void OnInitialized() => Counter.Initializations++;
    }

    private sealed class InitializationCounter
    {
        public int Initializations { get; set; }
    }

    private sealed class ReadinessHandler : HttpMessageHandler
    {
        public volatile bool Ready;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(Ready ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable)
            {
                Content = JsonContent.Create(new { ready = Ready })
            });
    }
}
