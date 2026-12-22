using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace NoteValut.Web.Auth;

public static class EntraAuthentication
{
    public const string Scheme = "Entra";
    public const string CookieScheme = "EntraCookie";

    public static AuthenticationBuilder AddNoteValutEntra(this AuthenticationBuilder auth, IConfiguration config)
    {
        var entra = config.GetSection(EntraOptions.SectionName).Get<EntraOptions>() ?? new EntraOptions();
        if (!entra.IsConfigured)
        {
            return auth;
        }

        auth.AddCookie(CookieScheme, options =>
        {
            options.Cookie.Name = "nv-entra";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.None;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
            options.SlidingExpiration = false;
        });

        auth.AddOpenIdConnect(Scheme, options =>
        {
            options.SignInScheme = CookieScheme;
            options.Authority = entra.Authority;
            options.ClientId = entra.ClientId;
            options.ClientSecret = entra.ClientSecret;
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.UsePkce = true;
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = true;
            options.MapInboundClaims = false;
            options.CallbackPath = "/signin-oidc";
            options.SignedOutCallbackPath = "/signout-callback-oidc";
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("profile");
            options.Scope.Add("email");
            options.TokenValidationParameters.NameClaimType = "name";
            options.NonceCookie.SameSite = SameSiteMode.None;
            options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.CorrelationCookie.SameSite = SameSiteMode.None;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Events = new OpenIdConnectEvents
            {
                OnRemoteFailure = context =>
                {
                    context.HandleResponse();
                    context.Response.Redirect("/login?error=entra");
                    return Task.CompletedTask;
                }
            };
        });

        return auth;
    }
}
