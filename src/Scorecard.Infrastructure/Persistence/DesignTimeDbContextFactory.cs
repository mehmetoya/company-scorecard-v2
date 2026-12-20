using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Only for `dotnet ef migrations add`: builds the model, never connects.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ScorecardDbContext>
{
    public ScorecardDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ScorecardDbContext>()
                .UseNpgsql("Host=design-time-only")
                .UseSnakeCaseNamingConvention()
                .Options,
            new NoTenant());

    private sealed class NoTenant : ITenantContext
    {
        public bool IsAuthenticated => false;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => Guid.Empty;

        public Role Role => default;
    }
}
