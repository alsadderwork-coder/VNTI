# One image for every .NET process of the local stack (home, nodes, simulators, migrator, dev setup, ops console).
# Build context: repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY global.json Directory.Build.props Directory.Packages.props Vnti.slnx .editorconfig ./
COPY Platform/Backplane Platform/Backplane
COPY Platform/Business Platform/Business
COPY Platform/Frontplane/Vnti.OpsConsole Platform/Frontplane/Vnti.OpsConsole
COPY Platform/Cloud/trust Platform/Cloud/trust
RUN set -e; \
    for p in Vnti.Api.Home Vnti.Api.Node Vnti.Simulators Vnti.Migrator Vnti.DevSetup; do \
      dotnet publish "Platform/Backplane/$p/$p.csproj" -c Release -o "/out/$p"; \
    done; \
    dotnet publish Platform/Frontplane/Vnti.OpsConsole/Vnti.OpsConsole.csproj -c Release -o /out/Vnti.OpsConsole

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Kerberos library that Npgsql probes for at connect time; without it every start logs a load error.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /out /app
COPY Platform/Cloud/docker/run.sh Platform/Cloud/docker/migrate.sh /app/
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["/bin/sh", "/app/run.sh"]
