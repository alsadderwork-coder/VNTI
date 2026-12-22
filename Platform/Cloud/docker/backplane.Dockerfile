# One image for every .NET process of the local stack (main and integration hosts, Business hosts, simulation,
# admin: console, migrations, dev setup).
# Build context: repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY global.json Directory.Build.props Directory.Packages.props Vnti.slnx .editorconfig ./
COPY Platform/Backplane Platform/Backplane
COPY Platform/Business Platform/Business
COPY Platform/Simulation Platform/Simulation
# ADR-063: the home service shares the Doc 9303 chip protocols with the phone.
COPY Platform/Mobile/Vnti.Mrtd Platform/Mobile/Vnti.Mrtd
COPY Platform/Cloud/trust Platform/Cloud/trust
RUN set -e; \
    for p in Vnti.Api.Main Vnti.Api.Integration Vnti.Api.Operator Vnti.Admin; do \
      dotnet publish "Platform/Backplane/$p/$p.csproj" -c Release -o "/out/$p"; \
    done; \
    for c in Jamaica TrinidadAndTobago Barbados Guyana Bahamas Haiti Suriname Belize Jordan Kenya Rwanda Uganda Ghana Nigeria Senegal CoteDIvoire Angola Zambia SouthAfrica; do \
      dotnet publish "Platform/Business/Vnti.Business.$c/Vnti.Business.$c.csproj" -c Release -o "/out/Vnti.Business.$c"; \
    done; \
    dotnet publish Platform/Simulation/Vnti.Simulation.Api/Vnti.Simulation.Api.csproj -c Release -o /out/Vnti.Simulation.Api

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Kerberos library that Npgsql probes for at connect time; without it every start logs a load error.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /out /app
COPY Platform/Cloud/docker/run.sh Platform/Cloud/docker/migrate.sh /app/
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# Numeric (the image's app user, 1654), so Kubernetes runAsNonRoot can verify it.
USER $APP_UID
ENTRYPOINT ["/bin/sh", "/app/run.sh"]
