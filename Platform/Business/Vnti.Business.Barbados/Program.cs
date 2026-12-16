using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Barbados;

// BB's Business host (ADR-044): adapters to BB's outside systems, served over gRPC to the BB deployments.
await BusinessHost.RunAsync(args, new BarbadosIntegrations());
