using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Kenya;

// KE's Business host (ADR-044): adapters to KE's outside systems, served over gRPC to the KE deployments.
await BusinessHost.RunAsync(args, new KenyaIntegrations());
