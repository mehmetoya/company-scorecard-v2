using System.Net;
using System.Text.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0010, AC-5: a closed user stays out, and nothing tells that the account is closed.</summary>
[Trait("Category", "Integration")]
public sealed class UserCloseTests : IAsyncLifetime
{
    private const string Wrong = "yanlis-parola-1";
    private readonly LoginTimingTests.CountingApi api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task ClosedUser_RightPassword_AnswersLikeWrongPassword()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await CloseAsync(owner, Seed.BoreasSales);

        // Attempt by attempt, including the lock after the fifth: closed with the right password
        // and open with a wrong one read the same.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var closed = await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password);
            var wrong = await api.LoginAsync(Seed.BoreasSales2, Wrong);

            Assert.Equal(HttpStatusCode.Unauthorized, closed.StatusCode);
            Assert.Equal(await AnswerAsync(wrong), await AnswerAsync(closed));
            Assert.False(closed.Headers.Contains("Set-Cookie"));
        }
    }

    [Fact]
    public async Task ClosedOrInvited_CostsOneHashVerification()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await CloseAsync(owner, Seed.BoreasSales);
        await owner.InviteAsync("davetli@boreas.test");

        foreach (var (email, password) in new[] { (Seed.BoreasSales, ApiFactory.Password), ("davetli@boreas.test", ApiFactory.Password), ("davetli@boreas.test", Wrong) })
        {
            var before = api.Hasher.Verifications;
            var response = await api.LoginAsync(email, password);

            Assert.Equal("invalid_credentials", await response.CodeAsync());
            Assert.Equal(1, api.Hasher.Verifications - before);
        }
    }

    [Fact]
    public async Task ClosedUser_CannotRefresh()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var cookie = await api.SignInCookieAsync(Seed.BoreasSales);
        var id = await CloseAsync(owner, Seed.BoreasSales);

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.RefreshAsync(cookie)).Status);

        // Opening the account again does not bring the old session back.
        (await owner.PostUserAsync(id, "reopen")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.RefreshAsync(cookie)).Status);
    }

    [Fact]
    public async Task Reopened_SignsIn()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var id = await CloseAsync(owner, Seed.BoreasSales);
        var resetWhileClosed = await owner.PostUserAsync(id, "password-link");

        (await owner.PostUserAsync(id, "reopen")).EnsureSuccessStatusCode();

        Assert.Equal((HttpStatusCode.Conflict, "user_state"), (resetWhileClosed.StatusCode, await resetWhileClosed.CodeAsync()));
        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task ClosingAnInvitation_EndsItsLink_ReopeningWaitsForANewOne()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var invitation = await owner.InviteAsync("iptal@boreas.test");

        (await owner.PostUserAsync(invitation.User.Id, "close")).EnsureSuccessStatusCode();
        var whileClosed = await api.SetPasswordAsync(invitation.Key);
        (await owner.PostUserAsync(invitation.User.Id, "reopen")).EnsureSuccessStatusCode();
        var afterReopen = await api.SetPasswordAsync(invitation.Key);

        Assert.Equal(HttpStatusCode.NotFound, whileClosed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterReopen.StatusCode);
        var user = await owner.UserAsync("iptal@boreas.test");
        Assert.Equal(("Invited", null), (user.Status, user.LinkExpiresAt));
    }

    [Fact]
    public async Task ClosedUser_CannotBeAssignedAQuote()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var quote = await owner.DraftAsync(api);
        var closed = await CloseAsync(owner, Seed.BoreasSales);
        var invited = (await owner.InviteAsync("davetli.satis@boreas.test", "Sales")).User.Id;

        var toClosed = await owner.AssignAsync(quote.Id, quote.Version, closed);
        var toInvited = await owner.AssignAsync(quote.Id, quote.Version, invited);

        Assert.Equal(["Teklif yalnız kurumunuzdaki bir Sahip ya da Satış kullanıcısına devredilebilir."], (await toClosed.FieldErrorsAsync())["userId"]);
        Assert.Equal(HttpStatusCode.BadRequest, toInvited.StatusCode);
        Assert.Equal(quote.ResponsibleUserId, (await owner.QuoteAsync(quote.Id)).ResponsibleUserId);
    }

    [Fact]
    public async Task ClosedOrInvited_AreNotInTheAssigneeList()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var closed = await CloseAsync(owner, Seed.BoreasSales);
        await owner.InviteAsync("davetli.liste@boreas.test", "Sales");

        var whileClosed = await owner.AssigneesAsync();
        (await owner.PostUserAsync(closed, "reopen")).EnsureSuccessStatusCode();
        var reopened = await owner.AssigneesAsync();

        Assert.Equal(["Ozan Çelik", "Selim Boreas"], whileClosed.Select(a => a.Name));
        Assert.Equal(["Aslı Demir", "Ozan Çelik", "Selim Boreas"], reopened.Select(a => a.Name));
    }

    private static async Task<Guid> CloseAsync(HttpClient owner, string email)
    {
        var user = await owner.UserAsync(email);
        (await owner.PostUserAsync(user.Id, "close")).EnsureSuccessStatusCode();
        return user.Id;
    }

    /// <summary>Everything the client can read, without the trace id (different for every request).</summary>
    private static async Task<string> AnswerAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var fields = body.RootElement.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value}");
        return $"{(int)response.StatusCode} {string.Join(" ", response.Headers.Select(h => h.Key))} {string.Join(" ", fields)}";
    }
}
