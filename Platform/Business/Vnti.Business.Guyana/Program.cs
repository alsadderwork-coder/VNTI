using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Guyana;

// GY's Business host (ADR-044): adapters to GY's outside systems, served over gRPC to the GY deployments.
await BusinessHost.RunAsync(args, new GuyanaIntegrations());
