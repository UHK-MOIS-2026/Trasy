using Microsoft.AspNetCore.Identity;

namespace Trasy.Api.Modules.Identity;

/// <summary>
/// Czech texts for ASP.NET Core Identity errors (registration, password rules, …), which the frontend shows as-is.
/// Error codes stay the same; only descriptions change. The UI is Czech-only until other languages are added.
/// </summary>
public sealed class CzechIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => Error(nameof(DefaultError), "Došlo k neznámé chybě.");
    public override IdentityError ConcurrencyFailure() => Error(nameof(ConcurrencyFailure), "Údaje mezitím změnil někdo jiný. Zkuste to znovu.");
    public override IdentityError PasswordMismatch() => Error(nameof(PasswordMismatch), "Heslo není správné.");
    public override IdentityError InvalidToken() => Error(nameof(InvalidToken), "Odkaz nebo kód je neplatný nebo mu vypršela platnost.");
    public override IdentityError RecoveryCodeRedemptionFailed() => Error(nameof(RecoveryCodeRedemptionFailed), "Obnovovací kód není platný.");
    public override IdentityError LoginAlreadyAssociated() => Error(nameof(LoginAlreadyAssociated), "Tento externí účet je už propojený s jiným uživatelem.");
    public override IdentityError InvalidUserName(string? userName) => Error(nameof(InvalidUserName), $"Uživatelské jméno „{userName}“ není platné.");
    public override IdentityError InvalidEmail(string? email) => Error(nameof(InvalidEmail), $"E-mail „{email}“ není platný.");
    public override IdentityError DuplicateUserName(string userName) => Error(nameof(DuplicateUserName), $"Účet s e-mailem {userName} už existuje.");
    public override IdentityError DuplicateEmail(string email) => Error(nameof(DuplicateEmail), $"Účet s e-mailem {email} už existuje.");
    public override IdentityError InvalidRoleName(string? role) => Error(nameof(InvalidRoleName), $"Název role „{role}“ není platný.");
    public override IdentityError DuplicateRoleName(string role) => Error(nameof(DuplicateRoleName), $"Role „{role}“ už existuje.");
    public override IdentityError UserAlreadyHasPassword() => Error(nameof(UserAlreadyHasPassword), "Uživatel už má nastavené heslo.");
    public override IdentityError UserLockoutNotEnabled() => Error(nameof(UserLockoutNotEnabled), "Pro tohoto uživatele není zapnuté blokování účtu.");
    public override IdentityError UserAlreadyInRole(string role) => Error(nameof(UserAlreadyInRole), $"Uživatel už má roli „{role}“.");
    public override IdentityError UserNotInRole(string role) => Error(nameof(UserNotInRole), $"Uživatel nemá roli „{role}“.");
    public override IdentityError PasswordTooShort(int length) => Error(nameof(PasswordTooShort), $"Heslo musí mít alespoň {length} znaků.");
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => Error(nameof(PasswordRequiresUniqueChars), $"Heslo musí obsahovat alespoň {uniqueChars} různých znaků.");
    public override IdentityError PasswordRequiresNonAlphanumeric() => Error(nameof(PasswordRequiresNonAlphanumeric), "Heslo musí obsahovat alespoň jeden speciální znak (např. ! ? # *).");
    public override IdentityError PasswordRequiresDigit() => Error(nameof(PasswordRequiresDigit), "Heslo musí obsahovat alespoň jednu číslici (0–9).");
    public override IdentityError PasswordRequiresLower() => Error(nameof(PasswordRequiresLower), "Heslo musí obsahovat alespoň jedno malé písmeno (a–z).");
    public override IdentityError PasswordRequiresUpper() => Error(nameof(PasswordRequiresUpper), "Heslo musí obsahovat alespoň jedno velké písmeno (A–Z).");

    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };
}
