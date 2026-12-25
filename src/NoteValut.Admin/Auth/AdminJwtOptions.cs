namespace NoteValut.Admin.Auth;

public sealed class AdminJwtOptions
{
    public const string SectionName = "AdminJwt";

    public string Issuer { get; set; } = "NoteValut.Admin";
    public string Audience { get; set; } = "NoteValut.Admin.Console";
    public string Key { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 480;
}
