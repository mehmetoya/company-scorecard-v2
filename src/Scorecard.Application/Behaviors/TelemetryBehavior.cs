using System.Diagnostics;
using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Behaviors;

/// <summary>Pipeline step 4: one span per command/query. Exporters arrive with the first observability spec.</summary>
public sealed class TelemetryBehavior<TMessage, TResponse> : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
    where TResponse : IFailable<TResponse>
{
    public async ValueTask<TResponse> Handle(TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        using var activity = ApplicationTelemetry.Source.StartActivity(typeof(TMessage).Name);
        return await next(message, cancellationToken).ConfigureAwait(false);
    }
}

public static class ApplicationTelemetry
{
    public static readonly ActivitySource Source = new("Scorecard.Application");
}
