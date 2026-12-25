using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using Scorecard.PublicQuotes;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ArchModel = ArchUnitNET.Domain.Architecture;
using Assembly = System.Reflection.Assembly;

namespace Scorecard.Architecture.Tests;

/// <summary>docs/architecture.md, "Forbidden dependencies".</summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly DomainAssembly = typeof(Money).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(ITenantContext).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(ScorecardDbContext).Assembly;
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;
    private static readonly Assembly PublicQuotesAssembly = typeof(PublicQuotesModule).Assembly;

    private static readonly ArchModel Model = new ArchLoader()
        .LoadAssemblies(DomainAssembly, ApplicationAssembly, InfrastructureAssembly, ApiAssembly, PublicQuotesAssembly)
        .Build();

    /// <summary>
    /// Rule 4's named allow-list for IgnoreQueryFilters / FromSqlRaw / ExecuteSqlRaw. Its one entry is the
    /// public-token lookup (ADR 0002, spec 0009): the tenant is not known before the key is found.
    /// </summary>
    private static readonly string[] QueryFilterBypassAllowList = ["Scorecard.Infrastructure.Persistence.PublicLinkLookup"];

    private static readonly string[] BypassMethods = ["IgnoreQueryFilters", "FromSqlRaw", "FromSqlInterpolated", "FromSql", "ExecuteSqlRaw", "ExecuteSqlRawAsync", "SqlQueryRaw"];

    [Fact]
    public void Domain_DependsOnNoOtherProject()
    {
        Types().That().ResideInAssembly(DomainAssembly)
            .Should().NotDependOnAny(Types().That().ResideInAssembly(ApplicationAssembly)
                .Or().ResideInAssembly(InfrastructureAssembly)
                .Or().ResideInAssembly(ApiAssembly)
                .Or().ResideInAssembly(PublicQuotesAssembly))
            .Check(Model);
    }

    [Fact]
    public void Domain_ReferencesNoFrameworkPackage()
    {
        var forbidden = DomainAssembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
                || n.StartsWith("StackExchange.Redis", StringComparison.Ordinal)
                || n.StartsWith("Scorecard.", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(forbidden);
    }

    [Fact]
    public void Application_ReferencesDomainOnly()
    {
        Types().That().ResideInAssembly(ApplicationAssembly)
            .Should().NotDependOnAny(Types().That().ResideInAssembly(InfrastructureAssembly).Or().ResideInAssembly(ApiAssembly))
            .Check(Model);

        var projects = ApplicationAssembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("Scorecard.", StringComparison.Ordinal));
        Assert.Equal(["Scorecard.Domain"], projects);
        Assert.DoesNotContain(ApplicationAssembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void PublicQuotes_UsesOnlyItsTwoMessages_AndNoIdentityTypes()
    {
        // Rule 3 (spec 0009, AC-9): the internet-facing module cannot reach users, tokens, the database
        // or any internal use case.
        var projects = PublicQuotesAssembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("Scorecard.", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
        Assert.Equal(["Scorecard.Application", "Scorecard.Domain"], projects);
        Assert.DoesNotContain(PublicQuotesAssembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Microsoft.AspNetCore.Authentication", StringComparison.Ordinal)
            || a.Name!.StartsWith("Microsoft.AspNetCore.Identity", StringComparison.Ordinal)
            || a.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));

        var used = Model.Types
            .Where(t => t.Namespace.FullName.StartsWith("Scorecard.PublicQuotes", StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies)
            .Select(d => d.Target.FullName)
            .Where(n => n.StartsWith("Scorecard.Application.", StringComparison.Ordinal))
            .Select(n => n.Split('`')[0])
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.All(used, n => Assert.True(
            n.StartsWith("Scorecard.Application.PublicQuotes.", StringComparison.Ordinal) || n is "Scorecard.Application.Common.Result" or "Scorecard.Application.Common.AppError" or "Scorecard.Application.Common.ErrorKind",
            $"The public module uses {n}."));

        var messages = ApplicationAssembly.GetTypes()
            .Where(t => !t.IsAbstract && t.GetInterfaces().Any(i => i.FullName == "Mediator.IMessage"))
            .Select(t => t.FullName!)
            .Where(used.Contains)
            .Order(StringComparer.Ordinal);
        Assert.Equal(["Scorecard.Application.PublicQuotes.ApprovePublicQuoteCommand", "Scorecard.Application.PublicQuotes.OpenPublicQuoteQuery"], messages);
    }

    [Fact]
    public void QueryFilterBypass_OnlyInAllowList()
    {
        var offenders = Model.Types
            .Where(t => !QueryFilterBypassAllowList.Contains(t.FullName, StringComparer.Ordinal))
            .SelectMany(t => t.Dependencies.OfType<ArchUnitNET.Domain.Dependencies.MethodCallDependency>()
                .Where(d => BypassMethods.Contains(d.TargetMember.Name.Split('(')[0].Split('<')[0], StringComparer.Ordinal))
                .Select(d => $"{t.FullName} → {d.TargetMember.FullName}"))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void QueryFilterBypass_DetectorSeesACall()
    {
        // Guards the rule above against going vacuous: the detector must see a known bypass call.
        var calls = new ArchLoader().LoadAssemblies(typeof(ArchitectureTests).Assembly).Build().Types
            .Where(t => t.FullName.Contains(nameof(KnownBypass), StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies.OfType<ArchUnitNET.Domain.Dependencies.MethodCallDependency>())
            .Select(d => d.TargetMember.Name.Split('(')[0].Split('<')[0]);

        Assert.Contains("IgnoreQueryFilters", calls);
    }

    [Fact]
    public void TenantData_ImplementsITenantOwned()
    {
        // Identity store tables are read only by Identity code, by user id or token hash (docs/security.md).
        System.Type[] identityStore = [typeof(AppUser), typeof(RefreshToken), typeof(LoginThrottleEntry)];
        using var db = new ScorecardDbContext(
            new DbContextOptionsBuilder<ScorecardDbContext>().UseNpgsql("Host=model-only").UseSnakeCaseNamingConvention().Options,
            new NoTenant());

        var missing = db.Model.GetEntityTypes()
            .Where(e => e.FindProperty(nameof(ITenantOwned.TenantId)) is not null)
            .Select(e => e.ClrType)
            .Where(t => !typeof(ITenantOwned).IsAssignableFrom(t) && !identityStore.Contains(t))
            .Select(t => t.FullName)
            .ToList();
        var unfiltered = db.Model.GetEntityTypes()
            .Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType) && e.GetDeclaredQueryFilters().Count == 0)
            .Select(e => e.ClrType.FullName)
            .ToList();

        Assert.Empty(missing);
        Assert.Empty(unfiltered);
    }

    [Fact]
    public void EveryTenantOwnedEntity_HasQueryFilter()
    {
        // B-12 / spec 0003 AC-8: every tenant-owned entity is filtered on the context's current
        // tenant (an instance property read per query, never a captured value — Known trap 1).
        using var db = new ScorecardDbContext(
            new DbContextOptionsBuilder<ScorecardDbContext>().UseNpgsql("Host=model-only").UseSnakeCaseNamingConvention().Options,
            new NoTenant());

        var owned = db.Model.GetEntityTypes().Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType)).ToList();
        var wrong = owned
            .Where(e => e.GetDeclaredQueryFilters().Count != 1
                || !e.GetDeclaredQueryFilters().First().Expression!.ToString().Contains(nameof(ScorecardDbContext.CurrentTenantId), StringComparison.Ordinal))
            .Select(e => e.ClrType.Name)
            .ToList();

        Assert.Superset(
            new HashSet<string>(StringComparer.Ordinal) { "Organization", "Customer", "Quote", "QuoteRevision", "QuoteSequence", "EventLogEntry", "TargetYear", "MonthTarget", "QuarterTarget", "Job", "RevenueLine", "JobSequence", "Expense", "ExpenseCategory", "QuoteApprovalLink", "QuoteApproval" },
            owned.Select(e => e.ClrType.Name).ToHashSet(StringComparer.Ordinal));
        Assert.Empty(wrong);
    }

    [Fact]
    public void Features_DoNotUseEachOthersTypes()
    {
        string[] features = ["Scorecard.Application.Identity", "Scorecard.Application.Scorecard", "Scorecard.Application.Customers", "Scorecard.Application.Quotes", "Scorecard.Application.Targets", "Scorecard.Application.Jobs", "Scorecard.Application.Expenses", "Scorecard.Application.PublicQuotes"];
        foreach (var feature in features)
        {
            foreach (var other in features.Where(f => f != feature))
            {
                Types().That().ResideInNamespaceOrBelow(feature)
                    .Should().NotDependOnAny(Types().That().ResideInNamespaceOrBelow(other))
                    .Check(Model);
            }
        }
    }

    [Fact]
    public void EveryMessage_ReturnsResultAndDeclaresAccess()
    {
        // Known trap (A-3): the pipeline behaviors are constrained to IFailable responses; a message
        // returning anything else would skip validation, RBAC and the tenant check without a sound.
        var messages = ApplicationAssembly.GetTypes()
            .Where(t => !t.IsAbstract && t.GetInterfaces().Any(i => i.FullName == "Mediator.IMessage"))
            .ToList();
        var offenders = new List<string>();
        foreach (var message in messages)
        {
            var responses = message.GetInterfaces()
                .Where(i => i.IsGenericType && i.Namespace == "Mediator" && i.GetGenericArguments().Length == 1 && i.GetInterfaces().Any(b => b.FullName == "Mediator.IMessage"))
                .Select(i => i.GetGenericArguments()[0])
                .ToList();
            if (responses.Count == 0 || responses.Any(r => !r.IsGenericType || r.GetGenericTypeDefinition() != typeof(Result<>)))
            {
                offenders.Add($"{message.Name}: response is not Result<>");
            }

            var roles = message.GetCustomAttribute<AllowRolesAttribute>() is not null;
            var anonymous = message.GetCustomAttribute<AllowAnonymousMessageAttribute>() is not null;
            if (roles == anonymous)
            {
                offenders.Add($"{message.Name}: needs exactly one of AllowRoles / AllowAnonymousMessage");
            }
        }

        Assert.NotEmpty(messages);
        Assert.Empty(offenders);
    }

    [Fact]
    public void Cache_OnlyThroughCacheKeys()
    {
        // No cache yet (Redis arrives with its first spec). When it does, only the Caching namespace,
        // home of CacheKeys, may touch the Redis client; every key then comes from CacheKeys.
        var redisUsers = Model.Types
            .Where(t => t.Dependencies.Any(d => d.Target.FullName.StartsWith("StackExchange.Redis", StringComparison.Ordinal)))
            .Where(t => !t.Namespace.FullName.StartsWith("Scorecard.Infrastructure.Caching", StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(redisUsers);
    }

    private sealed class NoTenant : ITenantContext
    {
        public bool IsAuthenticated => false;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => Guid.Empty;

        public Scorecard.Domain.Organizations.Role Role => default;
    }

    private static class KnownBypass
    {
        public static IQueryable<ITenantOwned> Call(IQueryable<ITenantOwned> query) => query.IgnoreQueryFilters();
    }
}
