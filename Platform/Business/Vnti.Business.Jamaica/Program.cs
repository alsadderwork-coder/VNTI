using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Jamaica;

// JM's Business host (ADR-044): adapters to JM's outside systems, served over gRPC to the JM deployments.
await BusinessHost.RunAsync(args, new JamaicaIntegrations());
