using Microsoft.AspNetCore.Http;
using Vnti.Core.Services.Security;

namespace Vnti.Api.Common;

public sealed class HttpCountryContextAccessor(IHttpContextAccessor httpContextAccessor) : ICountryContextAccessor
{
    public const string ItemKey = "vnti.country-context";

    public CountryContext? Current => httpContextAccessor.HttpContext?.Items[ItemKey] as CountryContext;
}
