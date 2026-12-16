using MailFlow.Entities;
using Microsoft.EntityFrameworkCore;

namespace MailFlow.DataAccess;

public sealed class MailFlowDbContext(DbContextOptions<MailFlowDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<ContactGroup> ContactGroups => Set<ContactGroup>();
    public DbSet<ContactGroupMember> ContactGroupMembers => Set<ContactGroupMember>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<CampaignRecipient> CampaignRecipients => Set<CampaignRecipient>();
    public DbSet<EmailAccount> EmailAccounts => Set<EmailAccount>();
    public DbSet<EmailLog> EmailLogs => Set<EmailLog>();
    public DbSet<Unsubscribe> Unsubscribes => Set<Unsubscribe>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>().HasIndex(x => x.Email).IsUnique();
        model.Entity<User>().Property(x => x.Email).HasMaxLength(320);
        model.Entity<Contact>().HasIndex(x => new { x.UserId, x.Email }).IsUnique();
        model.Entity<Contact>().Property(x => x.Email).HasMaxLength(320);
        model.Entity<ContactGroup>().HasIndex(x => new { x.UserId, x.Name }).IsUnique();
        model.Entity<ContactGroupMember>().HasKey(x => new { x.ContactGroupId, x.ContactId });
        model.Entity<Campaign>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<CampaignRecipient>().HasIndex(x => new { x.CampaignId, x.ContactId }).IsUnique();
        model.Entity<EmailAccount>().HasIndex(x => x.UserId).IsUnique();
        model.Entity<Unsubscribe>().HasIndex(x => new { x.UserId, x.Email });
        model.Entity<Unsubscribe>().HasIndex(x => x.TokenHash).IsUnique();
        model.Entity<ContactGroupMember>().HasOne(x => x.ContactGroup).WithMany(x => x.Members).HasForeignKey(x => x.ContactGroupId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<ContactGroupMember>().HasOne(x => x.Contact).WithMany(x => x.GroupMemberships).HasForeignKey(x => x.ContactId).OnDelete(DeleteBehavior.NoAction);
        model.Entity<Campaign>().HasOne(x => x.ContactGroup).WithMany().HasForeignKey(x => x.ContactGroupId).OnDelete(DeleteBehavior.NoAction);
        model.Entity<CampaignRecipient>().HasOne(x => x.Campaign).WithMany(x => x.Recipients).HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<CampaignRecipient>().HasOne(x => x.Contact).WithMany().HasForeignKey(x => x.ContactId).OnDelete(DeleteBehavior.NoAction);
    }
}
