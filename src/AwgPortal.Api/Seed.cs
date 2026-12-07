using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AwgPortal;

public static class Seed
{
    public static async Task Initialize(IServiceProvider services, IConfiguration configuration, bool demo, bool sqlite)
    {
        var db = services.GetRequiredService<PortalDb>();
        if (sqlite) await db.Database.EnsureCreatedAsync();
        else await db.Database.MigrateAsync();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Employee, Roles.Manager, Roles.Administrator })
            if (!await roles.RoleExistsAsync(role)) Check(await roles.CreateAsync(new IdentityRole(role)));

        var users = services.GetRequiredService<UserManager<Employee>>();
        var email = configuration["Bootstrap:Email"];
        var password = configuration["Bootstrap:Password"];
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
            await AddUser(users, email, password, "Portal Administrator", "Administration", Roles.Administrator);
        if (!demo) return;

        const string demoPassword = "PortalDemo!2026";
        await AddUser(users, "admin@awg.example", demoPassword, "Avery Morgan", "Administration", Roles.Administrator);
        await AddUser(users, "manager@awg.example", demoPassword, "Jordan Ellis", "Operations", Roles.Manager);
        await AddUser(users, "employee@awg.example", demoPassword, "Casey Rivera", "Chauffeur Services", Roles.Employee);
        await AddUser(users, "employee2@awg.example", demoPassword, "Taylor Brooks", "Chauffeur Services", Roles.Employee);

        if (await db.Events.AnyAsync(x => x.Demonstration)) return;
        var today = VegasDate.Today;
        db.Events.AddRange(
            new() { Title = "Desert Technology Expo", Venue = "Las Vegas Convention Center", Start = today.AddDays(6), End = today.AddDays(8), Attendance = 32000, Demonstration = true, Source = "Demo" },
            new() { Title = "Silver State Music Weekend", Venue = "Downtown Las Vegas Events Center", Start = today.AddDays(12), End = today.AddDays(13), Attendance = 14500, Demonstration = true, Source = "Demo" },
            new() { Title = "Hospitality Leadership Summit", Venue = "The Venetian Expo", Start = today.AddDays(19), End = today.AddDays(21), Demonstration = true, Source = "Demo" });
        db.Announcements.Add(new() { Title = "Welcome to the team portal", Body = "Use this portal to request time off, check shift openings, and reach management.", Published = true, RequiresAcknowledgment = true });
        db.Shifts.Add(new() { Title = "Convention transfer coverage", Date = today.AddDays(5), Hours = "2:00 PM – 10:00 PM PT", Details = "Meet the dispatch lead before vehicle pickup." });
        db.Resources.AddRange(
            new() { Category = "Department contact", Title = "Dispatch", Body = "Demo contact: dispatch@awg.example" },
            new() { Category = "Policy", Title = "Time-off requests", Body = "Submit your dates in Time off. Check your request status before making plans." },
            new() { Category = "FAQ", Title = "Where can I report a payroll issue?", Body = "Open Payroll and choose the category that best describes the discrepancy." },
            new() { Category = "Resource", Title = "Found property", Body = "Log found items and coordinate secure storage with the dispatch lead." });
        await db.SaveChangesAsync();
    }

    private static async Task AddUser(UserManager<Employee> users, string email, string password, string name, string department, string role)
    {
        if (await users.FindByEmailAsync(email) is not null) return;
        var employee = new Employee { UserName = email, Email = email, DisplayName = name, Department = department };
        Check(await users.CreateAsync(employee, password));
        var assignment = await users.AddToRoleAsync(employee, role);
        if (!assignment.Succeeded) await users.DeleteAsync(employee);
        Check(assignment);
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(x => x.Description)));
    }
}
