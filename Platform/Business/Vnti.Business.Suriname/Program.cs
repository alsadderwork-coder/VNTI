using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Suriname;

// SR's Business host (ADR-044): adapters to SR's outside systems, served over gRPC to the SR deployments.
await BusinessHost.RunAsync(args, new SurinameIntegrations());
