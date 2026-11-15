using System.ComponentModel.DataAnnotations;

namespace Trasy.Web.Models;

public sealed record CurrentUserDto(Guid Id, string Email, string? DisplayName, DateTimeOffset CreatedAt);

public sealed record AuthResult(bool Succeeded, string? Error = null)
{
    public static AuthResult Success { get; } = new(true);
    public static AuthResult Failure(string error) => new(false, error);
}

public class LoginForm
{
    [Required(ErrorMessage = "Zadejte e-mail.")]
    [EmailAddress(ErrorMessage = "Zadejte platnou e-mailovou adresu.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Zadejte heslo.")]
    public string Password { get; set; } = "";
}

public sealed class RegisterForm : LoginForm
{
    [Required(ErrorMessage = "Heslo zopakujte.")]
    [Compare(nameof(Password), ErrorMessage = "Zadaná hesla se neshodují.")]
    public string ConfirmPassword { get; set; } = "";
}
