using System.Security.Claims;
using Ganss.Xss;
using MailFlow.DataAccess;
using MailFlow.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.API.Controllers;

public sealed record EmailTemplateRequest(string Name, string Subject, string HtmlContent);

[ApiController, Authorize, Route("api/email-templates")]
public sealed class EmailTemplatesController(MailFlowDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static readonly HtmlSanitizer Sanitizer = new();

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await db.EmailTemplates.AsNoTracking().Where(x => x.UserId == UserId)
            .OrderByDescending(x => x.CreatedAt).Select(x => new { x.Id, x.Name, x.Subject, x.HtmlContent, x.CreatedAt })
            .ToListAsync(cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Create(EmailTemplateRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.HtmlContent))
            return BadRequest(new { message = "Şablon adı, konusu ve içeriği gereklidir." });
        var template = new EmailTemplate
        {
            Name = request.Name.Trim(), Subject = request.Subject.Trim(),
            HtmlContent = Sanitizer.Sanitize(request.HtmlContent), UserId = UserId
        };
        db.EmailTemplates.Add(template);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(List), new { id = template.Id }, new { template.Id, template.Name, template.Subject, template.HtmlContent });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, EmailTemplateRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.HtmlContent))
            return BadRequest(new { message = "Şablon adı, konusu ve içeriği gereklidir." });
        var template = await db.EmailTemplates.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (template is null) return NotFound();
        template.Name = request.Name.Trim();
        template.Subject = request.Subject.Trim();
        template.HtmlContent = Sanitizer.Sanitize(request.HtmlContent);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.SingleOrDefaultAsync(x => x.Id == id && x.UserId == UserId, cancellationToken);
        if (template is null) return NotFound();
        db.EmailTemplates.Remove(template);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
