using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Zambia;

// ZM's Business host (ADR-044): adapters to ZM's outside systems, served over gRPC to the ZM deployments.
await BusinessHost.RunAsync(args, new ZambiaIntegrations());
