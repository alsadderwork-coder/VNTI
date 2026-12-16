using Vnti.Business.Api.Common.Hosting;
using Vnti.Business.TrinidadAndTobago;

// TT's Business host (ADR-044): adapters to TT's outside systems, served over gRPC to the TT deployments.
await BusinessHost.RunAsync(args, new TrinidadAndTobagoIntegrations());
