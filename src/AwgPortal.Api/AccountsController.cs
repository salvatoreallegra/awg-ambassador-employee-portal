using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AwgPortal;

public static class AccountStatus
{
    // Reserved Identity lockout dates distinguish administrative actions
    // from ordinary temporary lockouts without changing the existing schema.
    public static readonly DateTimeOffset Deactivated = DateTimeOffset.MaxValue;
    public static readonly DateTimeOffset Deleted = DateTimeOffset.MaxValue.AddDays(-1);

    public static bool IsActive(Employee employee) =>
        employee.LockoutEnd != Deactivated && employee.LockoutEnd != Deleted;

    public static bool IsDeleted(Employee employee) => employee.LockoutEnd == Deleted;
}

[ApiController, Route("api/accounts"), Authorize(Roles = Roles.Administrator)]
public class AccountsController(UserManager<Employee> users, PortalDb db) : ControllerBase
{
    public record AccountRoleInput([Required] string Role);
    public record AccountStatusInput([Required] bool? Active);

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var employees = await db.Users.AsNoTracking()
            .OrderBy(x => x.DisplayName).ThenBy(x => x.Email).ToListAsync();
        var assignments = await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            select new { assignment.UserId, role.Name }).ToListAsync();
        var rolesByUser = assignments.ToLookup(x => x.UserId, x => x.Name);
        return Ok(employees.Where(x => !AccountStatus.IsDeleted(x)).Select(x => new
        {
            x.Id, x.DisplayName, x.Department, x.Email,
            Roles = rolesByUser[x.Id],
            Active = AccountStatus.IsActive(x)
        }));
    }

    [HttpPut("{id}/role")]
    public Task<IActionResult> SetRole(string id, AccountRoleInput input)
    {
        if (input.Role is not (Roles.Employee or Roles.Manager or Roles.Administrator))
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Choose a valid role." }));
        return Change(id, removesAdministrator: input.Role != Roles.Administrator, async employee =>
        {
            var roles = await users.GetRolesAsync(employee);
            var removed = await users.RemoveFromRolesAsync(employee, roles.Where(role => role != input.Role));
            if (!removed.Succeeded) return removed;
            if (roles.Contains(input.Role)) return IdentityResult.Success;
            return await users.AddToRoleAsync(employee, input.Role);
        });
    }

    [HttpPut("{id}/status")]
    public Task<IActionResult> SetStatus(string id, AccountStatusInput input) =>
        Change(id, removesAdministrator: input.Active == false, async employee =>
        {
            if (AccountStatus.IsActive(employee) == input.Active) return IdentityResult.Success;
            return await users.SetLockoutEndDateAsync(employee, input.Active == true ? null : AccountStatus.Deactivated);
        });

    [HttpDelete("{id}")]
    public Task<IActionResult> Delete(string id) =>
        Change(id, removesAdministrator: true, async employee =>
        {
            var removed = await users.RemoveFromRolesAsync(employee, await users.GetRolesAsync(employee));
            if (!removed.Succeeded) return removed;
            employee.PasswordHash = null;
            return await users.SetLockoutEndDateAsync(employee, AccountStatus.Deleted);
        });

    private async Task<IActionResult> Change(string id, bool removesAdministrator,
        Func<Employee, Task<IdentityResult>> update)
    {
        if (User.FindFirst("sub")?.Value == id)
            return Conflict(new { message = "Ask another administrator to manage your account." });

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var employee = await users.FindByIdAsync(id);
        if (employee is null || AccountStatus.IsDeleted(employee)) return NotFound();

        if (removesAdministrator && AccountStatus.IsActive(employee) &&
            await users.IsInRoleAsync(employee, Roles.Administrator))
        {
            var administrators = await users.GetUsersInRoleAsync(Roles.Administrator);
            if (!administrators.Any(x => x.Id != id && AccountStatus.IsActive(x)))
                return Conflict(new { message = "The portal needs at least one active administrator." });
        }

        var result = await update(employee);
        if (result.Succeeded) result = await users.UpdateSecurityStampAsync(employee);
        if (!result.Succeeded)
            return Conflict(new { message = string.Join(" ", result.Errors.Select(x => x.Description)) });
        await transaction.CommitAsync();
        return NoContent();
    }
}