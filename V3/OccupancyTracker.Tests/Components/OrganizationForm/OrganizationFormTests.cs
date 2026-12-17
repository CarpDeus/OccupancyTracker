using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using NUnit.Framework;
using OccupancyTracker.Components.Pages.Forms;
using OccupancyTracker.Models;
using OccupancyTracker.Service;
using Radzen;

namespace OccupancyTracker.Tests.Components.OrganizationForm;

public sealed class OrganizationFormTests
{
    [Test]
    public async Task Save_ValidNewOrganization_PostsAndNavigatesToOrganization()
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        var organization = new Organization
        {
            OrganizationName = "Example",
            OrganizationAddress = new Address
            {
                AddressLine1 = "123 Main Street", City = "Seattle", State = "WA",
                PostalCode = "98101", Country = "US"
            },
            PhoneNumber = new PhoneNumber { CountryCode = "1", Number = "5550100" }
        };
        var saved = new Organization { OrganizationId = 1, OrganizationSqid = "abc" };
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(saved) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new OrganizationApiClient(http, new TokenProvider { AccessToken = "test-token" }));
        var component = context.Render<OccupancyTracker.Components.Pages.Forms.OrganizationForm>(parameters => parameters
            .Add(x => x.organization, organization)
            .Add(x => x.userInformation, new UserInformation { UserInformationSqid = "user" })
            .Add(x => x.readOnly, false));

        // Act
        await component.FindAll("button").Single(button => button.TextContent.Trim() == "Save").ClickAsync(new());

        // Assert
        handler.Protected().Verify(
            "SendAsync", Times.Once(),
            ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Post &&
                request.RequestUri!.AbsolutePath == "/api/organizations"),
            ItExpr.IsAny<CancellationToken>());
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be("http://localhost/orgs/abc");
        context.Services.GetRequiredService<NotificationService>().Messages
            .Should().ContainSingle(message => message.Summary == "Organization Created");
    }

    [Test]
    public async Task Save_ExistingOrganizationAfterEdit_UpdatesAndReturnsToReadOnly()
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        var organization = new Organization
        {
            OrganizationId = 1,
            OrganizationSqid = "abc",
            OrganizationName = "Example",
            OrganizationAddress = new Address
            {
                AddressLine1 = "123 Main Street", City = "Seattle", State = "WA",
                PostalCode = "98101", Country = "US"
            },
            PhoneNumber = new PhoneNumber { CountryCode = "1", Number = "5550100" }
        };
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(organization) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new OrganizationApiClient(http, new TokenProvider { AccessToken = "test-token" }));
        var component = context.Render<OccupancyTracker.Components.Pages.Forms.OrganizationForm>(parameters => parameters
            .Add(x => x.organization, organization)
            .Add(x => x.userInformation, new UserInformation { UserInformationSqid = "user" })
            .Add(x => x.readOnly, true)
            .Add(x => x.userCanEdit, true));

        // Act
        await component.FindAll("button").Single(button => button.TextContent.Trim() == "Edit").ClickAsync(new());
        await component.FindAll("button").Single(button => button.TextContent.Trim() == "Save").ClickAsync(new());

        // Assert
        handler.Protected().Verify(
            "SendAsync", Times.Once(),
            ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Put &&
                request.RequestUri!.AbsolutePath == "/api/organizations/abc"),
            ItExpr.IsAny<CancellationToken>());
        component.FindAll("button").Should().ContainSingle(button => button.TextContent.Trim() == "Edit");
        component.FindAll("button").Should().NotContain(button => button.TextContent.Trim() == "Cancel");
        context.Services.GetRequiredService<NotificationService>().Messages
            .Should().ContainSingle(message => message.Summary == "Organization Updated");
    }

    [Test]
    public async Task Cancel_ExistingOrganization_ReloadsAndNotifiesParent()
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        var organization = new Organization
        {
            OrganizationId = 1,
            OrganizationSqid = "abc",
            OrganizationName = "Edited name"
        };
        var reloaded = new Organization
        {
            OrganizationId = 1,
            OrganizationSqid = "abc",
            OrganizationName = "Saved name"
        };
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected().Setup<Task<HttpResponseMessage>>(
                "SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(reloaded) });
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new OrganizationApiClient(http, new TokenProvider { AccessToken = "test-token" }));
        Organization? changedOrganization = null;
        var component = context.Render<OccupancyTracker.Components.Pages.Forms.OrganizationForm>(parameters => parameters
            .Add(x => x.organization, organization)
            .Add(x => x.userInformation, new UserInformation { UserInformationSqid = "user" })
            .Add(x => x.readOnly, false)
            .Add(x => x.userCanEdit, true)
            .Add(x => x.OnOrganizationChanged,
                EventCallback.Factory.Create<Organization>(this, updated => changedOrganization = updated)));

        // Act
        await component.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").ClickAsync(new());

        // Assert
        handler.Protected().Verify(
            "SendAsync", Times.Once(),
            ItExpr.Is<HttpRequestMessage>(request => request.Method == HttpMethod.Get &&
                request.RequestUri!.AbsolutePath == "/api/organizations/abc"),
            ItExpr.IsAny<CancellationToken>());
        changedOrganization.Should().BeEquivalentTo(reloaded);
        component.Find("input[name='field0']").GetAttribute("value").Should().Be("Saved name");
        component.FindAll("button").Should().ContainSingle(button => button.TextContent.Trim() == "Edit");
    }

    [Test]
    public async Task Save_CityTooShort_DisplaysModelValidationErrorAndDoesNotPost()
    {
        // Arrange
        const string expectedError = "City is required and must be between 2 and 512 characters long.";
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        var organization = new Organization
        {
            OrganizationName = "Example",
            OrganizationAddress = new Address
            {
                AddressLine1 = "123 Main Street", City = "S", State = "WA",
                PostalCode = "98101", Country = "US"
            },
            PhoneNumber = new PhoneNumber { CountryCode = "1", Number = "5550100" }
        };
        var handler = new Mock<HttpMessageHandler>();
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new OrganizationApiClient(http, new TokenProvider { AccessToken = "test-token" }));
        var component = context.Render<OccupancyTracker.Components.Pages.Forms.OrganizationForm>(parameters => parameters
            .Add(x => x.organization, organization)
            .Add(x => x.userInformation, new UserInformation { UserInformationSqid = "user" })
            .Add(x => x.readOnly, false));

        // Act
        await component.FindAll("button").Single(button => button.TextContent.Trim() == "Save").ClickAsync(new());

        // Assert
        component.Markup.Should().Contain(expectedError);
        handler.Protected().Verify(
            "SendAsync", Times.Never(), ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>());
    }

    [Test]
    public async Task Save_MissingRequiredFields_ShowsInvalidSubmitFeedbackAndDoesNotPost()
    {
        // Arrange
        const string expectedMessage = "Please correct the highlighted organization fields before saving.";
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        var handler = new Mock<HttpMessageHandler>();
        using var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        context.Services.AddSingleton(new OrganizationApiClient(http, new TokenProvider { AccessToken = "test-token" }));
        var component = context.Render<OccupancyTracker.Components.Pages.Forms.OrganizationForm>(parameters => parameters
            .Add(x => x.organization, new Organization())
            .Add(x => x.userInformation, new UserInformation { UserInformationSqid = "user" })
            .Add(x => x.readOnly, false));

        // Act
        await component.FindAll("button").Single(button => button.TextContent.Trim() == "Save").ClickAsync(new());

        // Assert
        component.Markup.Should().Contain("Organization Name is required");
        context.Services.GetRequiredService<NotificationService>().Messages
            .Should().ContainSingle(message => message.Summary == expectedMessage);
        handler.Protected().Verify(
            "SendAsync", Times.Never(), ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>());
    }
}
