using Mediator;
using Scorecard.Application.Behaviors;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Fast (no Integration trait): the deny paths of RBAC and tenant context (review round 1, M-2).</summary>
public sealed class PipelineBehaviorTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public async Task Authorization_UndeclaredMessage_IsForbiddenEvenForOwner()
    {
        var (result, ran) = await Authorize(new Undeclared(), Caller.Signed(Role.Owner));

        Assert.Equal(ErrorKind.Forbidden, result.Error?.Kind);
        Assert.False(ran);
    }

    [Fact]
    public async Task Authorization_NoSession_IsUnauthorized()
    {
        var (result, ran) = await Authorize(new OwnerOnly(), Caller.Anonymous);

        Assert.Equal(ErrorKind.Unauthorized, result.Error?.Kind);
        Assert.False(ran);
    }

    [Fact]
    public async Task Authorization_RoleNotListed_IsForbidden()
    {
        var (result, ran) = await Authorize(new OwnerOnly(), Caller.Signed(Role.Viewer));

        Assert.Equal(ErrorKind.Forbidden, result.Error?.Kind);
        Assert.False(ran);
    }

    [Fact]
    public async Task Authorization_RoleListed_RunsHandler()
    {
        var (result, ran) = await Authorize(new OwnerOnly(), Caller.Signed(Role.Owner));

        Assert.True(result.IsSuccess);
        Assert.True(ran);
    }

    [Fact]
    public async Task Authorization_AnonymousMessage_RunsWithoutSession()
    {
        var (result, ran) = await Authorize(new Open(), Caller.Anonymous);

        Assert.True(result.IsSuccess);
        Assert.True(ran);
    }

    [Fact]
    public async Task TenantContext_SignedInWithoutTenant_IsUnauthorized()
    {
        var ran = false;
        var behavior = new TenantContextBehavior<OwnerOnly, Result<bool>>(new Caller(true, Guid.CreateVersion7(), Guid.Empty, Role.Owner));

        var result = await behavior.Handle(new OwnerOnly(), (_, _) =>
        {
            ran = true;
            return ValueTask.FromResult(Result<bool>.Ok(true));
        }, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorKind.Unauthorized, result.Error?.Kind);
        Assert.False(ran);
    }

    private static async Task<(Result<bool> Result, bool Ran)> Authorize<TMessage>(TMessage message, ITenantContext caller)
        where TMessage : notnull, IMessage
    {
        var ran = false;
        var behavior = new AuthorizationBehavior<TMessage, Result<bool>>(caller);
        var result = await behavior.Handle(message, (_, _) =>
        {
            ran = true;
            return ValueTask.FromResult(Result<bool>.Ok(true));
        }, TestContext.Current.CancellationToken);
        return (result, ran);
    }

    [AllowRoles(Role.Owner)]
    public sealed record OwnerOnly : ICommand<Result<bool>>;

    public sealed record Undeclared : ICommand<Result<bool>>;

    [AllowAnonymousMessage]
    public sealed record Open : ICommand<Result<bool>>;

    private sealed record Caller(bool IsAuthenticated, Guid UserId, Guid TenantId, Role Role) : ITenantContext
    {
        public static Caller Anonymous => new(false, Guid.Empty, Guid.Empty, default);

        public static Caller Signed(Role role) => new(true, Guid.CreateVersion7(), Tenant, role);
    }
}
