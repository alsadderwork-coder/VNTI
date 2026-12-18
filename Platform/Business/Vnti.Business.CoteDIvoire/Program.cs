using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.CoteDIvoire;

// CI's Business host (ADR-044): adapters to CI's outside systems, served over gRPC to the CI deployments.
await BusinessHost.RunAsync(args, new CoteDIvoireIntegrations());
