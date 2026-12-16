using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Bahamas;

// BS's Business host (ADR-044): adapters to BS's outside systems, served over gRPC to the BS deployments.
await BusinessHost.RunAsync(args, new BahamasIntegrations());
