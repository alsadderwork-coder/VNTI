using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.Jordan;

// JO's Business host (ADR-044): adapters to JO's outside systems, served over gRPC to the JO deployments.
await BusinessHost.RunAsync(args, new JordanIntegrations());
