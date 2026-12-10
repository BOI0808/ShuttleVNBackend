using Microsoft.AspNetCore.Antiforgery;
using ShuttleVNBackend.Api.Common;
using ShuttleVNBackend.Api.Services;

namespace ShuttleVNBackend.Api.Middlewares;

public sealed class CsrfProtectionMiddleware(
    RequestDelegate next,
    ILogger<CsrfProtectionMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        CsrfTokenService csrfTokenService)
    {
        if (IsExemptPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        var method = context.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
        {
            if (ShouldIssueOnSafeRequest(context))
                csrfTokenService.IssueTokens(context);
        }
        else if (IsUnsafeMethod(method) && RequiresCsrfValidation(context))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException ex)
            {
                logger.LogWarning(ex, "CSRF validation failed for {Method} {Path}", method, context.Request.Path);
                // Cookies encrypted with a retired key ring can never validate.
                // Drop them so the next safe request issues a usable token instead
                // of leaving the client stuck at 403 until the cookie expires.
                context.Response.Cookies.Delete(CsrfTokenService.AntiforgeryCookieName);
                context.Response.Cookies.Delete(CsrfTokenService.RequestCookieName);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(
                    ApiResponseFactory.Failure<object>("Invalid or missing CSRF token."),
                    context.RequestAborted);
                return;
            }
        }

        await next(context);
    }

    private static bool IsExemptPath(PathString path) =>
        path.StartsWithSegments("/health") ||
        path.StartsWithSegments("/openapi") ||
        path.StartsWithSegments("/metrics");

    private static bool ShouldIssueOnSafeRequest(HttpContext context) =>
        !context.Request.Cookies.ContainsKey(CsrfTokenService.RequestCookieName) ||
        !context.Request.Cookies.ContainsKey(CsrfTokenService.AntiforgeryCookieName) ||
        context.Request.Path.Equals("/api/auth/me", StringComparison.OrdinalIgnoreCase);

    private static bool IsUnsafeMethod(string method) =>
        HttpMethods.IsPost(method) ||
        HttpMethods.IsPut(method) ||
        HttpMethods.IsPatch(method) ||
        HttpMethods.IsDelete(method);

    private static bool RequiresCsrfValidation(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true ||
        context.Request.Cookies.ContainsKey(CsrfTokenService.AuthCookieName) ||
        context.Request.Cookies.ContainsKey(CsrfTokenService.BookingScopeCookieName);
}

