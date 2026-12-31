using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AwgPortal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AwgPortal.Tests;

public class PortalFactory : WebApplicationFactory<Program>
{
    public Dictionary<string, string> Tokens { get; } = new();
    private readonly string database = Path.Combine(Path.GetTempPath(), $"awg-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Local"] = $"Data Source={database};Pooling=False", ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Warning" }));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        File.Delete(database);
    }
}

public class WorkflowTests(PortalFactory factory) : IClassFixture<PortalFactory>
{
    private readonly Dictionary<string, string> tokens = factory.Tokens;
    private static readonly string Date = VegasDate.Today.AddDays(2).ToString("yyyy-MM-dd");

    [Fact]
    public async Task TimeOffEnforcesOwnershipAndListsApprovedDates()
    {
        using var employee = await Login("employee");
        using var other = await Login("employee2");
        using var manager = await Login("manager");
        var id = await Create(employee, "time-off", new { start = Date, end = Date, reason = "Personal" });
        Assert.False(Has(await Get(other, "time-off"), id));
        await Post(employee, $"time-off/{id}/status", new { status = "Approved" }, HttpStatusCode.Forbidden);
        await Post(other, $"time-off/{id}/status", new { status = "Cancelled" }, HttpStatusCode.NotFound);
        await Post(manager, $"time-off/{id}/status", new { status = "Approved" });
        await Post(employee, $"time-off/{id}/status", new { status = "Cancelled" }, HttpStatusCode.Conflict);
        var calendar = await Get(manager, $"time-off/calendar?start={Date}&end={Date}");
        Assert.Contains(calendar.EnumerateArray(), x => x.GetProperty("id").GetInt32() == id && x.GetProperty("status").GetString() == "Approved");
        var cancelled = await Create(employee, "time-off", new { start = Date, end = "2099-12-31" });
        await Post(employee, $"time-off/{cancelled}/status", new { status = "Cancelled" });
    }

    [Fact]
    public async Task IncidentsProtectDraftsAndEmployeeHistoryAndKeepAudit()
    {
        using var employee = await Login("employee");
        using var other = await Login("employee2");
        using var manager = await Login("manager");
        var employeeId = await EmployeeId(employee, "employee");
        var notice = new
        {
            employeeId,
            date = Date,
            category = "Safety",
            description = "Example report",
            correctiveAction = "Review procedure",
            warning = "Written warning"
        };
        var id = await Create(manager, "incidents", notice);
        Assert.False(Has(await Get(employee, "incidents"), id));
        await Post(manager, $"incidents/{id}/issue");
        var issued = Find(await Get(employee, "incidents"), id);
        Assert.False(issued.TryGetProperty("audit", out _));
        Assert.False(Has(await Get(other, "incidents"), id));
        var receipt = new { version = issued.GetProperty("version").GetGuid() };
        await Post(other, $"incidents/{id}/acknowledge", receipt, HttpStatusCode.NotFound);
        await Post(other, $"incidents/{id}/response", new { message = "Unauthorized response" }, HttpStatusCode.NotFound);
        using var edit = await manager.PutAsJsonAsync($"api/incidents/{id}", notice with { correctiveAction = "Review updated procedure" });
        edit.EnsureSuccessStatusCode();
        await Post(employee, $"incidents/{id}/acknowledge", receipt, HttpStatusCode.Conflict);
        var revised = Find(await Get(employee, "incidents"), id);
        await Post(employee, $"incidents/{id}/acknowledge", new { version = revised.GetProperty("version").GetGuid() });
        await Post(employee, $"incidents/{id}/response", new { message = "I received the notice." });
        var audit = Find(await Get(manager, "incidents"), id).GetProperty("audit").EnumerateArray()
            .Select(x => x.GetProperty("action").GetString()).ToArray();
        Assert.Equal(new[] { "Created", "Issued", "Edited", "Receipt acknowledged", "Employee response saved" }, audit);
    }

    [Theory]
    [InlineData("payroll", "Missing gratuities")]
    [InlineData("suggestions", "Operational concern")]
    public async Task TicketsKeepRepliesAndOwnership(string module, string category)
    {
        using var employee = await Login("employee");
        using var other = await Login("employee2");
        using var manager = await Login("manager");
        var path = "tickets/" + module;
        var id = await Create(employee, path, new { category, description = "Please review this example." });
        Assert.False(Has(await Get(other, path), id));
        await Post(other, $"{path}/{id}/reply", new { status = "Resolved", message = "No" }, HttpStatusCode.Forbidden);
        await Post(manager, $"{path}/{id}/reply", new { status = "In progress", message = "Investigating" });
        await Post(manager, $"{path}/{id}/reply", new { status = "Resolved", message = "Complete" });
        var ticket = Find(await Get(employee, path), id);
        Assert.Equal("Resolved", ticket.GetProperty("status").GetString());
        Assert.Equal(2, ticket.GetProperty("replies").GetArrayLength());
    }

    [Fact]
    public async Task ShiftAwardsHaveOneWinner()
    {
        using var employee = await Login("employee");
        using var other = await Login("employee2");
        using var manager = await Login("manager");
        var firstId = await EmployeeId(employee, "employee");
        var secondId = await EmployeeId(other, "employee2");
        var id = await Create(manager, "shifts", new { title = "Test shift", date = Date, hours = "1 pm to 4 pm PT" });
        await Post(manager, $"shifts/{id}/award", new { employeeId = firstId }, HttpStatusCode.BadRequest);
        await Post(employee, $"shifts/{id}/volunteer");
        await Post(other, $"shifts/{id}/volunteer");
        var responses = await Task.WhenAll(
            manager.PostAsJsonAsync($"api/shifts/{id}/award", new { employeeId = firstId }),
            manager.PostAsJsonAsync($"api/shifts/{id}/award", new { employeeId = secondId }));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in responses) response.Dispose();
        var a = Find(await Get(employee, "shifts"), id);
        var b = Find(await Get(other, "shifts"), id);
        Assert.NotEqual(a.GetProperty("awardedToMe").GetBoolean(), b.GetProperty("awardedToMe").GetBoolean());
        Assert.False(a.TryGetProperty("volunteers", out _));
    }

    [Fact]
    public async Task StaleShiftWritesAreRejectedByRelationalConcurrencyToken()
    {
        using var manager = await Login("manager");
        var id = await Create(manager, "shifts", new { title = "Concurrency", date = Date, hours = "10 am PT" });
        using var one = factory.Services.CreateScope();
        using var two = factory.Services.CreateScope();
        var db1 = one.ServiceProvider.GetRequiredService<PortalDb>();
        var db2 = two.ServiceProvider.GetRequiredService<PortalDb>();
        var first = await db1.Shifts.SingleAsync(x => x.Id == id);
        var second = await db2.Shifts.SingleAsync(x => x.Id == id);
        first.Hours = "11 am PT";
        second.Hours = "12 pm PT";
        await db1.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
    }

    [Fact]
    public async Task AnnouncementsRequirePublicationAndTrackAcknowledgment()
    {
        using var employee = await Login("employee");
        using var manager = await Login("manager");
        var id = await Create(manager, "announcements", new { title = "Update", body = "Please read", requiresAcknowledgment = true });
        Assert.False(Has(await Get(employee, "announcements"), id));
        await Post(employee, $"announcements/{id}/acknowledge", expected: HttpStatusCode.NotFound);
        await Post(manager, $"announcements/{id}/publish");
        await Post(employee, $"announcements/{id}/acknowledge");
        await Post(employee, $"announcements/{id}/acknowledge");
        Assert.True(Find(await Get(employee, "announcements"), id).GetProperty("acknowledged").GetBoolean());
        Assert.Single(Find(await Get(manager, "announcements"), id).GetProperty("receipts").EnumerateArray());
    }

    [Fact]
    public async Task LostPropertyRestrictsPassengerDetailsAndReturn()
    {
        using var employee = await Login("employee");
        using var other = await Login("employee2");
        using var manager = await Login("manager");
        var property = new { date = Date, vehicle = "V12", description = "Umbrella", storage = "Locker A", passengerDetails = "Private" };
        await Post(employee, "lost-property", property, HttpStatusCode.Forbidden);
        var id = await Create(manager, "lost-property", property);
        Assert.False(Has(await Get(employee, "lost-property"), id));
        Assert.Equal("Private", Find(await Get(manager, "lost-property"), id).GetProperty("passengerDetails").GetString());
        var employeeItem = await Create(employee, "lost-property", property with { passengerDetails = "" });
        Assert.False(Find(await Get(employee, "lost-property"), employeeItem).TryGetProperty("passengerDetails", out _));
        Assert.False(Has(await Get(other, "lost-property"), employeeItem));
        await Post(employee, $"lost-property/{employeeItem}/return", expected: HttpStatusCode.Forbidden);
        await Post(manager, $"lost-property/{employeeItem}/return");
        Assert.True(Find(await Get(employee, "lost-property"), employeeItem).GetProperty("returned").GetBoolean());
    }

    [Fact]
    public async Task ManagementMaintainsEventsAndResourcesAndAdminCreatesAccounts()
    {
        using var employee = await Login("employee");
        using var manager = await Login("manager");
        using var admin = await Login("admin");
        var date = Date;
        var vegasEvent = new { title = "Example convention", venue = "Example venue", start = date, end = date, attendance = 2500, demonstration = true };
        await Post(employee, "events", vegasEvent, HttpStatusCode.Forbidden);
        var id = await Create(manager, "events", vegasEvent);
        using var edit = await manager.PutAsJsonAsync($"api/events/{id}", vegasEvent with { attendance = 3500 });
        edit.EnsureSuccessStatusCode();
        var item = Find(await Get(employee, "events"), id);
        Assert.True(item.GetProperty("demonstration").GetBoolean());
        Assert.Equal(3500, item.GetProperty("attendance").GetInt32());
        var resourceId = await Create(manager, "resources", new { category = "FAQ", title = "Test FAQ", body = "Call Dispatch." });
        Assert.True(Has(await Get(employee, "resources"), resourceId));
        var account = new { email = "new@awg.example", displayName = "New Employee", department = "Dispatch", role = "Employee", password = "PortalDemo!2026" };
        await Post(manager, "accounts", account, HttpStatusCode.Forbidden);
        await Post(admin, "accounts", account, HttpStatusCode.OK);
        using var created = await Login("new");
        Assert.Contains((await Get(created, "directory")).EnumerateArray(), x => x.GetProperty("email").GetString() == account.email);
    }

    [Fact]
    public async Task AnonymousRequestsCannotReadInternalDataAndSwaggerLoads()
    {
        using var client = factory.CreateClient();
        using var denied = await client.GetAsync("api/incidents");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var swagger = await client.GetAsync("swagger/v1/swagger.json");
        swagger.EnsureSuccessStatusCode();
        using var health = await client.GetAsync("health");
        health.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task AdministratorsManageAccountAccessAndPreserveHistory()
    {
        using var admin = await Login("admin");
        using var manager = await Login("manager");
        await Post(manager, "accounts", new { }, HttpStatusCode.Forbidden);
        using var blockedList = await manager.GetAsync("api/accounts");
        Assert.Equal(HttpStatusCode.Forbidden, blockedList.StatusCode);

        const string email = "lifecycle@awg.example";
        var account = new
        {
            email,
            displayName = "Lifecycle Employee",
            department = "Dispatch",
            role = "Employee",
            password = "PortalDemo!2026"
        };
        using var created = await admin.PostAsJsonAsync("api/accounts", account);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        using var user = await Login("lifecycle");
        var requestId = await Create(user, "time-off", new { start = Date, end = Date });

        using var forbidden = await manager.PutAsJsonAsync($"api/accounts/{id}/role", new { role = "Administrator" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var role = await admin.PutAsJsonAsync($"api/accounts/{id}/role", new { role = "Manager" });
        role.EnsureSuccessStatusCode();
        using var expired = await user.GetAsync("api/directory");
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);

        var adminId = await EmployeeId(admin, "admin");
        using var ownRole = await admin.PutAsJsonAsync($"api/accounts/{adminId}/role", new { role = "Employee" });
        Assert.Equal(HttpStatusCode.Conflict, ownRole.StatusCode);
        using var ownDelete = await admin.DeleteAsync($"api/accounts/{adminId}");
        Assert.Equal(HttpStatusCode.Conflict, ownDelete.StatusCode);

        using var deactivated = await admin.PutAsJsonAsync($"api/accounts/{id}/status", new { active = false });
        deactivated.EnsureSuccessStatusCode();
        var inactive = (await Get(admin, "accounts")).EnumerateArray().Single(x => x.GetProperty("email").GetString() == email);
        Assert.False(inactive.GetProperty("active").GetBoolean());
        using var anonymous = factory.CreateClient();
        var credentials = new { email, password = account.password };
        using var blocked = await anonymous.PostAsJsonAsync("api/auth/login", credentials);
        Assert.Equal(HttpStatusCode.Unauthorized, blocked.StatusCode);

        using var reactivated = await admin.PutAsJsonAsync($"api/accounts/{id}/status", new { active = true });
        reactivated.EnsureSuccessStatusCode();
        using var fresh = await anonymous.PostAsJsonAsync("api/auth/login", credentials);
        fresh.EnsureSuccessStatusCode();
        var session = await fresh.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("Manager", session.GetProperty("user").GetProperty("roles").EnumerateArray().Select(x => x.GetString()));

        using var deleted = await admin.DeleteAsync($"api/accounts/{id}");
        deleted.EnsureSuccessStatusCode();
        Assert.DoesNotContain((await Get(admin, "accounts")).EnumerateArray(), x => x.GetProperty("email").GetString() == email);
        Assert.DoesNotContain((await Get(admin, "directory")).EnumerateArray(), x => x.GetProperty("email").GetString() == email);
        Assert.True(Has(await Get(manager, "time-off"), requestId));
        using var removed = await anonymous.PostAsJsonAsync("api/auth/login", credentials);
        Assert.Equal(HttpStatusCode.Unauthorized, removed.StatusCode);
    }

    private async Task<HttpClient> Login(string username)
    {
        var client = factory.CreateClient();
        if (!tokens.TryGetValue(username, out var token))
        {
            using var response = await client.PostAsJsonAsync("api/auth/login", new { email = username + "@awg.example", password = "PortalDemo!2026" });
            response.EnsureSuccessStatusCode();
            var session = await response.Content.ReadFromJsonAsync<JsonElement>();
            token = session.GetProperty("token").GetString()!;
            tokens.Add(username, token);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<string> EmployeeId(HttpClient client, string username) =>
        (await Get(client, "directory")).EnumerateArray().Single(x => x.GetProperty("email").GetString() == username + "@awg.example").GetProperty("id").GetString()!;

    private static async Task<JsonElement> Get(HttpClient client, string path) =>
        await client.GetFromJsonAsync<JsonElement>("api/" + path);

    private static async Task<int> Create(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync("api/" + path, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task Post(HttpClient client, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = body is null ? await client.PostAsync("api/" + path, null) : await client.PostAsJsonAsync("api/" + path, body);
        Assert.True(expected == response.StatusCode, $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static bool Has(JsonElement rows, int id) => rows.EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == id);
    private static JsonElement Find(JsonElement rows, int id) => rows.EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == id);
}

