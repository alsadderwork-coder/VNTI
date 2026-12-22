using Vnti.Api.Common;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Operator;
using Vnti.Core.Domain.Enums;
using Vnti.Di;

// Vnti.Api.Operator (ADR-073): the platform operator's own service, outside every country deployment. Nodes in operator
// collection mode open checkouts here; the operator's payment provider posts its events here; operator staff see what
// was collected, prepare settlement statements and edit the shared traveller home page content.
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiOperator();
builder.Services.AddVntiControllers(StoreKind.Operator, VntiHost.Main, typeof(OperatorApiEntryPoint).Assembly);

var app = builder.Build();
app.UseVntiForwardedHeaders(app.Configuration);
app.UseVntiProblems();
app.UseAuthentication();
app.UseRateLimiter();
app.MapVntiWellKnown();
app.MapControllers();

await app.RunAsync();
