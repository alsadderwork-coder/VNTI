using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Ghana;

// GH's Business host (ADR-044): adapters to GH's outside systems, served over gRPC to the GH deployments.
await BusinessHost.RunAsync(args, new GhanaIntegrations());
