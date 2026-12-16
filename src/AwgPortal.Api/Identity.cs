using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AwgPortal;

public class TokenIssuer(string key)
{
    private const string Issuer = "AwgPortal";
    private const string Audience = "AwgPortalClient";

    public static TokenValidationParameters Validation(string key) => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = SigningKey(key),
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "name",
        RoleClaimType = "role"
    };

    private static SymmetricSecurityKey SigningKey(string key) => new(Encoding.UTF8.GetBytes(key));

    public string Issue(Employee employee, IEnumerable<string> roles, DateTime expires)
    {
        var claims = new List<Claim> { new("sub", employee.Id), new("name", employee.DisplayName), new("stamp", employee.SecurityStamp!) };
        claims.AddRange(roles.Select(role => new Claim("role", role)));
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(Issuer, Audience, claims,
            expires: expires, signingCredentials: new SigningCredentials(SigningKey(key), SecurityAlgorithms.HmacSha256)));
    }
}

[ApiController, Route("api"), Authorize]
public class IdentityController(UserManager<Employee> users, SignInManager<Employee> signIn, TokenIssuer tokens) : ControllerBase
{
    public record LoginInput([EmailAddress, MaxLength(254)] string Email, [Required, MaxLength(200)] string Password);
    public record AccountInput([EmailAddress, MaxLength(254)] string Email,
        [Required, MaxLength(100)] string DisplayName, [Required, MaxLength(100)] string Department,
        [Required, MaxLength(200)] string Password, [Required] string Role);

    [HttpPost("auth/login"), AllowAnonymous, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        var employee = await users.FindByEmailAsync(input.Email.Trim());
        if (employee is null || !AccountStatus.IsActive(employee) || !(await signIn.CheckPasswordSignInAsync(employee, input.Password, true)).Succeeded)
            return Unauthorized(new { message = "Invalid email or password." });
        var roles = await users.GetRolesAsync(employee);
        var expires = DateTime.UtcNow.AddHours(1);
        return Ok(new { token = tokens.Issue(employee, roles, expires), expires, user = new { employee.Id, employee.DisplayName, roles } });
    }

    [HttpGet("directory")]
    public async Task<IActionResult> Directory() => Ok(await users.Users.Where(x => x.LockoutEnd != AccountStatus.Deleted).OrderBy(x => x.Department).ThenBy(x => x.DisplayName)
        .Select(x => new { x.Id, x.DisplayName, x.Email, x.Department }).ToListAsync());

    [HttpPost("accounts"), Authorize(Roles = Roles.Administrator)]
    public async Task<IActionResult> Create(AccountInput input, PortalDb db)
    {
        if (input.Role is not (Roles.Employee or Roles.Manager or Roles.Administrator)) return BadRequest("Choose a valid role.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var employee = new Employee
        {
            UserName = input.Email.Trim(),
            Email = input.Email.Trim(),
            DisplayName = input.DisplayName.Trim(),
            Department = input.Department.Trim()
        };
        var result = await users.CreateAsync(employee, input.Password);
        if (result.Succeeded) result = await users.AddToRoleAsync(employee, input.Role);
        if (!result.Succeeded) return BadRequest(new { message = string.Join(" ", result.Errors.Select(e => e.Description)) });
        await transaction.CommitAsync();
        return Ok(new { employee.Id, employee.DisplayName, employee.Email, employee.Department });
    }
}
