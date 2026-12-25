using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Jobs;

/// <summary>
/// R-3: the owner opens a job from a won quote without one (<see cref="QuoteId"/>; customer, title and
/// amount are then the quote's) or directly from a customer, a title and an amount.
/// </summary>
[AllowRoles(Role.Owner)]
public sealed record CreateJobCommand(Guid? QuoteId, Guid? CustomerId, string? Title, string? Amount, RevenuePlanInput? Plan) : ICommand<Result<JobDetail>>;

public sealed class CreateJobCommandValidator : AbstractValidator<CreateJobCommand>
{
    public CreateJobCommandValidator()
    {
        When(c => c.QuoteId is null, () =>
        {
            RuleFor(c => c.CustomerId).Must(id => id is not null && id != Guid.Empty).WithMessage("Müşteri seçin.").OverridePropertyName("customerId");
            RuleFor(c => c.Title).Cascade(CascadeMode.Stop)
                .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Başlık girin.")
                .Must(t => t!.Trim().Length <= Job.TitleMaxLength).WithMessage("Başlık en çok 200 karakter olabilir.")
                .OverridePropertyName("title");
            TypedText.OneLine(this, c => c.Title, "title", "Başlık");
            RuleFor(c => c.Amount).Custom((amount, context) =>
            {
                if (AmountInput.Check(amount) is { } message)
                {
                    context.AddFailure("amount", message);
                }
            });
        });
        RevenuePlanInput.Rules(this, c => c.Plan);
    }
}

public sealed class CreateJobCommandHandler(IJobStore store, IJobNumbers numbers, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<CreateJobCommand, Result<JobDetail>>
{
    private static readonly AppError QuoteNotWon = new(ErrorKind.Conflict, "quote_not_won", "Yalnız kazanılmış tekliften iş açılır.");

    public async ValueTask<Result<JobDetail>> Handle(CreateJobCommand command, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        var (source, refused) = now is null ? (null, JobAccess.NotFound) : await SourceAsync(command, cancellationToken).ConfigureAwait(false);
        if (refused is not null)
        {
            return Result<JobDetail>.Fail(refused);
        }

        var (job, error) = await JobAccess.AddJobAsync(store, numbers, source!, now!, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result<JobDetail>.Fail(error);
        }

        return await store.SaveAsync(job!, null, cancellationToken).ConfigureAwait(false) switch
        {
            JobSaveOutcome.Saved => await JobAccess.ReadAsync(store, plans, job!.Id, now!, cancellationToken).ConfigureAwait(false),
            JobSaveOutcome.QuoteHasJob => Result<JobDetail>.Fail(JobAccess.QuoteHasJob),
            _ => Result<JobDetail>.Fail(JobAccess.Changed),
        };
    }

    /// <summary>Another organization's quote or customer is as unknown as a missing one (R-8).</summary>
    private async Task<(NewJob? Job, AppError? Error)> SourceAsync(CreateJobCommand command, CancellationToken cancellationToken)
    {
        if (command.QuoteId is { } quoteId)
        {
            var quote = await store.QuoteAsync(quoteId, cancellationToken).ConfigureAwait(false);
            if (quote is null)
            {
                return (null, JobAccess.NotFound);
            }

            if (quote.Status != QuoteStatus.Won || quote.WonAmount is not { } won)
            {
                return (null, QuoteNotWon);
            }

            return quote.HasJob
                ? (null, JobAccess.QuoteHasJob)
                : (new NewJob(caller.TenantId, quote.CustomerId, quote.Title, quoteId, quote.Number, won, command.Plan, caller.UserId), null);
        }

        var customerId = command.CustomerId!.Value;
        return await store.CustomerExistsAsync(customerId, cancellationToken).ConfigureAwait(false)
            ? (new NewJob(caller.TenantId, customerId, command.Title!, null, null, new Money(AmountInput.Parse(command.Amount)!.Value), command.Plan, caller.UserId), null)
            : (null, JobAccess.NotFound);
    }
}
