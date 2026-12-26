using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Customers;

/// <summary>R-6: Owner and Sales edit a customer; the title stays unique in the organization.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record UpdateCustomerCommand(Guid Id, string? Title, string? ContactName, string? Email, string? Phone, IReadOnlyList<string?>? Tags = null) : ICommand<Result<CustomerView>>;

public sealed class UpdateCustomerCommandValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerCommandValidator() => CustomerRules.Card(this, c => c.Title, c => c.ContactName, c => c.Email, c => c.Phone, c => c.Tags);
}

public sealed class UpdateCustomerCommandHandler(ICustomerStore customers, ITenantContext caller)
    : ICommandHandler<UpdateCustomerCommand, Result<CustomerView>>
{
    public async ValueTask<Result<CustomerView>> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await customers.FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (customer is null)
        {
            return Result<CustomerView>.Fail(CustomerRules.NotFound);
        }

        var title = command.Title!.Trim();
        if (await customers.TitleKeyTakenAsync(Customer.KeyOf(title), customer.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result<CustomerView>.Fail(CustomerRules.TitleTaken);
        }

        customer.Update(title, command.ContactName, command.Email, command.Phone, command.Tags is null ? null : CustomerTags.Normalize(command.Tags).Tags);
        if (!await customers.SaveAsync(cancellationToken).ConfigureAwait(false))
        {
            return Result<CustomerView>.Fail(CustomerRules.TitleTaken);
        }

        var view = await customers.GetViewAsync(customer.Id, CustomerRules.QuotesOf(caller), cancellationToken).ConfigureAwait(false);
        return view is null ? Result<CustomerView>.Fail(CustomerRules.NotFound) : Result<CustomerView>.Ok(view);
    }
}
