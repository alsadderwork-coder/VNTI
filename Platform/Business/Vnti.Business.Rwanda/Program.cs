using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Rwanda;

// RW's Business host (ADR-044): adapters to RW's outside systems, served over gRPC to the RW deployments.
await BusinessHost.RunAsync(args, new RwandaIntegrations());
