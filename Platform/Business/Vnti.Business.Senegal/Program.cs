using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Senegal;

// SN's Business host (ADR-044): adapters to SN's outside systems, served over gRPC to the SN deployments.
await BusinessHost.RunAsync(args, new SenegalIntegrations());
