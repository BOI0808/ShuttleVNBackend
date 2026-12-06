using Microsoft.AspNetCore.Antiforgery;

namespace ShuttleVNBackend.Api.Services;

public sealed class CsrfTokenService(IAntiforgery antiforgery)
{
    public const string RequestCookieName = "XSRF-TOKEN";
    public const string AntiforgeryCookieName = "shuttlevn.antiforgery";
    public const string HeaderName = "X-CSRF-TOKEN";
    public const string AuthCookieName = "shuttlevn.auth";
    public const string BookingScopeCookieName = "shuttlevn.booking-scope";

    public void IssueTokens(HttpContext context)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        if (string.IsNullOrEmpty(tokens.RequestToken))
            return;

        context.Response.Cookies.Append(RequestCookieName, tokens.RequestToken, new CookieOptions
        {
            HttpOnly = false,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Path = "/"
        });
    }
}

