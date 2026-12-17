using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using NUnit.Framework;
using OccupancyTracker.Components.Trackers;
using OccupancyTracker.DTO;
using OccupancyTracker.Service;
using Radzen;

namespace OccupancyTracker.Tests.Components.EntryTracker;

public sealed class EntryTrackerTests
{
    [Test]
    public async Task IncrementCounter_EnteringTwo_SendsPositiveDelta()
    {
        // Arrange
        const int expectedDelta = 2;
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var counter = new EntranceCounterDto { CurrentOccupancy = 1, MaxOccupancy = 10, OccupancyThresholdWarning = 8 };
        var handler = new Mock<HttpMessageHandler>();
        string? body = null;
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Get),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(counter) });
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Post),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, _) => body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(counter) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new TrackerApiClient(http, new TokenProvider()));
        var component = context.Render<OccupancyTracker.Components.Trackers.EntryTracker>(parameters => parameters
            .Add(x => x.entranceCounterSqid, "counter"));

        // Act
        await component.FindAll("button").First(button => button.TextContent.Trim() == "2").ClickAsync(new());

        // Assert
        using var json = JsonDocument.Parse(body!);
        json.RootElement.GetProperty("delta").GetInt32().Should().Be(expectedDelta);
        handler.Protected().Verify(
            "SendAsync", Times.Once(),
            ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Post &&
                request.RequestUri!.AbsolutePath == "/api/trackers/counter/count"),
            ItExpr.IsAny<CancellationToken>());
    }

    [Test]
    public void Render_AtMaximum_DisablesEnteringButAllowsLeaving()
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var counter = new EntranceCounterDto { CurrentOccupancy = 10, MaxOccupancy = 10, OccupancyThresholdWarning = 8 };
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(counter) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new TrackerApiClient(http, new TokenProvider()));

        // Act
        var component = context.Render<OccupancyTracker.Components.Trackers.EntryTracker>(parameters => parameters
            .Add(x => x.entranceCounterSqid, "counter"));

        // Assert
        var buttons = component.FindAll("button").Where(button => button.TextContent.Trim() == "1").ToArray();
        buttons.Select(button => button.HasAttribute("disabled")).Should().Equal(true, false);
    }
}
