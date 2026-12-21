namespace RosterSensei.Application.Common;

// Passwords for accounts that sign in without Steam. Length is what makes a password hard to guess, so there
// are no rules about digits, capitals or symbols; the login limits and the lockout stop guessing online.
// The maximum only keeps hashing cheap.
public static class PasswordRules
{
    public const int MinLength = 10;
    public const int MaxLength = 128;
}
