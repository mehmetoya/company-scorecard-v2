using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>Spec 0006 R-1, R-2: a waiting line is collected; a smaller amount splits it (BR-13).</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record RecordCollectionCommand(Guid Id, Guid LineId, uint? Version, DateOnly? CollectedOn, string? Amount, string? Note) : ICommand<Result<JobDetail>>;

public sealed class RecordCollectionCommandValidator : AbstractValidator<RecordCollectionCommand>
{
    public RecordCollectionCommandValidator()
    {
        JobAccess.Version(this, c => c.Version);
        RuleFor(c => c.CollectedOn).NotNull().WithMessage("Tahsil tarihi girin.").OverridePropertyName("collectedOn");
        RuleFor(c => c.Amount).Custom((amount, context) =>
        {
            if (AmountInput.Check(amount) is { } message)
            {
                context.AddFailure("amount", message);
            }
        });
        RuleFor(c => c.Note).Must(n => n is null || n.Trim().Length <= Job.CollectionNoteMaxLength).WithMessage("Not en çok 500 karakter olabilir.").OverridePropertyName("note");
        TypedText.Lines(this, c => c.Note, "note", "Not");
    }
}

public sealed class RecordCollectionCommandHandler(IJobStore store, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<RecordCollectionCommand, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(RecordCollectionCommand command, CancellationToken cancellationToken)
    {
        var entry = new CollectionEntry(command.CollectedOn!.Value, new Money(AmountInput.Parse(command.Amount)!.Value), command.Note);
        return await JobAccess.ChangeAsync(
            new JobCommandContext(store, plans, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (job, now) => job.Collect(command.LineId, entry, caller.UserId, now.Today, now.Instant),
            "job.line_collected",
            job => JobAccess.Line(job, command.LineId),
            cancellationToken).ConfigureAwait(false);
    }
}
