using FluentValidation;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010: field rules, link lifetimes and the decisions about one user.</summary>
public static class UserRules
{
    public const int NameMaxLength = 200;
    public const int EmailMaxLength = 256;
    public const int PasswordMinLength = 10;
    public const int PasswordMaxLength = 512;

    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan PasswordLinkLifetime = TimeSpan.FromHours(24);

    /// <summary>The same answer whichever organization has the e-mail (R-2).</summary>
    public static readonly AppError EmailUnavailable = new(ErrorKind.Conflict, "email_unavailable", "Bu e-posta kullanılamıyor.");

    public static readonly AppError LastOwner = new(ErrorKind.Conflict, "last_owner", "Kurumda en az bir etkin Sahip kalmalı. Önce başka bir kullanıcıya Sahip rolü verin.");

    public static readonly AppError WrongState = new(ErrorKind.Conflict, "user_state", "Bu işlem kullanıcının şu anki durumunda yapılamaz; listeyi yenileyin.");

    public static readonly AppError NotFound = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    public static readonly AppError NotOwner = new(ErrorKind.Forbidden, "forbidden", "Bu işlem için yetkiniz yok.");

    public static readonly AppError LinkInvalid = new(ErrorKind.NotFound, "link_invalid", "Bağlantı geçersiz ya da süresi dolmuş.");

    /// <summary>Sign-in lower-cases the e-mail before it looks it up (LoginCommandHandler): store it the same way.</summary>
    public static string EmailOf(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.Trim().ToLowerInvariant();
    }

    public static UserDecision ChangeRole(UserAccount user, int otherActiveOwners, Role role)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Role == role)
        {
            return UserDecision.Unchanged;
        }

        return IsLastOwner(user, otherActiveOwners)
            ? UserDecision.Refuse(LastOwner)
            : new UserDecision(null, "user.role_changed") { NewRole = role, EndSessions = true };
    }

    public static UserDecision Close(UserAccount user, int otherActiveOwners)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Status == UserStatus.Closed)
        {
            return UserDecision.Unchanged;
        }

        return IsLastOwner(user, otherActiveOwners)
            ? UserDecision.Refuse(LastOwner)
            : new UserDecision(null, "user.closed") { Closed = true, EndSessions = true };
    }

    public static UserDecision Reopen(UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Status == UserStatus.Closed ? new UserDecision(null, "user.reopened") { Closed = false } : UserDecision.Unchanged;
    }

    public static UserDecision RenewInvitation(UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Status == UserStatus.Invited
            ? new UserDecision(null, "user.reinvited") { NewLink = InvitationLifetime }
            : UserDecision.Refuse(WrongState);
    }

    /// <summary>B-33: only someone who never signed in is removed; everyone else is closed and keeps their records.</summary>
    public static UserDecision CancelInvitation(UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Status == UserStatus.Invited
            ? new UserDecision(null, "user.invitation_cancelled") { Remove = true }
            : UserDecision.Refuse(WrongState);
    }

    public static UserDecision CreatePasswordLink(UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Status == UserStatus.Active
            ? new UserDecision(null, "user.reset_link_created") { NewLink = PasswordLinkLifetime }
            : UserDecision.Refuse(WrongState);
    }

    public static Result<UserAccount> ToUser(Result<UserChange> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return change.IsSuccess ? Result<UserAccount>.Ok(change.Value!.User) : Result<UserAccount>.Fail(change.Error!);
    }

    public static Result<UserLinkResult> ToLink(Result<UserChange> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return change.IsSuccess
            ? Result<UserLinkResult>.Ok(new UserLinkResult(change.Value!.User, change.Value.Key!, change.Value.ExpiresAt!.Value))
            : Result<UserLinkResult>.Fail(change.Error!);
    }

    internal static void RoleField<T>(AbstractValidator<T> validator, Func<T, Role?> role) =>
        validator.RuleFor(c => role(c)).Must(r => r is { } value && Enum.IsDefined(value)).WithMessage("Rol seçin.").OverridePropertyName("role");

    internal static bool LooksLikeEmail(string? input)
    {
        var parts = (input ?? string.Empty).Trim().Split('@');
        return parts.Length == 2 && parts[0].Length > 0 && !parts.Any(p => p.Any(char.IsWhiteSpace))
            && parts[1].Contains('.', StringComparison.Ordinal) && !parts[1].StartsWith('.') && !parts[1].EndsWith('.');
    }

    // An invited Owner has no password yet and cannot run the organization: only active ones count (R-4).
    private static bool IsLastOwner(UserAccount user, int otherActiveOwners) =>
        user is { Role: Role.Owner, Status: UserStatus.Active } && otherActiveOwners == 0;
}
