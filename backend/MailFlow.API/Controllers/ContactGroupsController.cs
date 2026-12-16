using System.Security.Claims;
using MailFlow.DataAccess;
using MailFlow.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

public sealed record GroupRequest(string Name, string? Description);

[ApiController, Authorize, Route("api/contact-groups")]
public sealed class ContactGroupsController(MailFlowDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await db.ContactGroups.AsNoTracking().Where(x => x.UserId == UserId)
            .Select(x => new { x.Id, x.Name, x.Description, MemberCount = x.Members.Count, x.CreatedAt })
            .OrderBy(x => x.Name).ToListAsync(cancellationToken));

    [HttpGet("{id:int}/contacts")]
    public async Task<IActionResult> Contacts(int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!await db.ContactGroups.AnyAsync(x => x.Id == id && x.UserId == UserId, cancellationToken))
            return NotFound();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.ContactGroupMembers.AsNoTracking()
            .Where(x => x.ContactGroupId == id && x.Contact!.UserId == UserId)
            .Select(x => x.Contact!);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.IsActive, x.IsSubscribed })
            .ToListAsync(cancellationToken);
        return Ok(new { items, total, page, pageSize });
    }

    [HttpPost]
    public async Task<IActionResult> Create(GroupRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return BadRequest(new { message = "Grup adı gereklidir." });
        if (await db.ContactGroups.AnyAsync(x => x.UserId == UserId && x.Name == request.Name.Trim(), cancellationToken))
            return Conflict(new { message = "Bu grup adı zaten kullanılıyor." });
        var group = new ContactGroup { Name = request.Name.Trim(), Description = request.Description?.Trim(), UserId = UserId };
        db.ContactGroups.Add(group);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(List), new { id = group.Id }, new { group.Id, group.Name, group.Description });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, GroupRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return BadRequest(new { message = "Grup adı gereklidir." });
        var group = await db.ContactGroups.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (group is null) return NotFound();
        if (await db.ContactGroups.AnyAsync(x => x.UserId == UserId && x.Id != id && x.Name == request.Name.Trim(), cancellationToken))
            return Conflict(new { message = "Bu grup adı zaten kullanılıyor." });
        group.Name = request.Name.Trim();
        group.Description = request.Description?.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var group = await db.ContactGroups.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (group is null) return NotFound();
        if (await db.Campaigns.AnyAsync(x => x.ContactGroupId == id &&
                (x.Status == CampaignStatus.Draft || x.Status == CampaignStatus.Scheduled || x.Status == CampaignStatus.Processing), cancellationToken))
            return Conflict(new { message = "Taslak, zamanlanmış veya çalışan kampanyalarda kullanılan grup silinemez." });
        await db.Campaigns.Where(x => x.UserId == UserId && x.ContactGroupId == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ContactGroupId, (int?)null), cancellationToken);
        db.ContactGroups.Remove(group);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/members/{contactId:int}")]
    public async Task<IActionResult> AddMember(int id, int contactId, CancellationToken cancellationToken)
    {
        var group = await db.ContactGroups.AnyAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        var contact = await db.Contacts.AnyAsync(x => x.Id == contactId && x.UserId == UserId, cancellationToken);
        if (!group || !contact) return NotFound();
        if (!await db.ContactGroupMembers.AnyAsync(x => x.ContactGroupId == id && x.ContactId == contactId, cancellationToken))
        {
            db.ContactGroupMembers.Add(new ContactGroupMember { ContactGroupId = id, ContactId = contactId });
            await db.SaveChangesAsync(cancellationToken);
        }
        return NoContent();
    }

    [HttpDelete("{id:int}/members/{contactId:int}")]
    public async Task<IActionResult> RemoveMember(int id, int contactId, CancellationToken cancellationToken)
    {
        var membership = await db.ContactGroupMembers
            .Include(x => x.ContactGroup).SingleOrDefaultAsync(x => x.ContactGroupId == id && x.ContactId == contactId && x.ContactGroup!.UserId == UserId, cancellationToken);
        if (membership is null) return NotFound();
        db.ContactGroupMembers.Remove(membership);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
