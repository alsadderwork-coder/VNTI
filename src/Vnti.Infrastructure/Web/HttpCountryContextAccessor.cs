using Microsoft.AspNetCore.Http;
using Vnti.Application.Security;

namespace Vnti.Infrastructure.Web;

public sealed class HttpCountryContextAccessor(IHttpContextAccessor httpContextAccessor) : ICountryContextAccessor
{
    internal const string ItemKey = "vnti.country-context";

    public CountryContext? Current => httpContextAccessor.HttpContext?.Items[ItemKey] as CountryContext;
}
