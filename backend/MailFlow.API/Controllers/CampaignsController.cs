using System.Security.Claims;
using Hangfire;
using MailFlow.DataAccess;
using MailFlow.Entities;
using MailFlow.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

public sealed record CampaignRequest(string Name, string Subject, string HtmlContent, int? ContactGroupId, DateTime? ScheduledAt, bool SaveAsDraft);

[ApiController, Authorize, Route("api/campaigns")]
public sealed class CampaignsController(MailFlowDbContext db, IBackgroundJobClient jobs) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await db.Campaigns.AsNoTracking().Where(x => x.UserId == UserId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id, x.Name, x.Subject, x.Status, x.ScheduledAt, x.StartedAt, x.CompletedAt, x.CreatedAt,
                RecipientCount = x.Recipients.Count,
                SentCount = x.Recipients.Count(r => r.Status == RecipientStatus.Sent),
                FailedCount = x.Recipients.Count(r => r.Status == RecipientStatus.Failed)
            }).ToListAsync(cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var campaign = await db.Campaigns.AsNoTracking().Where(x => x.Id == id && x.UserId == UserId)
            .Select(x => new
            {
                x.Id, x.Name, x.Subject, x.HtmlContent, x.Status, x.ScheduledAt, x.StartedAt, x.CompletedAt, x.CreatedAt,
                x.ContactGroupId, RecipientCount = x.ContactGroupId == null
                    ? db.Contacts.Count(c => c.UserId == UserId && c.IsActive && c.IsSubscribed)
                    : db.ContactGroupMembers.Count(m => m.ContactGroupId == x.ContactGroupId && m.Contact!.UserId == UserId && m.Contact.IsActive && m.Contact.IsSubscribed)
            }).SingleOrDefaultAsync(cancellationToken);
        return campaign is null ? NotFound() : Ok(campaign);
    }

    [HttpGet("{id:int}/recipients")]
    public async Task<IActionResult> Recipients(int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var owned = await db.Campaigns.AnyAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (!owned) return NotFound();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.CampaignRecipients.AsNoTracking().Where(x => x.CampaignId == id);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.ContactId, x.Email, x.Status, x.SentAt, x.ErrorMessage, x.RetryCount })
            .ToListAsync(cancellationToken);
        return Ok(new { items, total, page, pageSize });
    }

    [HttpGet("{id:int}/report")]
    public async Task<IActionResult> Report(int id, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken)
    {
        var owned = await db.Campaigns.AnyAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (!owned) return NotFound();
        var logs = db.EmailLogs.AsNoTracking().Where(x => x.CampaignId == id);
        if (from.HasValue) logs = logs.Where(x => x.SentAt >= from.Value);
        if (to.HasValue) logs = logs.Where(x => x.SentAt < to.Value.AddDays(1));
        var report = await logs.GroupBy(x => x.Status)
            .Select(group => new { status = group.Key, count = group.Count() })
            .ToListAsync(cancellationToken);
        return Ok(new { campaignId = id, from, to, results = report });
    }

    [HttpPost]
    public async Task<IActionResult> Create(CampaignRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.HtmlContent))
            return BadRequest(new { message = "Kampanya adı, konusu ve içeriği gereklidir." });
        if (request.ContactGroupId is int groupId &&
            !await db.ContactGroups.AnyAsync(x => x.Id == groupId && x.UserId == UserId, cancellationToken))
            return NotFound(new { message = "Alıcı grubu bulunamadı." });
        if (!request.SaveAsDraft && request.ScheduledAt is DateTime date && date <= DateTime.UtcNow)
            return BadRequest(new { message = "Zamanlanmış gönderim gelecekte olmalıdır." });
        if (!request.SaveAsDraft)
        {
            if (!await db.EmailAccounts.AnyAsync(x => x.UserId == UserId && x.IsActive && x.SmtpPasswordEncrypted != "", cancellationToken))
                return Conflict(new { message = "Gönderimden önce etkin bir SMTP hesabı yapılandırın." });
            var audience = db.Contacts.Where(x => x.UserId == UserId && x.IsActive && x.IsSubscribed);
            if (request.ContactGroupId is int audienceGroupId)
                audience = audience.Where(x => x.GroupMemberships.Any(m => m.ContactGroupId == audienceGroupId));
            if (!await audience.AnyAsync(cancellationToken))
                return Conflict(new { message = "Seçilen grupta gönderime uygun abone bulunamadı." });
        }

        var campaign = new Campaign
        {
            Name = request.Name.Trim(), Subject = request.Subject.Trim(), HtmlContent = request.HtmlContent,
            ContactGroupId = request.ContactGroupId, UserId = UserId,
            Status = request.SaveAsDraft ? CampaignStatus.Draft :
                request.ScheduledAt.HasValue ? CampaignStatus.Scheduled : CampaignStatus.Processing,
            ScheduledAt = request.SaveAsDraft ? null : request.ScheduledAt
        };
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(cancellationToken);
        if (!request.SaveAsDraft)
        {
            campaign.BackgroundJobId = request.ScheduledAt is DateTime scheduledAt
                ? jobs.Schedule<CampaignSender>(sender => sender.SendAsync(campaign.Id, CancellationToken.None), scheduledAt - DateTime.UtcNow)
                : jobs.Enqueue<CampaignSender>(sender => sender.SendAsync(campaign.Id, CancellationToken.None));
            await db.SaveChangesAsync(cancellationToken);
        }
        return CreatedAtAction(nameof(Get), new { id = campaign.Id }, new { campaign.Id, campaign.Name, campaign.Status, campaign.ScheduledAt });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, CampaignRequest request, CancellationToken cancellationToken)
    {
        var campaign = await db.Campaigns.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (campaign is null) return NotFound();
        if (campaign.Status != CampaignStatus.Draft)
            return Conflict(new { message = "Yalnızca taslak kampanyalar düzenlenebilir." });
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.HtmlContent))
            return BadRequest(new { message = "Kampanya adı, konusu ve içeriği gereklidir." });
        if (request.ContactGroupId is int groupId &&
            !await db.ContactGroups.AnyAsync(x => x.Id == groupId && x.UserId == UserId, cancellationToken))
            return NotFound(new { message = "Alıcı grubu bulunamadı." });
        campaign.Name = request.Name.Trim();
        campaign.Subject = request.Subject.Trim();
        campaign.HtmlContent = request.HtmlContent;
        campaign.ContactGroupId = request.ContactGroupId;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/start")]
    public async Task<IActionResult> Start(int id, CancellationToken cancellationToken)
    {
        var campaign = await db.Campaigns.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (campaign is null) return NotFound();
        if (campaign.Status != CampaignStatus.Draft)
            return Conflict(new { message = "Yalnızca taslak kampanyalar başlatılabilir." });
        if (!await db.EmailAccounts.AnyAsync(x => x.UserId == UserId && x.IsActive && x.SmtpPasswordEncrypted != "", cancellationToken))
            return Conflict(new { message = "Gönderimden önce etkin bir SMTP hesabı yapılandırın." });
        var audience = db.Contacts.Where(x => x.UserId == UserId && x.IsActive && x.IsSubscribed);
        if (campaign.ContactGroupId is int groupId)
            audience = audience.Where(x => x.GroupMemberships.Any(m => m.ContactGroupId == groupId));
        if (!await audience.AnyAsync(cancellationToken))
            return Conflict(new { message = "Seçilen grupta gönderime uygun abone bulunamadı." });

        campaign.Status = CampaignStatus.Processing;
        campaign.StartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        campaign.BackgroundJobId = jobs.Enqueue<CampaignSender>(sender => sender.SendAsync(campaign.Id, CancellationToken.None));
        await db.SaveChangesAsync(cancellationToken);
        return Accepted(new { campaign.Id, campaign.Status });
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        var campaign = await db.Campaigns.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (campaign is null) return NotFound();
        if (campaign.Status is not (CampaignStatus.Scheduled or CampaignStatus.Draft))
            return Conflict(new { message = "Yalnızca taslak veya zamanlanmış kampanyalar iptal edilebilir." });
        if (!string.IsNullOrWhiteSpace(campaign.BackgroundJobId))
            jobs.Delete(campaign.BackgroundJobId);
        campaign.Status = CampaignStatus.Cancelled;
        campaign.BackgroundJobId = null;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var campaign = await db.Campaigns.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (campaign is null) return NotFound();
        if (campaign.Status is not (CampaignStatus.Draft or CampaignStatus.Cancelled))
            return Conflict(new { message = "Yalnızca taslak veya iptal edilmiş kampanyalar silinebilir." });
        if (!string.IsNullOrWhiteSpace(campaign.BackgroundJobId))
            jobs.Delete(campaign.BackgroundJobId);
        db.Campaigns.Remove(campaign);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
