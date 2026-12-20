using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.IntegrationTests;

/// <summary>R-3 (review round 1, M-3): unknown e-mail and wrong password do the same hash work.</summary>
[Trait("Category", "Integration")]
public sealed class LoginTimingTests(LoginTimingTests.CountingApi api) : IClassFixture<LoginTimingTests.CountingApi>
{
    [Theory]
    [InlineData("yok@boreas.test", "yanlis-parola-1")]
    [InlineData(Seed.BoreasOwner, "yanlis-parola-1")]
    public async Task FailedLogin_VerifiesAHashOnce(string email, string password)
    {
        var before = api.Hasher.Verifications;

        var response = await api.CreateHttpsClient().PostAsJsonAsync("/api/auth/login", new { email, password }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(1, api.Hasher.Verifications - before);
    }

    public sealed class CountingApi : ApiFactory
    {
        public CountingHasher Hasher { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IPasswordHasher<AppUser>>();
            services.AddSingleton<IPasswordHasher<AppUser>>(Hasher);
        }
    }

    public sealed class CountingHasher : PasswordHasher<AppUser>
    {
        private int verifications;

        public int Verifications => Volatile.Read(ref verifications);

        public override PasswordVerificationResult VerifyHashedPassword(AppUser user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref verifications);
            return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
