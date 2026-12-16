using System.Security.Claims;
using MailFlow.DataAccess;
using MailFlow.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

[ApiController, Authorize, Route("api/dashboard")]
public sealed class DashboardController(MailFlowDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var contacts = db.Contacts.Where(x => x.UserId == userId);
        var campaigns = db.Campaigns.Where(x => x.UserId == userId);
        var logs = db.EmailLogs.Where(x => x.Campaign!.UserId == userId);
        if (from.HasValue) logs = logs.Where(x => x.SentAt >= from.Value);
        if (to.HasValue) logs = logs.Where(x => x.SentAt < to.Value.AddDays(1));
        var values = new
        {
            TotalContacts = await contacts.CountAsync(cancellationToken),
            ActiveSubscribers = await contacts.CountAsync(x => x.IsActive && x.IsSubscribed, cancellationToken),
            TotalCampaigns = await campaigns.CountAsync(cancellationToken),
            ScheduledCampaigns = await campaigns.CountAsync(x => x.Status == CampaignStatus.Scheduled, cancellationToken),
            DraftCampaigns = await campaigns.CountAsync(x => x.Status == CampaignStatus.Draft, cancellationToken),
            Sent = await logs.CountAsync(x => x.Status == "Sent", cancellationToken),
            Failed = await logs.CountAsync(x => x.Status == "Failed", cancellationToken),
            RecentCampaigns = await campaigns.OrderByDescending(x => x.CreatedAt).Take(5)
                .Select(x => new { x.Id, x.Name, x.Status, x.CreatedAt, RecipientCount = x.Recipients.Count })
                .ToListAsync(cancellationToken)
        };
        return Ok(values);
    }
}
