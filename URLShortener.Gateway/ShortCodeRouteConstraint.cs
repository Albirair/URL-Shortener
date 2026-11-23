using Microsoft.AspNetCore.Routing;
using URLShortener.Contracts;

namespace URLShortener.Gateway;

/// <summary>Matches only codes in the supported fixed-width alphabet.</summary>
public sealed class ShortCodeRouteConstraint : IRouteConstraint
{
    /// <inheritdoc />
    public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values,
        RouteDirection routeDirection) =>
        values.TryGetValue(routeKey, out var value)
        && value is string code
        && ShortCodeCodec.TryDecode(code, out _);
}
