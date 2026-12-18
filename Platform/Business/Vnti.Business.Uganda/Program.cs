using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Uganda;

// UG's Business host (ADR-044): adapters to UG's outside systems, served over gRPC to the UG deployments.
await BusinessHost.RunAsync(args, new UgandaIntegrations());
