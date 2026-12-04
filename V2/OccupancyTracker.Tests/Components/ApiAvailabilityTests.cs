using System.Net;
using System.Net.Http.Json;
using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using OccupancyTracker.Components;
using OccupancyTracker.Service;

namespace OccupancyTracker.Tests.Components;

public sealed class ApiAvailabilityTests
{
    [Test]
    public void WaitsForApiAndUpdatesWhenAvailabilityChanges()
    {
        using var context = new BunitContext();
        using var handler = new ReadinessHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api/") };
        context.Services.AddSingleton(new ApiReadinessClient(http, NullLogger<ApiReadinessClient>.Instance));
        context.Services.AddSingleton<NavigatorService>();
        var component = context.Render<ApiAvailability>(parameters =>
            parameters.AddChildContent("<p>Application content</p>"));

        component.Markup.Should().Contain("Waiting for the API").And.NotContain("Application content");
        handler.Ready = true;
        component.WaitForAssertion(() =>
        {
            component.Markup.Should().Contain("Application content").And.NotContain("Waiting for the API");
        }, TimeSpan.FromSeconds(6));

        handler.Ready = false;
        component.WaitForAssertion(() =>
        {
            component.Markup.Should().Contain("Waiting for the API");
            component.Find("div[hidden]").TextContent.Should().Contain("Application content");
        }, TimeSpan.FromSeconds(6));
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
