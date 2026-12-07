using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AwgPortal;

public static class Roles
{
    public const string Employee = "Employee", Manager = "Manager", Administrator = "Administrator";
    public const string Management = Manager + "," + Administrator;
}

public class Employee : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public string Department { get; set; } = "";
}

public abstract class Record
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid Version { get; set; } = Guid.NewGuid();
}

public class TimeOff : Record
{
    public string EmployeeId { get; set; } = "";
    public DateOnly Start { get; set; }
    public DateOnly End { get; set; }
    public string? Reason { get; set; }
    public string Status { get; set; } = "Pending";
}

public class Incident : Record
{
    public string EmployeeId { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string CorrectiveAction { get; set; } = "";
    public string Warning { get; set; } = "";
    public string Status { get; set; } = "Draft";
    public DateTime? AcknowledgedAt { get; set; }
    public string? EmployeeResponse { get; set; }
    public List<IncidentAudit> Audit { get; set; } = [];
}

public class IncidentAudit
{
    public int Id { get; set; }
    public int IncidentId { get; set; }
    public string ActorId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class Ticket : Record
{
    public string EmployeeId { get; set; } = "";
    public string Module { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "Open";
    public List<TicketReply> Replies { get; set; } = [];
}

public class TicketReply
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public string Author { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class Shift : Record
{
    public string Title { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Hours { get; set; } = "";
    public string? Details { get; set; }
    public string? AwardedEmployeeId { get; set; }
    public List<Volunteer> Volunteers { get; set; } = [];
}

public class Volunteer
{
    public int ShiftId { get; set; }
    public string EmployeeId { get; set; } = "";
}

public class Announcement : Record
{
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public bool RequiresAcknowledgment { get; set; }
    public bool Published { get; set; }
    public List<AnnouncementReceipt> Receipts { get; set; } = [];
}

public class AnnouncementReceipt
{
    public int AnnouncementId { get; set; }
    public string EmployeeId { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class Property : Record
{
    public string ReportedById { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Vehicle { get; set; } = "";
    public string Description { get; set; } = "";
    public string Storage { get; set; } = "";
    public string? PassengerDetails { get; set; }
    public bool Returned { get; set; }
}

public class Resource : Record
{
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
}

public class VegasEvent : Record
{
    public string Title { get; set; } = "";
    public string Venue { get; set; } = "";
    public DateOnly Start { get; set; }
    public DateOnly End { get; set; }
    public int? Attendance { get; set; }
    public bool Demonstration { get; set; }
    public string Source { get; set; } = "Manual";
    public string? ExternalKey { get; set; }
}

public class PortalDb(DbContextOptions<PortalDb> options) : IdentityDbContext<Employee>(options)
{
    public DbSet<TimeOff> TimeOff => Set<TimeOff>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<Property> Properties => Set<Property>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<VegasEvent> Events => Set<VegasEvent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder) =>
        builder.Properties<DateTime>().HaveConversion<UtcDateTime>();

    private sealed class UtcDateTime() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
        value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        foreach (var entity in builder.Model.GetEntityTypes().Where(e => typeof(Record).IsAssignableFrom(e.ClrType)))
            builder.Entity(entity.ClrType).Property(nameof(Record.Version)).IsConcurrencyToken();
        builder.Entity<Volunteer>().Property(x => x.EmployeeId).HasMaxLength(64);
        builder.Entity<AnnouncementReceipt>().Property(x => x.EmployeeId).HasMaxLength(64);
        builder.Entity<Ticket>().Property(x => x.Module).HasMaxLength(20);
        builder.Entity<Volunteer>().HasKey(x => new { x.ShiftId, x.EmployeeId });
        builder.Entity<AnnouncementReceipt>().HasKey(x => new { x.AnnouncementId, x.EmployeeId });
        builder.Entity<TimeOff>().HasIndex(x => new { x.EmployeeId, x.Start });
        builder.Entity<Incident>().HasIndex(x => x.EmployeeId);
        builder.Entity<Ticket>().HasIndex(x => new { x.Module, x.EmployeeId });
        var events = builder.Entity<VegasEvent>();
        events.Property(x => x.Source).HasMaxLength(100);
        events.Property(x => x.ExternalKey).HasMaxLength(200);
        events.HasIndex(x => new { x.Source, x.ExternalKey }).IsUnique().HasFilter("[ExternalKey] IS NOT NULL");
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<Record>().Where(x => x.State == EntityState.Modified))
            entry.Entity.Version = Guid.NewGuid();
        return base.SaveChangesAsync(cancellationToken);
    }
}
