using Microsoft.AspNetCore.Identity;

namespace HomeImprovements.Web.Security;

/// <summary>Czech texts for the errors returned by UserManager and RoleManager.</summary>
public class CzechIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => Error(nameof(DefaultError), "Došlo k neznámé chybě.");

    public override IdentityError ConcurrencyFailure() => Error(nameof(ConcurrencyFailure), "Záznam byl mezitím změněn. Načtěte jej znovu a zkuste to ještě jednou.");

    public override IdentityError PasswordMismatch() => Error(nameof(PasswordMismatch), "Nesprávné heslo.");

    public override IdentityError InvalidToken() => Error(nameof(InvalidToken), "Neplatný token.");

    public override IdentityError RecoveryCodeRedemptionFailed() => Error(nameof(RecoveryCodeRedemptionFailed), "Obnovovací kód se nepodařilo použít.");

    public override IdentityError LoginAlreadyAssociated() => Error(nameof(LoginAlreadyAssociated), "Tento způsob přihlášení je už přiřazen jinému uživateli.");

    public override IdentityError InvalidUserName(string? userName) => Error(nameof(InvalidUserName), $"Uživatelské jméno „{userName}“ není platné. Může obsahovat jen písmena a číslice.");

    public override IdentityError InvalidEmail(string? email) => Error(nameof(InvalidEmail), $"E-mail „{email}“ není platný.");

    public override IdentityError DuplicateUserName(string userName) => Error(nameof(DuplicateUserName), $"Uživatel „{userName}“ už existuje.");

    public override IdentityError DuplicateEmail(string email) => Error(nameof(DuplicateEmail), $"E-mail „{email}“ už používá jiný uživatel.");

    public override IdentityError InvalidRoleName(string? role) => Error(nameof(InvalidRoleName), $"Název role „{role}“ není platný.");

    public override IdentityError DuplicateRoleName(string role) => Error(nameof(DuplicateRoleName), $"Role „{role}“ už existuje.");

    public override IdentityError UserAlreadyHasPassword() => Error(nameof(UserAlreadyHasPassword), "Uživatel už má nastavené heslo.");

    public override IdentityError UserLockoutNotEnabled() => Error(nameof(UserLockoutNotEnabled), "U tohoto uživatele není uzamykání povoleno.");

    public override IdentityError UserAlreadyInRole(string role) => Error(nameof(UserAlreadyInRole), $"Uživatel už má roli „{role}“.");

    public override IdentityError UserNotInRole(string role) => Error(nameof(UserNotInRole), $"Uživatel nemá roli „{role}“.");

    public override IdentityError PasswordTooShort(int length) => Error(nameof(PasswordTooShort), $"Heslo musí mít alespoň {length} znaků.");

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => Error(nameof(PasswordRequiresUniqueChars), $"Heslo musí obsahovat alespoň {uniqueChars} různých znaků.");

    public override IdentityError PasswordRequiresNonAlphanumeric() => Error(nameof(PasswordRequiresNonAlphanumeric), "Heslo musí obsahovat alespoň jeden speciální znak.");

    public override IdentityError PasswordRequiresDigit() => Error(nameof(PasswordRequiresDigit), "Heslo musí obsahovat alespoň jednu číslici (0–9).");

    public override IdentityError PasswordRequiresLower() => Error(nameof(PasswordRequiresLower), "Heslo musí obsahovat alespoň jedno malé písmeno (a–z).");

    public override IdentityError PasswordRequiresUpper() => Error(nameof(PasswordRequiresUpper), "Heslo musí obsahovat alespoň jedno velké písmeno (A–Z).");

    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };
}
