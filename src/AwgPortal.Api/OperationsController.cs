using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AwgPortal;

[Route("api")]
public class OperationsController(PortalDb db) : PortalController(db)
{
    public record ShiftInput([Required, MaxLength(150)] string Title, DateOnly Date,
        [Required, MaxLength(100)] string Hours, [MaxLength(2000)] string? Details);
    public record EmployeeInput([Required] string EmployeeId);
    public record AnnouncementInput([Required, MaxLength(150)] string Title,
        [Required, MaxLength(4000)] string Body, bool RequiresAcknowledgment);
    public record PropertyInput(DateOnly Date, [Required, MaxLength(100)] string Vehicle,
        [Required, MaxLength(2000)] string Description, [Required, MaxLength(150)] string Storage,
        [MaxLength(2000)] string? PassengerDetails);
    public record ResourceInput([Required] string Category, [Required, MaxLength(150)] string Title,
        [Required, MaxLength(4000)] string Body);
    public record EventInput([Required, MaxLength(150)] string Title, [Required, MaxLength(150)] string Venue,
        DateOnly Start, DateOnly End, [Range(0, int.MaxValue)] int? Attendance, bool Demonstration);

    [HttpGet("shifts")]
    public async Task<IActionResult> Shifts()
    {
        var query = Db.Shifts.AsNoTracking().OrderBy(x => x.Date);
        if (Management) return Ok(await query.Include(x => x.Volunteers).ToListAsync());
        return Ok(await query.Select(x => new { x.Id, x.Title, x.Date, x.Hours, x.Details,
            filled = x.AwardedEmployeeId != null, awardedToMe = x.AwardedEmployeeId == EmployeeId,
            volunteered = x.Volunteers.Any(v => v.EmployeeId == EmployeeId) }).ToListAsync());
    }

    [HttpPost("shifts"), Authorize(Roles = Roles.Management)]
    public Task<IActionResult> CreateShift(ShiftInput input) => input.Date == default
        ? Task.FromResult(Invalid("Enter a shift date."))
        : Insert(new Shift { Title = input.Title, Date = input.Date, Hours = input.Hours, Details = input.Details });

    [HttpPost("shifts/{id:int}/volunteer")]
    public async Task<IActionResult> VolunteerForShift(int id)
    {
        var shift = await Db.Shifts.Include(x => x.Volunteers).SingleOrDefaultAsync(x => x.Id == id);
        if (shift is null) return NotFound();
        if (shift.AwardedEmployeeId is not null) return Stale("This shift has already been filled.");
        if (shift.Volunteers.Any(x => x.EmployeeId == EmployeeId)) return NoContent();
        shift.Version = Guid.NewGuid();
        shift.Volunteers.Add(new Volunteer { EmployeeId = EmployeeId });
        return await Save();
    }

    [HttpPost("shifts/{id:int}/award"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Award(int id, EmployeeInput input)
    {
        var shift = await Db.Shifts.FindAsync(id);
        if (shift is null) return NotFound();
        if (shift.AwardedEmployeeId is not null) return Stale("This shift has already been filled.");
        if (!await Db.Set<Volunteer>().AnyAsync(v => v.ShiftId == id && v.EmployeeId == input.EmployeeId))
            return Invalid("Select an employee who volunteered.");
        shift.AwardedEmployeeId = input.EmployeeId;
        return await Save();
    }

    [HttpGet("announcements")]
    public async Task<IActionResult> Announcements()
    {
        var query = Db.Announcements.AsNoTracking().OrderByDescending(x => x.CreatedAt);
        if (Management) return Ok(await query.Include(x => x.Receipts).ToListAsync());
        return Ok(await query.Where(x => x.Published).Select(x => new { x.Id, x.Title, x.Body,
            x.Published, x.RequiresAcknowledgment, acknowledged = x.Receipts.Any(r => r.EmployeeId == EmployeeId) }).ToListAsync());
    }

    [HttpPost("announcements"), Authorize(Roles = Roles.Management)]
    public Task<IActionResult> CreateAnnouncement(AnnouncementInput input) => Insert(new Announcement
        { Title = input.Title, Body = input.Body, RequiresAcknowledgment = input.RequiresAcknowledgment });

    [HttpPost("announcements/{id:int}/publish"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Publish(int id)
    {
        var announcement = await Db.Announcements.FindAsync(id);
        if (announcement is null) return NotFound();
        announcement.Published = true;
        return await Save();
    }

    [HttpPost("announcements/{id:int}/acknowledge")]
    public async Task<IActionResult> Receipt(int id)
    {
        var item = await Db.Announcements.Include(x => x.Receipts).SingleOrDefaultAsync(x => x.Id == id && x.Published);
        if (item is null) return NotFound();
        if (!item.RequiresAcknowledgment) return Invalid("This announcement does not require acknowledgment.");
        if (item.Receipts.Any(x => x.EmployeeId == EmployeeId)) return NoContent();
        item.Version = Guid.NewGuid();
        item.Receipts.Add(new AnnouncementReceipt { EmployeeId = EmployeeId });
        return await Save();
    }

    [HttpGet("lost-property")]
    public async Task<IActionResult> Properties()
    {
        var query = Db.Properties.AsNoTracking().OrderByDescending(x => x.Date);
        if (Management) return Ok(await query.ToListAsync());
        return Ok(await query.Where(x => x.ReportedById == EmployeeId).Select(x => new
            { x.Id, x.Date, x.Vehicle, x.Description, x.Storage, x.Returned }).ToListAsync());
    }

    [HttpPost("lost-property")]
    public Task<IActionResult> CreateProperty(PropertyInput input)
    {
        if (!Management && !string.IsNullOrWhiteSpace(input.PassengerDetails)) return Task.FromResult<IActionResult>(Forbid());
        if (input.Date == default) return Task.FromResult(Invalid("Enter the date the item was found."));
        return Insert(new Property { ReportedById = EmployeeId, Date = input.Date, Vehicle = input.Vehicle,
            Description = input.Description, Storage = input.Storage, PassengerDetails = input.PassengerDetails });
    }

    [HttpPost("lost-property/{id:int}/return"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Return(int id)
    {
        var item = await Db.Properties.FindAsync(id);
        if (item is null) return NotFound();
        item.Returned = true;
        return await Save();
    }

    [HttpGet("resources")]
    public async Task<IActionResult> Resources() => Ok(await Db.Resources.AsNoTracking().OrderBy(x => x.Category).ThenBy(x => x.Title).ToListAsync());

    [HttpPost("resources"), Authorize(Roles = Roles.Management)]
    public Task<IActionResult> CreateResource(ResourceInput input) => ValidCategory(input.Category)
        ? Insert(new Resource { Category = input.Category, Title = input.Title, Body = input.Body })
        : Task.FromResult(Invalid("Choose a valid category."));

    [HttpPut("resources/{id:int}"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> UpdateResource(int id, ResourceInput input)
    {
        if (!ValidCategory(input.Category)) return Invalid("Choose a valid category.");
        var item = await Db.Resources.FindAsync(id);
        if (item is null) return NotFound();
        item.Category = input.Category;
        item.Title = input.Title;
        item.Body = input.Body;
        return await Save();
    }

    [HttpGet("events")]
    public async Task<IActionResult> Events([FromQuery] bool includePast = false)
    {
        var today = VegasDate.Today;
        return Ok(await Db.Events.AsNoTracking().Where(x => x.End >= today || (includePast && Management)).OrderBy(x => x.Start).ToListAsync());
    }

    [HttpPost("events"), Authorize(Roles = Roles.Management)]
    public Task<IActionResult> CreateEvent(EventInput input)
    {
        if (input.Start == default || input.End < input.Start) return Task.FromResult(Invalid("Enter a valid date range."));
        var item = new VegasEvent();
        ApplyEvent(item, input);
        return Insert(item);
    }

    [HttpPut("events/{id:int}"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> EditEvent(int id, EventInput input)
    {
        if (input.Start == default || input.End < input.Start) return Invalid("Enter a valid date range.");
        var item = await Db.Events.FindAsync(id);
        if (item is null) return NotFound();
        ApplyEvent(item, input);
        return await Save();
    }

    private static bool ValidCategory(string category) => category is "Department contact" or "Policy" or "FAQ" or "Resource";

    private static void ApplyEvent(VegasEvent item, EventInput input)
    {
        item.Title = input.Title;
        item.Venue = input.Venue;
        item.Start = input.Start;
        item.End = input.End;
        item.Attendance = input.Attendance;
        item.Demonstration = input.Demonstration;
        if (item.ExternalKey is null) item.Source = input.Demonstration ? "Demo" : "Manual";
    }
}

public static class VegasDate
{
    private static readonly TimeZoneInfo Pacific = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Pacific Standard Time" : "America/Los_Angeles");

    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Pacific));
}
