namespace MailFlow.Entities;

public enum CampaignStatus { Draft, Scheduled, Processing, Completed, Failed, Cancelled }
public enum RecipientStatus { Pending, Sent, Failed, Skipped }

public sealed class User
{
    public int Id { get; set; }
    public required string FullName { get; set; }
    public required string Email { get; set; }
    public required string PasswordHash { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
    public ICollection<Contact> Contacts { get; set; } = [];
    public ICollection<ContactGroup> ContactGroups { get; set; } = [];
    public ICollection<EmailTemplate> EmailTemplates { get; set; } = [];
    public ICollection<Campaign> Campaigns { get; set; } = [];
    public ICollection<EmailAccount> EmailAccounts { get; set; } = [];
}

public sealed class Contact
{
    public int Id { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsSubscribed { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public User? User { get; set; }
    public ICollection<ContactGroupMember> GroupMemberships { get; set; } = [];
}

public sealed class ContactGroup
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public User? User { get; set; }
    public ICollection<ContactGroupMember> Members { get; set; } = [];
}

public sealed class ContactGroupMember
{
    public int ContactGroupId { get; set; }
    public ContactGroup? ContactGroup { get; set; }
    public int ContactId { get; set; }
    public Contact? Contact { get; set; }
}

public sealed class EmailTemplate
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Subject { get; set; }
    public required string HtmlContent { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public User? User { get; set; }
}

public sealed class Campaign
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Subject { get; set; }
    public required string HtmlContent { get; set; }
    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;
    public DateTime? ScheduledAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public User? User { get; set; }
    public int? ContactGroupId { get; set; }
    public ContactGroup? ContactGroup { get; set; }
    public string? BackgroundJobId { get; set; }
    public ICollection<CampaignRecipient> Recipients { get; set; } = [];
}

public sealed class CampaignRecipient
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }
    public int ContactId { get; set; }
    public Contact? Contact { get; set; }
    public required string Email { get; set; }
    public RecipientStatus Status { get; set; } = RecipientStatus.Pending;
    public DateTime? SentAt { get; set; }
    public string? ErrorMessage { get; set; }
    public int RetryCount { get; set; }
}

public sealed class EmailAccount
{
    public int Id { get; set; }
    public required string SenderName { get; set; }
    public required string SenderEmail { get; set; }
    public required string SmtpHost { get; set; }
    public int SmtpPort { get; set; }
    public required string SmtpUsername { get; set; }
    public required string SmtpPasswordEncrypted { get; set; }
    public bool EnableSsl { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public int UserId { get; set; }
    public User? User { get; set; }
}

public sealed class EmailLog
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }
    public int ContactId { get; set; }
    public required string RecipientEmail { get; set; }
    public required string Status { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

public sealed class Unsubscribe
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public int UserId { get; set; }
    public DateTime UnsubscribedAt { get; set; } = DateTime.UtcNow;
    public required string TokenHash { get; set; }
}
