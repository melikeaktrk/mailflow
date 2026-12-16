using System.Globalization;
using System.Security.Claims;
using CsvHelper;
using CsvHelper.Configuration;
using MailFlow.DataAccess;
using MailFlow.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

public sealed record ContactRequest(string FirstName, string LastName, string Email, bool IsActive, bool IsSubscribed);

[ApiController, Authorize, Route("api/contacts")]
public sealed class ContactsController(MailFlowDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.Contacts.AsNoTracking().Where(x => x.UserId == UserId);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(x => x.Email.Contains(q) || x.FirstName.Contains(q) || x.LastName.Contains(q));
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.IsActive, x.IsSubscribed, x.CreatedAt }).ToListAsync(cancellationToken);
        return Ok(new { items, total, page, pageSize });
    }

    [HttpPost]
    public async Task<IActionResult> Create(ContactRequest request, CancellationToken cancellationToken)
    {
        if (!ValidEmail(request.Email) || string.IsNullOrWhiteSpace(request.FirstName))
            return BadRequest(new { message = "Geçerli e-posta ve ad gereklidir." });
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Contacts.AnyAsync(x => x.UserId == UserId && x.Email == email, cancellationToken))
            return Conflict(new { message = "Bu e-posta zaten kişi listenizde bulunuyor." });
        var contact = new Contact
        {
            FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(),
            Email = email, IsActive = request.IsActive, IsSubscribed = request.IsSubscribed, UserId = UserId
        };
        db.Contacts.Add(contact);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(List), new { id = contact.Id }, contact);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ContactRequest request, CancellationToken cancellationToken)
    {
        if (!ValidEmail(request.Email) || string.IsNullOrWhiteSpace(request.FirstName))
            return BadRequest(new { message = "Geçerli e-posta ve ad gereklidir." });
        var contact = await db.Contacts.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (contact is null) return NotFound();
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Contacts.AnyAsync(x => x.UserId == UserId && x.Id != id && x.Email == email, cancellationToken))
            return Conflict(new { message = "Bu e-posta zaten kişi listenizde bulunuyor." });
        contact.FirstName = request.FirstName.Trim();
        contact.LastName = request.LastName.Trim();
        contact.Email = email;
        contact.IsActive = request.IsActive;
        contact.IsSubscribed = request.IsSubscribed;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (contact is null) return NotFound();
        await db.CampaignRecipients.Where(x => x.ContactId == contact.Id).ExecuteDeleteAsync(cancellationToken);
        await db.ContactGroupMembers.Where(x => x.ContactId == contact.Id).ExecuteDeleteAsync(cancellationToken);
        db.Contacts.Remove(contact);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(CancellationToken cancellationToken)
    {
        var contacts = await db.Contacts.AsNoTracking().Where(x => x.UserId == UserId)
            .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(cancellationToken);
        var rows = new List<string> { "FirstName,LastName,Email,IsActive,IsSubscribed" };
        rows.AddRange(contacts.Select(x => string.Join(",", new[] { x.FirstName, x.LastName, x.Email }
            .Select(value => $"\"{value.Replace("\"", "\"\"")}\"").Concat([x.IsActive.ToString(CultureInfo.InvariantCulture), x.IsSubscribed.ToString(CultureInfo.InvariantCulture)]))));
        return File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, rows))).ToArray(), "text/csv", "contacts.csv");
    }

    [HttpPost("import")]
    [RequestSizeLimit(5_000_000)]
    public async Task<IActionResult> Import([FromForm] IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length is <= 0 or > 5_000_000 || !Path.GetExtension(file.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "5 MB'dan küçük bir CSV dosyası yükleyin." });

        var rows = new List<(string FirstName, string LastName, string Email, int Number)>();
        try
        {
            using var reader = new StreamReader(file.OpenReadStream());
            using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                PrepareHeaderForMatch = args => args.Header.Trim().ToLowerInvariant()
            });
            if (!await csv.ReadAsync() || !csv.ReadHeader())
                return BadRequest(new { message = "CSV dosyası boş veya başlık satırı eksik." });
            var headers = csv.HeaderRecord?.Select(x => x.Trim().ToLowerInvariant()).ToHashSet() ?? [];
            if (!headers.Contains("firstname") || !headers.Contains("lastname") || !headers.Contains("email"))
                return BadRequest(new { message = "CSV başlıkları FirstName, LastName ve Email olmalıdır." });

            var rowNumber = 1;
            while (await csv.ReadAsync())
            {
                if (rows.Count >= 5000) return BadRequest(new { message = "Tek seferde en fazla 5.000 kişi içe aktarılabilir." });
                rowNumber++;
                rows.Add((csv.GetField("FirstName")?.Trim() ?? "", csv.GetField("LastName")?.Trim() ?? "",
                    csv.GetField("Email")?.Trim().ToLowerInvariant() ?? "", rowNumber));
            }
        }
        catch (CsvHelperException)
        {
            return BadRequest(new { message = "CSV dosyası okunamadı. Alanları geçerli CSV biçiminde düzenleyin." });
        }

        var existingEmails = await db.Contacts.Where(x => x.UserId == UserId).Select(x => x.Email)
            .ToListAsync(cancellationToken);
        var existing = existingEmails.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var accepted = new List<Contact>();
        var rejectedRows = new List<int>();
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.FirstName) || !ValidEmail(row.Email) || !existing.Add(row.Email))
            {
                if (rejectedRows.Count < 20) rejectedRows.Add(row.Number);
                continue;
            }
            accepted.Add(new Contact
            {
                FirstName = row.FirstName, LastName = row.LastName, Email = row.Email, UserId = UserId
            });
        }
        db.Contacts.AddRange(accepted);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { imported = accepted.Count, rejected = rows.Count - accepted.Count, rejectedRows });
    }

    private static bool ValidEmail(string value) =>
        System.Net.Mail.MailAddress.TryCreate(value, out var address) &&
        string.Equals(address.Address, value.Trim(), StringComparison.OrdinalIgnoreCase);
}
