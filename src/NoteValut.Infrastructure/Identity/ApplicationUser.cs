using Microsoft.AspNetCore.Identity;

namespace NoteValut.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
}
