namespace Scorecard.Domain.Organizations;

/// <summary>The four v1 roles (docs/security.md, RBAC matrix).</summary>
public enum Role
{
    Owner = 1,
    Sales = 2,
    Finance = 3,
    Viewer = 4,
}
