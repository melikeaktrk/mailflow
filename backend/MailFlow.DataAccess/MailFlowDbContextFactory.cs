using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MailFlow.DataAccess;

public sealed class MailFlowDbContextFactory : IDesignTimeDbContextFactory<MailFlowDbContext>
{
    public MailFlowDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__MailFlow")
            ?? "Server=.;Database=MailFlow;Trusted_Connection=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<MailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new MailFlowDbContext(options);
    }
}
