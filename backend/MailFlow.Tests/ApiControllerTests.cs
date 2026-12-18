using System.Security.Claims;
using MailFlow.API.Controllers;
using MailFlow.Business.Services;
using MailFlow.API.Services;
using MailFlow.DataAccess;
using MailFlow.Entities;
using MailKit.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MailFlow.Tests;

public sealed class ApiControllerTests
{
    [Theory]
    [InlineData(587, true, SecureSocketOptions.StartTls)]
    [InlineData(465, true, SecureSocketOptions.SslOnConnect)]
    [InlineData(587, false, SecureSocketOptions.None)]
    public void SmtpConnectionOptions_UsesSecureModeForConfiguredPort(int port, bool enabled, SecureSocketOptions expected)
    {
        Assert.Equal(expected, SmtpConnectionOptions.Resolve(port, enabled));
    }

    [Fact]
    public async Task Register_HashesPasswordAndReturnsToken()
    {
        await using var database = await CreateDatabase();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "MailFlow.Tests",
            ["Jwt:Audience"] = "MailFlow.Tests",
            ["Jwt:Key"] = "test-key-with-at-least-thirty-two-characters"
        }).Build();
        var controller = new AuthController(database, configuration, new PasswordHashService());
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

        var result = await controller.Register(new RegisterRequest("Test Person", "test@example.com", "a-very-safe-password"), CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result).Value!;
        var user = await database.Users.SingleAsync();
        Assert.NotEqual("a-very-safe-password", user.PasswordHash);
        Assert.True(new PasswordHashService().Verify("a-very-safe-password", user.PasswordHash));
        Assert.False(string.IsNullOrWhiteSpace(ReadProperty<string>(response, "token")));
    }

    [Fact]
    public async Task ContactsList_OnlyReturnsCurrentUsersContacts()
    {
        await using var database = await CreateDatabase();
        var firstUser = new User { FullName = "First User", Email = "first@example.com", PasswordHash = "hash" };
        var secondUser = new User { FullName = "Second User", Email = "second@example.com", PasswordHash = "hash" };
        database.Users.AddRange(firstUser, secondUser);
        await database.SaveChangesAsync();
        database.Contacts.AddRange(
            new Contact { FirstName = "Owned", LastName = "Contact", Email = "owned@example.com", UserId = firstUser.Id },
            new Contact { FirstName = "Foreign", LastName = "Contact", Email = "foreign@example.com", UserId = secondUser.Id });
        await database.SaveChangesAsync();

        var controller = new ContactsController(database);
        SetAuthenticatedUser(controller, firstUser.Id);
        var result = await controller.List(null, 1, 20, CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result).Value!;
        Assert.Equal(1, ReadProperty<int>(response, "total"));
        var items = (System.Collections.ICollection)ReadProperty<object>(response, "items");
        Assert.Single(items.Cast<object>());
    }

    [Fact]
    public async Task ContactUpdate_CannotModifyAnotherUsersContact()
    {
        await using var database = await CreateDatabase();
        var owner = new User { FullName = "Owner", Email = "owner@example.com", PasswordHash = "hash" };
        var other = new User { FullName = "Other", Email = "other@example.com", PasswordHash = "hash" };
        database.Users.AddRange(owner, other);
        await database.SaveChangesAsync();
        var contact = new Contact { FirstName = "Private", LastName = "Person", Email = "private@example.com", UserId = other.Id };
        database.Contacts.Add(contact);
        await database.SaveChangesAsync();

        var controller = new ContactsController(database);
        SetAuthenticatedUser(controller, owner.Id);
        var result = await controller.Update(contact.Id, new ContactRequest("Changed", "Name", "changed@example.com", true, true), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        Assert.Equal("private@example.com", (await database.Contacts.SingleAsync()).Email);
    }

    [Fact]
    public async Task CsvImport_SkipsInvalidAndDuplicateAddresses()
    {
        await using var database = await CreateDatabase();
        var user = new User { FullName = "CSV User", Email = "csv@example.com", PasswordHash = "hash" };
        database.Users.Add(user);
        await database.SaveChangesAsync();
        database.Contacts.Add(new Contact
        {
            FirstName = "Existing", LastName = "Contact", Email = "existing@example.com", UserId = user.Id
        });
        await database.SaveChangesAsync();
        var csv = "FirstName,LastName,Email\r\nNew,Contact,new@example.com\r\nDuplicate,Contact,existing@example.com\r\nInvalid,Contact,not-an-email\r\n";
        var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
        var file = new FormFile(stream, 0, stream.Length, "file", "contacts.csv");
        var controller = new ContactsController(database);
        SetAuthenticatedUser(controller, user.Id);

        var result = await controller.Import(file, CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result).Value!;
        Assert.Equal(1, ReadProperty<int>(response, "imported"));
        Assert.Equal(2, ReadProperty<int>(response, "rejected"));
        Assert.Equal(2, await database.Contacts.CountAsync());
    }

    private static async Task<MailFlowDbContext> CreateDatabase()
    {
        var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<MailFlowDbContext>().UseSqlite(connection).Options;
        var context = new MailFlowDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private static void SetAuthenticatedUser(ControllerBase controller, int userId)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    private static T ReadProperty<T>(object instance, string name) =>
        (T)instance.GetType().GetProperty(name)!.GetValue(instance)!;
}
