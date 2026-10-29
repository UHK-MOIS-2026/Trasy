using Microsoft.AspNetCore.Identity;

namespace Trasy.Api.Modules.Identity;

public class AppUser : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 100;

    public string? DisplayName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
