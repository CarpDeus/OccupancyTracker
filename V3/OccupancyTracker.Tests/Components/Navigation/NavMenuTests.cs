using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OccupancyTracker.Components.Layout;
using OccupancyTracker.Service;
using Radzen;

namespace OccupancyTracker.Tests.Components.Navigation;

public sealed class NavMenuTests
{
    [Test]
    public void Render_AnonymousUser_ShowsLoginAndPublicLinks()
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        context.AddAuthorization().SetNotAuthorized();

        // Act
        var menu = context.Render<NavMenu>();

        // Assert
        var links = menu.FindAll("a[href]").Select(link => link.GetAttribute("href")).ToArray();
        links.Should().Contain(["/", "/Account/Login", "/privacy", "/terms"])
            .And.NotContain(["/profile/edit", "/orgs", "/account/logout", "/admin/misc"]);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Render_AuthenticatedUser_ShowsAppropriateNavigation(bool isSuperAdmin)
    {
        // Arrange
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddRadzenComponents();
        context.Services.AddSingleton<NavigatorService>();
        context.AddAuthorization().SetAuthorized("user");

        // Act
        var menu = context.Render<NavMenu>(parameters => parameters.Add(x => x.IsSuperAdmin, isSuperAdmin));

        // Assert
        var links = menu.FindAll("a[href]").Select(link => link.GetAttribute("href")).ToArray();
        links.Should().Contain(["/profile/edit", "/orgs", "/account/logout"])
            .And.NotContain("/Account/Login");
        links.Contains("/admin/misc").Should().Be(isSuperAdmin);
    }
}
