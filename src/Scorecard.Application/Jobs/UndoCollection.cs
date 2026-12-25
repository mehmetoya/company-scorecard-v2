using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>Spec 0006 R-5 (BR-14): a line marked by mistake waits again; a split line is not merged back.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record UndoCollectionCommand(Guid Id, Guid LineId, uint? Version) : ICommand<Result<JobDetail>>;

public sealed class UndoCollectionCommandValidator : AbstractValidator<UndoCollectionCommand>
{
    public UndoCollectionCommandValidator() => JobAccess.Version(this, c => c.Version);
}

public sealed class UndoCollectionCommandHandler(IJobStore store, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<UndoCollectionCommand, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(UndoCollectionCommand command, CancellationToken cancellationToken) =>
        await JobAccess.ChangeAsync(
            new JobCommandContext(store, plans, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (job, now) => job.UndoCollection(command.LineId, now.Instant),
            "job.collection_undone",
            job => JobAccess.Line(job, command.LineId),
            cancellationToken).ConfigureAwait(false);
}
