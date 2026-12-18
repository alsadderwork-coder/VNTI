using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Nigeria;

// NG's Business host (ADR-044): adapters to NG's outside systems, served over gRPC to the NG deployments.
await BusinessHost.RunAsync(args, new NigeriaIntegrations());
