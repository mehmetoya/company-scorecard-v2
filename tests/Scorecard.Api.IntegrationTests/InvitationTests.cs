using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0010, AC-2 and AC-3: invitations, their links and the e-mails they may use.</summary>
[Trait("Category", "Integration")]
public sealed class InvitationTests : IAsyncLifetime
{
    // A factory per test: some of these tests move the clock.
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Invitee_SetsPassword_AndSignsInWithInvitedRole()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var invitation = await owner.InviteAsync(" Lale.Cinar@Boreas.test ", "Finance");
        var opened = await (await api.OpenLinkAsync(invitation.Key)).Content.ReadFromJsonAsync<LinkViewDto>(TestContext.Current.CancellationToken);
        var set = await api.SetPasswordAsync(invitation.Key);
        var client = await api.SignedInWithAsync("lale.cinar@boreas.test", UserCalls.NewPassword);

        Assert.Equal(new LinkViewDto("Invitation", "lale.cinar@boreas.test", Seed.BoreasName, "Selim Boreas", "Finance"), opened);
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        using var me = JsonDocument.Parse(await client.GetStringAsync("/api/me", TestContext.Current.CancellationToken));
        Assert.Equal(("Finance", Seed.BoreasName), (me.RootElement.GetProperty("role").GetString(), me.RootElement.GetProperty("organizationName").GetString()));
        Assert.Equal("Active", (await owner.UserAsync("lale.cinar@boreas.test")).Status);
    }

    [Fact]
    public async Task Link_WorksOnce_AlsoInParallel()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var invitation = await owner.InviteAsync("tek@boreas.test");

        var parallel = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => api.SetPasswordAsync(invitation.Key, $"parola-deneme-{i}")));
        var again = await api.SetPasswordAsync(invitation.Key);
        var open = await api.OpenLinkAsync(invitation.Key);

        Assert.Single(parallel, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(5, parallel.Count(r => r.StatusCode == HttpStatusCode.NotFound));
        Assert.Equal((HttpStatusCode.NotFound, "link_invalid"), (again.StatusCode, await again.CodeAsync()));
        Assert.Equal((HttpStatusCode.NotFound, "link_invalid"), (open.StatusCode, await open.CodeAsync()));

        // The password that counts is the one of the request that won.
        var winner = Array.FindIndex(parallel, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync("tek@boreas.test", $"parola-deneme-{winner}")).StatusCode);
    }

    [Fact]
    public async Task CancelledInvitation_EndsTheLink_AndFreesTheEmail()
    {
        // B-33: an unused invitation held its e-mail for good, for every organization.
        const string email = "yanlis@boreas.test";
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var ownerId = await owner.UserIdAsync();
        var neighbor = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var invitation = await owner.InviteAsync(email, "Sales");
        Assert.Equal(HttpStatusCode.Conflict, (await neighbor.PostInviteAsync(email)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await neighbor.PostUserAsync(invitation.User.Id, "cancel-invitation")).StatusCode);

        var cancelled = await owner.PostUserAsync(invitation.User.Id, "cancel-invitation");

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.DoesNotContain(await owner.UsersAsync(), u => u.Id == invitation.User.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SetPasswordAsync(invitation.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostUserAsync(invitation.User.Id, "cancel-invitation")).StatusCode);
        await using var db = api.DbOf(DevSeed.BoreasId);
        // The clock stands still, so the two events of this user have no order; one of each is the claim.
        var events = await db.EventLog.Where(e => e.EntityId == invitation.User.Id).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["user.invitation_cancelled", "user.invited"], events.Select(e => e.EventType).Order(StringComparer.Ordinal));
        var last = events.Single(e => e.EventType == "user.invitation_cancelled");
        Assert.Equal(("Invited Sales", null, ownerId), (last.Before, last.After, last.ActorUserId));

        Assert.Equal(HttpStatusCode.Created, (await neighbor.PostInviteAsync(email)).StatusCode);
    }

    [Fact]
    public async Task OnlyAWaitingInvitation_CanBeCancelled()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var active = await api.ActiveUserAsync(owner, "etkin@boreas.test", "Sales");
        var before = await owner.UsersAsync();

        var refusedActive = await owner.PostUserAsync(active.Id, "cancel-invitation");
        (await owner.PostUserAsync(active.Id, "close")).EnsureSuccessStatusCode();
        var refusedClosed = await owner.PostUserAsync(active.Id, "cancel-invitation");

        Assert.Equal((HttpStatusCode.Conflict, "user_state"), (refusedActive.StatusCode, await refusedActive.CodeAsync()));
        Assert.Equal((HttpStatusCode.Conflict, "user_state"), (refusedClosed.StatusCode, await refusedClosed.CodeAsync()));
        Assert.Equal(before.Count, (await owner.UsersAsync()).Count);
    }

    [Fact]
    public async Task CancelAndUse_InParallel_EitherTheUserOrNothingIsLeft()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        for (var round = 0; round < 8; round++)
        {
            var email = $"yaris-{round}@boreas.test";
            var invitation = await owner.InviteAsync(email);

            var cancel = owner.PostUserAsync(invitation.User.Id, "cancel-invitation");
            var use = api.SetPasswordAsync(invitation.Key);
            await Task.WhenAll(cancel, use);

            var used = (await use).StatusCode == HttpStatusCode.NoContent;
            Assert.Equal(used ? HttpStatusCode.Conflict : HttpStatusCode.OK, (await cancel).StatusCode);
            Assert.Equal(used ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, (await api.LoginAsync(email, UserCalls.NewPassword)).StatusCode);
        }
    }

    [Fact]
    public async Task Link_ExpiresAfterSevenDays()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var invitation = await owner.InviteAsync("gec@boreas.test");
        Assert.Equal(api.Clock.GetUtcNow().AddDays(7), invitation.ExpiresAt);

        api.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromSeconds(1));
        var lastSecond = await api.OpenLinkAsync(invitation.Key);
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var open = await api.OpenLinkAsync(invitation.Key);
        var set = await api.SetPasswordAsync(invitation.Key);

        Assert.Equal(HttpStatusCode.OK, lastSecond.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, open.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, set.StatusCode);
        var user = await (await api.SignedInClientAsync(Seed.BoreasOwner)).UserAsync("gec@boreas.test");
        Assert.Equal(("Invited", true), (user.Status, user.LinkExpired));
    }

    [Fact]
    public async Task Reinvite_EndsTheOldLink()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var first = await owner.InviteAsync("yeniden@boreas.test");
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var second = await (await owner.PostUserAsync(first.User.Id, "invitation")).ReadLinkAsync();
        var old = await api.SetPasswordAsync(first.Key);
        var fresh = await api.SetPasswordAsync(second.Key);
        var active = await owner.PostUserAsync(first.User.Id, "invitation");

        Assert.NotEqual(first.Key, second.Key);
        Assert.Equal(first.ExpiresAt.AddMinutes(1), second.ExpiresAt);
        Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, fresh.StatusCode);

        // An active user has nothing to be invited to.
        Assert.Equal((HttpStatusCode.Conflict, "user_state"), (active.StatusCode, await active.CodeAsync()));
    }

    [Fact]
    public async Task Password_NineIsRefused_TenIsAccepted()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var invitation = await owner.InviteAsync("uzunluk@boreas.test");

        var nine = await api.SetPasswordAsync(invitation.Key, "123456789");
        var ten = await api.SetPasswordAsync(invitation.Key, "1234567890");

        Assert.Equal(HttpStatusCode.BadRequest, nine.StatusCode);
        Assert.Equal(["Parola en az 10 karakter olmalı."], (await nine.FieldErrorsAsync())["password"]);
        Assert.Equal(HttpStatusCode.NoContent, ten.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync("uzunluk@boreas.test", "1234567890")).StatusCode);
    }

    [Theory]
    [InlineData(null, "a@boreas.test", "Sales", "displayName")]
    [InlineData("Ad", "yanlis", "Sales", "email")]
    [InlineData("Ad", "a b@boreas.test", "Sales", "email")]
    [InlineData("Ad", "a@boreas.test", null, "role")]
    // PostgreSQL refuses U+0000 and normalization U+FFFE: they must stop here, not end as a 500.
    [InlineData("A\0d", "a@boreas.test", "Sales", "displayName")]
    [InlineData("A\uFFFEd", "a@boreas.test", "Sales", "displayName")]
    [InlineData("Ad", "a\0@boreas.test", "Sales", "email")]
    [InlineData("Ad", "a\uFFFE@boreas.test", "Sales", "email")]
    public async Task Invite_RejectsInvalidFields(string? name, string email, string? role, string field)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var response = await owner.PostInviteAsync(email, role, name);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([field], (await response.FieldErrorsAsync()).Keys);
    }

    [Fact]
    public async Task TakenEmail_SameAnswer_OwnOrOtherTenant_AnyCase()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.InviteAsync("bekleyen@boreas.test");
        var before = (await owner.UsersAsync()).Count;

        foreach (var email in new[] { Seed.BoreasSales, "ASLI@Boreas.TEST", Seed.KuzeyOwner, "Kerem@KUZEY.test", "BEKLEYEN@boreas.test" })
        {
            var response = await owner.PostInviteAsync(email);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(("email_unavailable", "Bu e-posta kullanılamıyor."), (body.RootElement.GetProperty("code").GetString(), body.RootElement.GetProperty("detail").GetString()));
        }

        Assert.Equal(before, (await owner.UsersAsync()).Count);
    }

    [Fact]
    public async Task ParallelInvites_SameEmail_OneWins()
    {
        // Two organizations: the organization lock does not order them, only the unique index does.
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);

        for (var round = 0; round < 5; round++)
        {
            var email = $"yaris{round}@ortak.test";
            var responses = await Task.WhenAll(boreas.PostInviteAsync(email), kuzey.PostInviteAsync(email), boreas.PostInviteAsync(email), kuzey.PostInviteAsync(email));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            foreach (var refused in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                Assert.Equal((HttpStatusCode.Conflict, "email_unavailable"), (refused.StatusCode, await refused.CodeAsync()));
            }
        }
    }
}
