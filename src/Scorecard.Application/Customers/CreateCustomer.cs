using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Customers;

/// <summary>R-6: Owner and Sales add customers, from the customer screen or the quote form.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record CreateCustomerCommand(string? Title, string? ContactName, string? Email, string? Phone, IReadOnlyList<string?>? Tags = null) : ICommand<Result<CustomerView>>;

public sealed class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator() => CustomerRules.Card(this, c => c.Title, c => c.ContactName, c => c.Email, c => c.Phone, c => c.Tags);
}

public sealed class CreateCustomerCommandHandler(ICustomerStore customers, ITenantContext caller, TimeProvider clock)
    : ICommandHandler<CreateCustomerCommand, Result<CustomerView>>
{
    public async ValueTask<Result<CustomerView>> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        var title = command.Title!.Trim();
        if (await customers.TitleKeyTakenAsync(Customer.KeyOf(title), null, cancellationToken).ConfigureAwait(false))
        {
            return Result<CustomerView>.Fail(CustomerRules.TitleTaken);
        }

        var now = clock.GetUtcNow();
        var customer = new Customer(Guid.CreateVersion7(now), caller.TenantId, title, command.ContactName, command.Email, command.Phone, now, CustomerTags.Normalize(command.Tags).Tags);
        customers.Add(customer);
        if (!await customers.SaveAsync(cancellationToken).ConfigureAwait(false))
        {
            return Result<CustomerView>.Fail(CustomerRules.TitleTaken);
        }

        return Result<CustomerView>.Ok(new CustomerView(customer.Id, customer.Title, customer.ContactName, customer.Email, customer.Phone, 0, customer.Tags));
    }
}
