using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AMSAReportingSystem.Data;

public sealed class AmsaReportingDbContextFactory : IDesignTimeDbContextFactory<AmsaReportingDbContext>
{
    public AmsaReportingDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__AmsaReportingDb")
            ?? "Server=(localdb)\\mssqllocaldb;Database=AmsaReportingDb;Trusted_Connection=true;";
        var options = new DbContextOptionsBuilder<AmsaReportingDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new AmsaReportingDbContext(options);
    }
}
