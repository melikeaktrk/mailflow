using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MailFlow.DataAccess;
using MailFlow.Entities;
using MailFlow.Business.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace MailFlow.API.Controllers;

public sealed record RegisterRequest(string FullName, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(MailFlowDbContext db, IConfiguration configuration, IPasswordHashService passwordHashService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || !IsEmail(request.Email) || request.Password.Length < 10)
            return BadRequest(new { message = "Ad, geçerli e-posta ve en az 10 karakterli parola gereklidir." });
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(x => x.Email == email, cancellationToken))
            return Conflict(new { message = "Bu e-posta adresi zaten kayıtlı." });

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = passwordHashService.Hash(request.Password)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(CreateSession(user));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email && x.IsActive, cancellationToken);
        if (user is null || !passwordHashService.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new { message = "E-posta veya parola hatalı." });
        return Ok(CreateSession(user));
    }

    [Microsoft.AspNetCore.Authorization.Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var user = await db.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => new { x.Id, x.FullName, x.Email, x.CreatedAt }).SingleOrDefaultAsync(cancellationToken);
        return user is null ? Unauthorized() : Ok(user);
    }

    [Authorize]
    [HttpPut("me")]
    public async Task<IActionResult> UpdateProfile(ProfileRequest request, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.FullName) || !IsEmail(request.Email))
            return BadRequest(new { message = "Ad ve geçerli bir e-posta adresi gereklidir." });
        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null) return Unauthorized();
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(x => x.Id != userId && x.Email == email, cancellationToken))
            return Conflict(new { message = "Bu e-posta adresi başka bir hesapta kullanılıyor." });
        user.FullName = request.FullName.Trim();
        user.Email = email;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { user.Id, user.FullName, user.Email, user.CreatedAt });
    }

    [HttpPost("logout")]
    public IActionResult Logout()
    {
        Response.Cookies.Delete("mailflow_dashboard", new CookieOptions
        {
            Path = "/hangfire",
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = Request.IsHttps
        });
        return NoContent();
    }

    private object CreateSession(User user)
    {
        var issuer = configuration["Jwt:Issuer"] ?? "MailFlow";
        var audience = configuration["Jwt:Audience"] ?? "MailFlow";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTime.UtcNow.AddHours(8);
        var token = new JwtSecurityToken(issuer, audience,
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Email, user.Email)],
            expires: expiresAt, signingCredentials: credentials);
        var tokenValue = new JwtSecurityTokenHandler().WriteToken(token);
        Response.Cookies.Append("mailflow_dashboard", tokenValue, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/hangfire",
            Expires = expiresAt
        });
        return new { token = tokenValue, expiresAt, user = new { user.Id, user.FullName, user.Email } };
    }

    public sealed record ProfileRequest(string FullName, string Email);

    private static bool IsEmail(string value) =>
        !string.IsNullOrWhiteSpace(value) && System.Net.Mail.MailAddress.TryCreate(value, out var address) &&
        string.Equals(address.Address, value.Trim(), StringComparison.OrdinalIgnoreCase);
}
