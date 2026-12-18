using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.SouthAfrica;

// ZA's Business host (ADR-044): adapters to ZA's outside systems, served over gRPC to the ZA deployments.
await BusinessHost.RunAsync(args, new SouthAfricaIntegrations());
