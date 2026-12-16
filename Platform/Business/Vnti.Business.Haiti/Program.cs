using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Haiti;

// HT's Business host (ADR-044): adapters to HT's outside systems, served over gRPC to the HT deployments.
await BusinessHost.RunAsync(args, new HaitiIntegrations());
