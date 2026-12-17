using System.Security.Claims;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OccupancyTracker.Components.Pages;
using OccupancyTracker.Components.Pages.Orgs;
using OccupancyTracker.DTO;
using OccupancyTracker.Service;
using Radzen;

namespace OccupancyTracker.Tests.Components;

public sealed class RadzenMigrationTests
{
    [Test]
    public void AuthPages_RenderClaimTypesAndValues()
    {
        AssertClaims<Auth>();
        AssertClaims<AcceptInvite>();
    }

    private static void AssertClaims<TComponent>() where TComponent : IComponent
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var auth = context.AddAuthorization();
        auth.SetAuthorized("user");
        auth.SetClaims(new Claim("department", "Operations"));

        var page = context.Render<TComponent>();

        page.Find("h1").TextContent.Should().Be("You are authenticated");
        page.Find("table").TextContent.Should().Contain("Claim Type")
            .And.Contain("Value").And.Contain("department").And.Contain("Operations");
    }

    [Test]
    public void InvitedUsers_SearchFiltersGrid()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        var invitations = new List<OrganizationInvitationSummary>
        {
            new() { EmailAddress = "alice@example.test", InvitationCode = "alice-code" },
            new() { EmailAddress = "bob@example.test", InvitationCode = "bob-code" }
        };
        var page = context.Render<OrganizationsInvitedUserList>(parameters =>
            parameters.Add(x => x.orgUsers, invitations));

        page.Find("input[aria-label='Search']").Input("ALICE");

        page.Find("table").TextContent.Should().Contain("alice@example.test")
            .And.NotContain("bob@example.test");
    }
}
