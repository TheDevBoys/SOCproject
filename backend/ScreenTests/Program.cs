using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var database = new SqlServerFixture();
await database.InitializeAsync();
try
{
    await using var api = new AuthApiFactory(database.ConnectionString);
    api.UseKestrel(3411);
    api.StartServer();
    await using var initial = database.CreateContext();
    var roles = await initial.Roles.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name);

    var key = Environment.GetEnvironmentVariable("E2E_KEY") ?? throw new InvalidOperationException();
    await using var control = WebApplication.CreateSlimBuilder().Build();
    control.MapGet("/ready", () => "ready");
    control.MapPost("/reset/{command}", async (string command, HttpRequest request) =>
    {
        if (request.Headers["X-Test-Key"] != key) return Results.Unauthorized();
        await using var db = database.CreateContext();
        await DatabaseCleaner.CleanAsync(db);
        foreach (var role in await db.Roles.ToListAsync())
        {
            if (roles.TryGetValue(role.Id, out var name)) role.Name = name;
            else db.Roles.Remove(role);
        }
        await db.SaveChangesAsync();
        await TestDataSeeder.SeedAsync(db, api.Services);
        var customers = await db.Customers.OrderBy(c => c.Name).ToListAsync();
        foreach (var customer in customers)
        {
            customer.RetentionDays = customer == customers[0] ? 30 : 90;
            customer.ContactEmail = $"customer{customer.Id}@example.test";
        }
        var analyst = await db.Users.Include(u => u.TenantAccesses)
            .SingleAsync(u => u.Email == TestDataSet.Account("Boran").Email);
        analyst.DirectPermissions = await db.Permissions.Where(p =>
            p.Key == Permissions.Tickets.Assign || p.Key == Permissions.Tickets.Create || p.Key == Permissions.Audit.Read).ToListAsync();
        if (command == "readonly") analyst.TenantAccesses.Single().AccessLevel = AccessLevel.ReadOnly;

        var now = DateTime.UtcNow;
        Ticket AddCase(string title, int customer, bool closed = false)
        {
            var ticket = new Ticket {
                Customer = customers[customer], Title = title, Description = "Investigate unusual activity",
                Priority = customer == 0 ? "Medium" : "High", Severity = customer == 0 ? Severity.Medium : Severity.High,
                Tier = customer + 1, Status = closed ? "Closed" : "Open",
                CreatedAt = now.AddHours(-2), ClosedAt = closed ? now.AddHours(-1) : null,
                AssignedUser = customer == 0 ? analyst : null
            };
            db.Tickets.Add(ticket);
            return ticket;
        }
        var active = AddCase("Alpha phishing", 0);
        var other = AddCase("Beta incident", 1);
        var closed = AddCase("Alpha resolved", 0, true);
        foreach (var i in new[] { 0, 1 })
            db.Alerts.Add(new Alert {
                Title = i == 0 ? "Alpha malware" : "Beta intrusion", Customer = customers[i],
                Severity = i == 0 ? Severity.High : Severity.Low, Source = "EDR", SourceDetail = "workstation",
                Status = "New", Timestamp = now.AddMinutes(-10), Score = i == 0 ? 80 : 20
            });
        if (command == "pending")
            db.AccessRequests.Add(new AccessRequest {
                User = analyst, Customer = customers[1], Reason = "Investigate Beta", DurationInHours = 4, RequestedAt = now
            });
        await db.SaveChangesAsync();
        var time = api.Clock.GetUtcNow();
        var accounts = TestDataSet.Current.Accounts.ToDictionary(a => a.Key, a => new {
            email = a.Email, password = a.Password, name = a.Name,
            code = a.MfaSecret == null ? null : TotpCodes.At(a.MfaSecret, time),
            wrong = a.MfaSecret == null ? null : TotpCodes.Wrong(a.MfaSecret, time)
        });
        return Results.Json(new {
            accounts, active = active.Id, other = other.Id, closed = closed.Id
        });
    });
    await control.RunAsync("http://127.0.0.1:3412");
}
finally
{
    await database.DisposeAsync();
}
