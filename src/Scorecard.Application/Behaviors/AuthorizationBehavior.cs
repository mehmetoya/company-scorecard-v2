using System.Reflection;
using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Behaviors;

/// <summary>Pipeline step 2: RBAC. Default deny: a message must declare who may send it.</summary>
public sealed class AuthorizationBehavior<TMessage, TResponse>(ITenantContext caller)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
    where TResponse : IFailable<TResponse>
{
    private static readonly bool Anonymous = typeof(TMessage).GetCustomAttribute<AllowAnonymousMessageAttribute>() is not null;
    private static readonly AllowRolesAttribute? Roles = typeof(TMessage).GetCustomAttribute<AllowRolesAttribute>();

    public ValueTask<TResponse> Handle(TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        if (Anonymous)
        {
            return next(message, cancellationToken);
        }

        if (!caller.IsAuthenticated)
        {
            return ValueTask.FromResult(TResponse.Fail(new AppError(ErrorKind.Unauthorized, "unauthorized", "Giriş yapmanız gerekiyor.")));
        }

        if (Roles is null || !Roles.Roles.Contains(caller.Role))
        {
            return ValueTask.FromResult(TResponse.Fail(new AppError(ErrorKind.Forbidden, "forbidden", "Bu işlem için yetkiniz yok.")));
        }

        return next(message, cancellationToken);
    }
}
