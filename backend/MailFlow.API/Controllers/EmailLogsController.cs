using System.Security.Claims;
using MailFlow.DataAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

[ApiController, Authorize, Route("api/email-logs")]
public sealed class EmailLogsController(MailFlowDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? campaignId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.EmailLogs.AsNoTracking().Where(x => x.Campaign!.UserId == userId);
        if (campaignId.HasValue) query = query.Where(x => x.CampaignId == campaignId.Value);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.SentAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.CampaignId, CampaignName = x.Campaign!.Name, x.RecipientEmail, x.Status, x.ErrorMessage, x.SentAt })
            .ToListAsync(cancellationToken);
        return Ok(new { items, total, page, pageSize });
    }
}
