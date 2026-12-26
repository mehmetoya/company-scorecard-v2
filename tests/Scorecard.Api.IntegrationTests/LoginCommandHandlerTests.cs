using Scorecard.Application.Identity;
using Scorecard.Domain.Organizations;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// Fast (no Integration trait): runs in test-unit. Spec 0011, AC-5 (B-17): once an attempt is
/// reserved, a client that hangs up cannot keep it from being closed; without one, no password is checked.
/// </summary>
public sealed class LoginCommandHandlerTests : IDisposable
{
    private readonly CancellationTokenSource request = new();
    private readonly FakeThrottle throttle = new();
    private readonly FakeEvents events = new();

    public void Dispose() => request.Dispose();

    [Fact]
    public async Task ClientHangsUp_FailureIsStillClosed()
    {
        var handler = Handler(new FakeIdentity(user: null, hangUp: request.Cancel));

        var result = await handler.Handle(new LoginCommand("selim@boreas.test", "yanlis-parola-1"), request.Token);

        Assert.Equal("invalid_credentials", result.Error?.Code);
        Assert.Equal(1, throttle.Failures);
    }

    [Fact]
    public async Task ClientHangsUp_UnlockIsStillRecorded()
    {
        // The hang-up comes while the reservation is made: the unlock already happened, so the event
        // is due and the attempt must close.
        throttle.State = LockState.JustUnlocked;
        throttle.OnBegin = request.Cancel;
        var handler = Handler(new FakeIdentity(user: null, hangUp: () => { }));

        await handler.Handle(new LoginCommand("selim@boreas.test", "yanlis-parola-1"), request.Token);

        Assert.Equal([SecurityEventKind.AccountUnlocked], events.Kinds);
        Assert.Equal(1, throttle.Failures);
    }

    [Fact]
    public async Task ClientHangsUp_SuccessIsStillClosed()
    {
        var user = new AuthenticatedUser(Guid.NewGuid(), Guid.NewGuid(), Role.Owner, "Selim", "damga");
        var handler = Handler(new FakeIdentity(user, request.Cancel));

        // What follows the closing (a new session nobody will receive) may be cancelled.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await handler.Handle(new LoginCommand("selim@boreas.test", "dogru-parola-1"), request.Token));

        Assert.Equal(1, throttle.Successes);
    }

    [Fact]
    public async Task Busy_IsRefusedBeforeThePasswordIsChecked()
    {
        // Review round 1, M-1: Busy means no slot was reserved, so there is nothing to try or to close.
        throttle.State = LockState.Busy;
        var identity = new FakeIdentity(new AuthenticatedUser(Guid.NewGuid(), Guid.NewGuid(), Role.Owner, "Selim", "damga"), hangUp: () => { });

        var result = await Handler(identity).Handle(new LoginCommand("selim@boreas.test", "dogru-parola-1"), request.Token);

        Assert.Equal("login_busy", result.Error?.Code);
        Assert.Equal(0, identity.Checks);
        Assert.Equal(0, throttle.Failures);
        Assert.Equal(0, throttle.Successes);
    }

    private LoginCommandHandler Handler(FakeIdentity identity) =>
        new(identity, new NoTokens(), new NoTokens(), throttle, events, new LoginProtectionOptions());

    /// <summary>Hangs up while the password is being checked; like a database, refuses a cancelled token.</summary>
    private sealed class FakeIdentity(AuthenticatedUser? user, Action hangUp) : IIdentityService
    {
        public int Checks { get; private set; }

        public Task<AuthenticatedUser?> FindByCredentialsAsync(string email, string password, CancellationToken cancellationToken)
        {
            Checks++;
            hangUp();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(user);
        }

        public Task<AuthenticatedUser?> FindByEmailAsync(string email, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(user);
        }
    }

    private sealed class FakeThrottle : ILoginThrottle
    {
        public LockState State { get; set; } = LockState.Open;

        public Action OnBegin { get; set; } = () => { };

        public int Failures { get; private set; }

        public int Successes { get; private set; }

        public Task<LockState> BeginAttemptAsync(string email, CancellationToken cancellationToken)
        {
            OnBegin();
            return Task.FromResult(State);
        }

        public Task<bool> RecordFailureAsync(string email, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Failures++;
            return Task.FromResult(false);
        }

        public Task RecordSuccessAsync(string email, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Successes++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeEvents : ISecurityEvents
    {
        public List<SecurityEventKind> Kinds { get; } = [];

        public void Record(SecurityEventKind kind, Guid? tenantId, Guid? userId) => Kinds.Add(kind);
    }

    private sealed class NoTokens : IAccessTokenIssuer, IRefreshTokenStore
    {
        public IssuedToken Issue(AuthenticatedUser user, Guid familyId) => throw new NotSupportedException();

        public Task<RefreshGrant?> CreateAsync(AuthenticatedUser user, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new NotSupportedException();
        }

        public Task<RotationResult> RotateAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RevokeFamilyAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
