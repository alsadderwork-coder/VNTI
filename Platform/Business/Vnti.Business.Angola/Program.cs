using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Angola;

// AO's Business host (ADR-044): adapters to AO's outside systems, served over gRPC to the AO deployments.
await BusinessHost.RunAsync(args, new AngolaIntegrations());
