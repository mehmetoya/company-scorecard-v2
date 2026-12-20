using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Common;

/// <summary>Roles allowed to send the message. A message with neither attribute is denied (default deny).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowRolesAttribute(params Role[] roles) : Attribute
{
    public IReadOnlyList<Role> Roles { get; } = roles;
}

/// <summary>The message may be sent without a signed-in user (login, refresh, logout).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowAnonymousMessageAttribute : Attribute;
