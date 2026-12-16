using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Belize;

// BZ's Business host (ADR-044): adapters to BZ's outside systems, served over gRPC to the BZ deployments.
await BusinessHost.RunAsync(args, new BelizeIntegrations());
