using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace PoolScoreboard.Overlay.Security;

/// <summary>
/// Refuses the requests a browser makes on another site's behalf, because nothing else can: the control API's
/// routes are GETs (Stream Deck's built-in "Website" action cannot send a body or another verb), and a GET with a
/// side effect is exactly what a browser will issue from a page that never asked permission —
/// <c>&lt;img src="http://127.0.0.1:51234/api/control/score/home/add"&gt;</c> on any open tab scores a point, and the
/// browser blocks only the response, not the mutation. The loopback bind keeps the machine off the network; it says
/// nothing about what the machine's own browser can reach.
/// <para>
/// The rule is an allowlist on what browsers volunteer about the request rather than a blocklist on sites, because a
/// blocklist is a list of the attacker's addresses. A browser that sends <c>Sec-Fetch-Site</c> is allowed only when it
/// says the request is the page's own (<c>same-origin</c>) or was typed/bookmarked rather than fetched
/// (<c>none</c>); <c>same-site</c> is refused as well as <c>cross-site</c>, since another page on this machine's
/// <c>localhost</c> — a dev server on another port — is a different origin that happens to share a site. An older
/// browser without fetch metadata is judged by its <c>Origin</c> instead, which has to name a loopback host: a
/// rebinding page sends its own name back in both <c>Host</c> and <c>Origin</c>, and only the second is not forgeable
/// by the page.
/// </para>
/// <para>
/// A client that sends neither header is not a browser and is let through untouched, which is what keeps the Stream
/// Deck working: its Website action is a plain HTTP request from the Stream Deck app, with no <c>Origin</c> and no
/// <c>Sec-Fetch-*</c>. That is also why the routes stay GETs — turning them into POSTs to dodge the fault would have
/// broken every documented profile button, and would not have stopped a cross-site form POST anyway.
/// </para>
/// </summary>
internal static class CrossSiteGuard
{
    private const string FetchSiteHeader = "Sec-Fetch-Site";
    private const string OriginHeader = "Origin";

    private const string Refusal =
        "This request was refused because it came from another site. The control API and the overlay's write routes " +
        "are for the Stream Deck, the overlay pages this app serves, and programs on this machine.";

    /// <summary>
    /// Puts the check in front of every route. It is added before the endpoints are mapped but runs after routing,
    /// so the path and method are the ones a route will see.
    /// </summary>
    public static IApplicationBuilder UseCrossSiteGuard(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (IsStateChanging(context.Request) && !IsBrowserRequestAllowed(context.Request))
            {
                var request = context.Request;
                Trace.TraceWarning(
                    $"Refused a cross-site {request.Method} {request.Path} " +
                    $"(Sec-Fetch-Site: '{request.Headers[FetchSiteHeader]}', Origin: '{request.Headers[OriginHeader]}').");

                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync(Refusal);
                return;
            }

            await next();
        });

    /// <summary>
    /// Whether a request can change what the overlay shows. Every <c>/api/control</c> route is one by design, because
    /// they are GETs; every other route is judged by its method, so the cue-ball page's two POSTs are covered and a
    /// verb added later is covered without a list to keep in step.
    /// </summary>
    private static bool IsStateChanging(HttpRequest request)
    {
        if (request.Path.StartsWithSegments("/api/control"))
            return true;

        return !(HttpMethods.IsGet(request.Method)
                 || HttpMethods.IsHead(request.Method)
                 || HttpMethods.IsOptions(request.Method));
    }

    /// <summary>
    /// Reads are deliberately not checked: the state pages are what an <c>EventSource</c> polls, no CORS header lets a
    /// foreign page read the body, and what it would find is on the stream already. Only writes are the fault.
    /// </summary>
    private static bool IsBrowserRequestAllowed(HttpRequest request)
    {
        var fetchSite = request.Headers[FetchSiteHeader].ToString();
        if (fetchSite.Length > 0)
            return fetchSite is "same-origin" or "none";

        var origin = request.Headers[OriginHeader].ToString();
        if (origin.Length > 0)
            return IsLoopbackOrigin(origin);

        return true;
    }

    /// <summary>
    /// A page served from this machine's own loopback is the operator's (the app's pages, a local test harness); a
    /// page served from anywhere else names a host that is not loopback, whatever it resolved to.
    /// </summary>
    private static bool IsLoopbackOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme is not ("http" or "https"))
            return false;

        return uri.Host is "localhost" or "127.0.0.1" or "::1" or "[::1]";
    }
}
