using System.Security.Claims;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using OccupancyTracker.DTO;
using OccupancyTracker.IRepository;
using OccupancyTracker.IService;
using OccupancyTracker.Models;
using OccupancyTracker.Repository;
using OccupancyTracker.Service;

namespace OccupancyTracker.Tests.Services;

public sealed class LocationGroupTests
{
    [Test]
    public async Task AssignLocationGroupAsync_NestedGroupsAndOrganizationLevel_PersistsAssignments()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<OccupancyContext>().UseSqlite(connection).Options;
        var factory = new TestContextFactory(options);
        await using var seed = factory.CreateDbContext();
        await seed.Database.EnsureCreatedAsync();
        seed.Organizations.Add(new Organization { OrganizationId = 1, OrganizationSqid = "org:1" });
        seed.Locations.Add(new Location { LocationId = 1, OrganizationId = 1, LocationSqid = "loc:1" });
        seed.UserInformation.Add(new UserInformation { UserInformationId = 1, UserInformationSqid = "user:1", EmailAddress = "a@example.com", FirstName = "A", LastName = "B" });
        seed.UserSsoInformation.Add(new UserSsoInformation { UserInformationId = 1, Auth0Identifier = "subject" });
        seed.OrganizationUsers.Add(new OrganizationUser { OrganizationUsersId = 1, OrganizationId = 1, UserInformationId = 1 });
        seed.OrganizationUserRoles.Add(new OrganizationUserRole { OrganizationUserId = 1, OrganizationWide = true, RoleName = AuthorizationRecords.Roles.OrganizationAdmin.Name });
        await seed.SaveChangesAsync();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", "subject") }, "test"))
        } };
        var sqids = new Mock<ISqidsEncoderFactory>();
        sqids.Setup(x => x.EncodeOrganizationId(1)).Returns("org:1");
        var authorization = new RequestAuthorizationService(accessor, factory, Mock.Of<IOccAuthorizationService>(), sqids.Object);
        var sut = new FacilityOperations(factory, authorization, sqids.Object);

        // Act
        var root = await sut.CreateLocationGroupAsync("org:1", new CreateLocationGroup { Name = "Midwest" });
        var child = await sut.CreateLocationGroupAsync("org:1", new CreateLocationGroup { Name = "Ohio", ParentId = root.Value!.LocationGroupId });
        var assigned = await sut.AssignLocationGroupAsync("org:1", "loc:1", new AssignLocationGroup { LocationGroupId = child.Value!.LocationGroupId });
        await using var check = factory.CreateDbContext();
        var stored = await check.Locations.SingleAsync(x => x.LocationId == 1);
        var parent = await check.LocationGroups.SingleAsync(x => x.LocationGroupId == child.Value.LocationGroupId);
        var unassigned = await sut.AssignLocationGroupAsync("org:1", "loc:1", new AssignLocationGroup());
        await using var checkAgain = factory.CreateDbContext();
        var cleared = await checkAgain.Locations.SingleAsync(x => x.LocationId == 1);

        // Assert
        (root.Access, child.Access, assigned.Access, unassigned.Access, parent.ParentId, stored.LocationGroupId, cleared.LocationGroupId)
            .Should().Be((OrganizationAccess.Success, OrganizationAccess.Success, OrganizationAccess.Success,
                OrganizationAccess.Success, root.Value.LocationGroupId, child.Value.LocationGroupId, null));
    }

    [Test]
    public async Task CreateAndAssignLocationGroupAsync_ForeignOrganizationGroup_ReturnsInvalid()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<OccupancyContext>().UseSqlite(connection).Options;
        var factory = new TestContextFactory(options);
        await using var seed = factory.CreateDbContext();
        await seed.Database.EnsureCreatedAsync();
        seed.Organizations.AddRange(new Organization { OrganizationId = 1, OrganizationSqid = "org:1" },
            new Organization { OrganizationId = 2, OrganizationSqid = "org:2" });
        seed.Locations.Add(new Location { LocationId = 1, OrganizationId = 1, LocationSqid = "loc:1" });
        var foreignId = Guid.NewGuid();
        seed.LocationGroups.Add(new LocationGroup { LocationGroupId = foreignId, OrganizationId = 2, Name = "Foreign" });
        seed.UserInformation.Add(new UserInformation { UserInformationId = 1, UserInformationSqid = "user:1", EmailAddress = "a@example.com", FirstName = "A", LastName = "B" });
        seed.UserSsoInformation.Add(new UserSsoInformation { UserInformationId = 1, Auth0Identifier = "subject" });
        await seed.SaveChangesAsync();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
                new Claim("sub", "subject"),
                new Claim("https://occupancy-tracker.secure-scalable.solutions/roles", AuthorizationRecords.Roles.SuperAdmin.Name)
            }, "test"))
        } };
        var sqids = Mock.Of<ISqidsEncoderFactory>();
        var authorization = new RequestAuthorizationService(accessor, factory, Mock.Of<IOccAuthorizationService>(), sqids);
        var sut = new FacilityOperations(factory, authorization, sqids);

        // Act
        var create = await sut.CreateLocationGroupAsync("org:1", new CreateLocationGroup { Name = "Child", ParentId = foreignId });
        var assign = await sut.AssignLocationGroupAsync("org:1", "loc:1", new AssignLocationGroup { LocationGroupId = foreignId });

        // Assert
        (create.Access, assign.Access).Should().Be((OrganizationAccess.Invalid, OrganizationAccess.Invalid));
    }

    [Test]
    public async Task CreateAndAssignLocationGroupAsync_LocationAdmin_ReturnsForbidden()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<OccupancyContext>().UseSqlite(connection).Options;
        var factory = new TestContextFactory(options);
        await using var seed = factory.CreateDbContext();
        await seed.Database.EnsureCreatedAsync();
        seed.Organizations.Add(new Organization { OrganizationId = 1, OrganizationSqid = "org:1" });
        seed.Locations.Add(new Location { LocationId = 1, OrganizationId = 1, LocationSqid = "loc:1" });
        seed.UserInformation.Add(new UserInformation { UserInformationId = 1, UserInformationSqid = "user:1", EmailAddress = "a@example.com", FirstName = "A", LastName = "B" });
        seed.UserSsoInformation.Add(new UserSsoInformation { UserInformationId = 1, Auth0Identifier = "subject" });
        seed.OrganizationUsers.Add(new OrganizationUser { OrganizationUsersId = 1, OrganizationId = 1, UserInformationId = 1 });
        seed.OrganizationUserRoles.Add(new OrganizationUserRole { OrganizationUserId = 1, OrganizationWide = true, RoleName = AuthorizationRecords.Roles.LocationAdmin.Name });
        await seed.SaveChangesAsync();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", "subject") }, "test"))
        } };
        var sqids = new Mock<ISqidsEncoderFactory>();
        sqids.Setup(x => x.EncodeOrganizationId(1)).Returns("org:1");
        var authorization = new RequestAuthorizationService(accessor, factory, Mock.Of<IOccAuthorizationService>(), sqids.Object);
        var sut = new FacilityOperations(factory, authorization, sqids.Object);

        // Act
        var create = await sut.CreateLocationGroupAsync("org:1", new CreateLocationGroup { Name = "Group" });
        var assign = await sut.AssignLocationGroupAsync("org:1", "loc:1", new AssignLocationGroup());
        var list = await sut.ListLocationGroupsAsync("org:1");

        // Assert
        (create.Access, assign.Access, list.Access).Should().Be((OrganizationAccess.Forbidden, OrganizationAccess.Forbidden, OrganizationAccess.Forbidden));
    }

    private sealed class TestContextFactory(DbContextOptions<OccupancyContext> options) : IDbContextFactory<OccupancyContext>, IRepositorySessionFactory
    {
        public OccupancyContext CreateDbContext() => new(options);
        public IRepositorySession Create() => new RepositorySessionFactory(this).Create();
        public Task<IRepositorySession> CreateAsync(CancellationToken cancellationToken = default) =>
            new RepositorySessionFactory(this).CreateAsync(cancellationToken);
        public bool IsConcurrencyConflict(Exception exception) => false;
    }
}
