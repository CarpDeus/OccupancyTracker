using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using NUnit.Framework;
using OccupancyTracker.Components.Pages;
using OccupancyTracker.Service;
using Radzen;

namespace OccupancyTracker.Tests.Components.PublicContent;

public sealed class PublicContentPageTests
{
    [Test]
    [TestCase("privacy")]
    [TestCase("terms")]
    public void Render_PublicPage_RendersRequestedMarkdown(string page)
    {
        // Arrange
        const string markdown = "# Policy heading\n\nA **bold** statement.\n\n- One\n- Two\n\n[Details](https://example.com)";
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(markdown) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("https://api.example/") };
        context.Services.AddSingleton(new PublicContentApiClient(http));

        // Act
        RenderFragment pageContent = builder =>
        {
            builder.OpenComponent(0, page == "privacy" ? typeof(Privacy) : typeof(Terms));
            builder.CloseComponent();
        };
        var rendered = context.Render(pageContent);

        // Assert
        rendered.Find("h1").TextContent.Should().Be("Policy heading");
        rendered.Find("strong").TextContent.Should().Be("bold");
        rendered.FindAll("li").Select(item => item.TextContent).Should().Equal("One", "Two");
        rendered.Find("a").GetAttribute("href").Should().Be("https://example.com");
        handler.Protected().Verify(
            "SendAsync", Times.Once(),
            ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Get &&
                request.RequestUri!.AbsolutePath == $"/api/public-content/{page}"),
            ItExpr.IsAny<CancellationToken>());
    }

    [Test]
    public void Render_UnsafeMarkdown_DoesNotRenderExecutableContent()
    {
        // Arrange
        const string markdown = "[unsafe](javascript:alert(1))\n\n<script>alert('unsafe')</script>";
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(markdown) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("https://api.example/") };
        context.Services.AddSingleton(new PublicContentApiClient(http));

        // Act
        var rendered = context.Render<Privacy>();

        // Assert
        rendered.FindAll("script, a[href^='javascript:']").Should().BeEmpty();
    }

    [Test]
    public void Render_ApiFailure_PropagatesError()
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("https://api.example/") };
        context.Services.AddSingleton(new PublicContentApiClient(http));

        // Act
        Action render = () => context.Render<Privacy>();

        // Assert
        render.Should().Throw<HttpRequestException>();
    }
}
