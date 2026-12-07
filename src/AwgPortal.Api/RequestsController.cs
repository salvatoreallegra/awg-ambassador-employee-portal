using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AwgPortal;

[ApiController, Authorize]
public abstract class PortalController(PortalDb db) : ControllerBase
{
    protected PortalDb Db { get; } = db;
    protected string EmployeeId => User.FindFirst("sub")!.Value;
    protected bool Management => User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Administrator);
    protected IActionResult Invalid(string message) => BadRequest(new { message });
    protected IActionResult Stale(string message) => Conflict(new { message });
    protected async Task<IActionResult> Save()
    {
        try { await Db.SaveChangesAsync(); return NoContent(); }
        catch (DbUpdateConcurrencyException) { return Stale("This record changed. Refresh and try again."); }
        catch (DbUpdateException error) when (error.InnerException is
            Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 1555 or 2067 })
        {
            return Stale("This action was already recorded. Refresh to see the current status.");
        }
    }

    protected async Task<IActionResult> Insert<T>(T record) where T : Record
    {
        Db.Add(record);
        await Db.SaveChangesAsync();
        return Ok(new { record.Id });
    }
}

[Route("api")]
public class RequestsController(PortalDb db) : PortalController(db)
{
    public record Dates(DateOnly Start, DateOnly End, [MaxLength(2000)] string? Reason);
    public record StatusInput([Required] string Status);
    public record ReceiptInput(Guid Version);
    public record Notice([Required] string EmployeeId, DateOnly Date,
        [Required, MaxLength(100)] string Category, [Required, MaxLength(4000)] string Description,
        [Required, MaxLength(4000)] string CorrectiveAction, [Required] string Warning);
    public record MessageInput([Required, MaxLength(4000)] string Message);
    public record TicketInput([Required] string Category, [Required, MaxLength(4000)] string Description);
    public record ReplyInput([Required] string Status, [Required, MaxLength(4000)] string Message);

    [HttpGet("time-off")]
    public async Task<IActionResult> TimeOffList() => Ok(await Db.TimeOff.AsNoTracking()
        .Where(x => Management || x.EmployeeId == EmployeeId).OrderByDescending(x => x.CreatedAt).ToListAsync());

    [HttpGet("time-off/calendar"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Calendar(DateOnly start, DateOnly end)
    {
        if (start == default || end < start) return Invalid("Enter a valid date range.");
        return Ok(await Db.TimeOff.AsNoTracking().Where(x => x.End >= start && x.Start <= end &&
            (x.Status == "Pending" || x.Status == "Approved"))
            .OrderBy(x => x.Start).Select(x => new { x.Id, x.EmployeeId, x.Start, x.End, x.Status }).ToListAsync());
    }

    [HttpPost("time-off")]
    public Task<IActionResult> CreateTimeOff(Dates input) => input.Start == default || input.End < input.Start
        ? Task.FromResult(Invalid("Enter a valid date range."))
        : Insert(new TimeOff { EmployeeId = EmployeeId, Start = input.Start, End = input.End, Reason = input.Reason });

    [HttpPost("time-off/{id:int}/status")]
    public async Task<IActionResult> TimeOffStatus(int id, StatusInput input)
    {
        if (input.Status is not ("Cancelled" or "Approved" or "Denied")) return Invalid("Choose a valid status.");
        if (input.Status != "Cancelled" && !Management) return Forbid();
        var item = await Db.TimeOff.FindAsync(id);
        if (item is null || (input.Status == "Cancelled" && item.EmployeeId != EmployeeId)) return NotFound();
        if (item.Status != "Pending") return Stale("Only pending requests can change status.");
        item.Status = input.Status;
        return await Save();
    }

    [HttpGet("incidents")]
    public async Task<IActionResult> Incidents()
    {
        var query = Db.Incidents.AsNoTracking().OrderByDescending(x => x.Date);
        if (Management) return Ok(await query.Include(x => x.Audit.OrderBy(a => a.At)).ToListAsync());
        return Ok(await query.Where(x => x.EmployeeId == EmployeeId && x.Status == "Issued")
            .Select(x => new { x.Id, x.EmployeeId, x.Date, x.Category, x.Description, x.CorrectiveAction,
                x.Warning, x.Status, x.AcknowledgedAt, x.EmployeeResponse, x.Version }).ToListAsync());
    }

    [HttpPost("incidents"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> CreateIncident(Notice input)
    {
        if (!ValidNotice(input) || !await Db.Users.AnyAsync(x => x.Id == input.EmployeeId))
            return Invalid("Enter an existing employee, incident date and warning level.");
        var item = new Incident { EmployeeId = input.EmployeeId };
        ApplyNotice(item, input);
        AddAudit(item, "Created");
        return await Insert(item);
    }

    [HttpPut("incidents/{id:int}"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> EditIncident(int id, Notice input)
    {
        var item = await Db.Incidents.FindAsync(id);
        if (item is null) return NotFound();
        if (!ValidNotice(input) || item.EmployeeId != input.EmployeeId)
            return Invalid("Provide a valid incident date and warning level, and retain the assigned employee.");
        ApplyNotice(item, input);
        if (item.Status == "Issued") item.AcknowledgedAt = null;
        AddAudit(item, "Edited");
        return await Save();
    }

    [HttpPost("incidents/{id:int}/issue"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Issue(int id)
    {
        var item = await Db.Incidents.FindAsync(id);
        if (item is null) return NotFound();
        if (item.Status != "Draft") return Stale("Only a draft can be issued.");
        item.Status = "Issued";
        AddAudit(item, "Issued");
        return await Save();
    }

    [HttpPost("incidents/{id:int}/acknowledge")]
    public async Task<IActionResult> Acknowledge(int id, ReceiptInput input)
    {
        var item = await OwnIssued(id);
        if (item is null) return NotFound();
        if (item.AcknowledgedAt is not null) return NoContent();
        if (item.Version != input.Version) return Stale("This notice changed. Refresh and review the current notice.");
        item.AcknowledgedAt = DateTime.UtcNow;
        AddAudit(item, "Receipt acknowledged");
        return await Save();
    }

    [HttpPost("incidents/{id:int}/response")]
    public async Task<IActionResult> Respond(int id, MessageInput input)
    {
        var item = await OwnIssued(id);
        if (item is null) return NotFound();
        item.EmployeeResponse = input.Message.Trim();
        AddAudit(item, "Employee response saved");
        return await Save();
    }

    [HttpGet("tickets/{module}")]
    public async Task<IActionResult> Tickets(string module)
    {
        if (!ValidModule(module)) return NotFound();
        return Ok(await Db.Tickets.AsNoTracking().Where(x => x.Module == module && (Management || x.EmployeeId == EmployeeId))
            .Include(x => x.Replies.OrderBy(r => r.At)).OrderByDescending(x => x.CreatedAt).ToListAsync());
    }

    [HttpPost("tickets/{module}")]
    public Task<IActionResult> CreateTicket(string module, TicketInput input)
    {
        if (!ValidModule(module)) return Task.FromResult<IActionResult>(NotFound());
        var valid = module == "payroll"
            ? input.Category is "Missing hours" or "Incorrect pay" or "Missing gratuities" or "Other"
            : input.Category is "Suggestion" or "Operational concern";
        return valid ? Insert(new Ticket { EmployeeId = EmployeeId, Module = module, Category = input.Category,
            Description = input.Description.Trim() }) : Task.FromResult(Invalid("Choose a valid category."));
    }

    [HttpPost("tickets/{module}/{id:int}/reply"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Reply(string module, int id, ReplyInput input)
    {
        if (!ValidModule(module)) return NotFound();
        if (input.Status is not ("Open" or "In progress" or "Resolved")) return Invalid("Choose a valid status.");
        var ticket = await Db.Tickets.Include(x => x.Replies).SingleOrDefaultAsync(x => x.Id == id && x.Module == module);
        if (ticket is null) return NotFound();
        ticket.Status = input.Status;
        ticket.Version = Guid.NewGuid();
        ticket.Replies.Add(new TicketReply { Author = User.Identity!.Name!, Message = input.Message.Trim() });
        return await Save();
    }

    private static bool ValidModule(string module) => module is "payroll" or "suggestions";
    private static bool ValidNotice(Notice input) => input.Date != default &&
        input.Warning is "Verbal warning" or "Written warning" or "Final warning";
    private Task<Incident?> OwnIssued(int id) => Db.Incidents.SingleOrDefaultAsync(
        x => x.Id == id && x.EmployeeId == EmployeeId && x.Status == "Issued");

    private static void ApplyNotice(Incident item, Notice input)
    {
        item.Date = input.Date;
        item.Category = input.Category.Trim();
        item.Description = input.Description.Trim();
        item.CorrectiveAction = input.CorrectiveAction.Trim();
        item.Warning = input.Warning;
    }

    private void AddAudit(Incident item, string action)
    {
        item.Version = Guid.NewGuid();
        item.Audit.Add(new IncidentAudit { ActorId = EmployeeId, Action = action,
            Snapshot = JsonSerializer.Serialize(new { item.EmployeeId, item.Date, item.Category, item.Description,
                item.CorrectiveAction, item.Warning, item.Status, item.AcknowledgedAt, item.EmployeeResponse }) });
    }
}
