using System.Security.Cryptography;
using System.Text;
using MailFlow.DataAccess;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

public sealed record UnsubscribeRequest(string Token);

[ApiController, Route("api/unsubscribes")]
public sealed class UnsubscribesController(MailFlowDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Unsubscribe(UnsubscribeRequest request, CancellationToken cancellationToken)
    {
        if (request.Token.Length is < 32 or > 128) return BadRequest(new { message = "Abonelikten ayrılma bağlantısı geçersiz." });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Token)));
        var record = await db.Unsubscribes.SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (record is null) return NotFound(new { message = "Bağlantı geçersiz veya daha önce kullanılmış." });
        var contact = await db.Contacts.SingleOrDefaultAsync(x => x.UserId == record.UserId && x.Email == record.Email, cancellationToken);
        if (contact is not null) contact.IsSubscribed = false;
        db.Unsubscribes.Remove(record);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { message = "Abonelikten ayrılma işlemi tamamlandı." });
    }
}
