using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Application.Customers;
using Scorecard.Application.Expenses;
using Scorecard.Application.Identity;
using Scorecard.Application.Jobs;
using Scorecard.Application.PublicQuotes;
using Scorecard.Application.Quotes;
using Scorecard.Application.Scorecard;
using Scorecard.Application.Targets;
using Scorecard.Infrastructure.Excel;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.ReadModels;

namespace Scorecard.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Scorecard")
            ?? throw new InvalidOperationException("ConnectionStrings:Scorecard is not set.");
        services.AddDbContext<ScorecardDbContext>(o => o.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = UserRules.PasswordMinLength;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
            })
            .AddEntityFrameworkStores<ScorecardDbContext>();
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.Section));
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<UserDirectory>();
        services.AddScoped<IUserDirectory>(sp => sp.GetRequiredService<UserDirectory>());
        services.AddScoped<IQuoteUsers>(sp => sp.GetRequiredService<UserDirectory>());
        services.AddOptions<LoginProtectionOptions>().Bind(configuration.GetSection(LoginProtectionOptions.Section));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<LoginProtectionOptions>>().Value);
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
        services.AddScoped<ILoginThrottle, LoginThrottle>();
        services.AddScoped<IdentityCleanup>();
        services.AddSingleton<ISecurityEvents, SecurityEventLog>();
        services.AddScoped<LoginLock>();
        services.AddScoped<IUserAccounts, UserAccounts>();
        services.AddScoped<IUserLinks, UserLinks>();
        services.AddSingleton<IAccessTokenIssuer, AccessTokenIssuer>();
        services.AddScoped<ICurrentOrganization, CurrentOrganization>();
        services.AddScoped<IScorecardReadModel, ScorecardReadModel>();
        services.AddScoped<IQuoteNumbers, QuoteNumbers>();
        services.AddScoped<ICustomerStore, CustomerStore>();
        services.AddScoped<IQuoteStore, QuoteStore>();
        services.AddScoped<ITargetStore, TargetStore>();
        services.AddScoped<ITargetUsers>(sp => sp.GetRequiredService<UserDirectory>());

        // Spec 0005: jobs and revenue plans.
        services.AddScoped<IJobNumbers, JobNumbers>();
        services.AddScoped<IJobStore, JobStore>();
        services.AddScoped<IOpenEndedPlans, OpenEndedPlans>();
        services.AddScoped<IWonQuoteJobs, WonQuoteJobs>();

        // Spec 0008: expenses and the projection.
        services.AddScoped<ExpenseSchedule>();
        services.AddScoped<IExpenseStore, ExpenseStore>();
        services.AddScoped<IProjectionReadModel, ProjectionReadModel>();

        // Spec 0009: customer links.
        services.AddScoped<LinkTenant>();
        services.AddScoped<PublicLinkLookup>();
        services.AddScoped<IPublicQuoteStore, PublicQuoteStore>();

        // Spec 0012: importing from Excel.
        services.AddSingleton<IWorkbookFiles, WorkbookFiles>();
        services.AddScoped<IImportUnit, ImportUnit>();
        services.AddScoped<ImportRun>();
        services.AddScoped<ICustomerImports, CustomerImports>();
        services.AddScoped<IQuoteImports, QuoteImports>();
        services.AddScoped<IExpenseImports, ExpenseImports>();
        return services;
    }
}
