using System.Reflection;
using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Behaviors;

/// <summary>Pipeline step 3: a non-anonymous message never runs without a tenant (ADR 0002).</summary>
public sealed class TenantContextBehavior<TMessage, TResponse>(ITenantContext caller)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
    where TResponse : IFailable<TResponse>
{
    private static readonly bool Anonymous = typeof(TMessage).GetCustomAttribute<AllowAnonymousMessageAttribute>() is not null;

    public ValueTask<TResponse> Handle(TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        if (!Anonymous && caller.TenantId == Guid.Empty)
        {
            return ValueTask.FromResult(TResponse.Fail(new AppError(ErrorKind.Unauthorized, "unauthorized", "Giriş yapmanız gerekiyor.")));
        }

        return next(message, cancellationToken);
    }
}
