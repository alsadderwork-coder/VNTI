# One image for every .NET process of the local stack (main and integration hosts, Business hosts, simulation,
# admin: console, migrations, dev setup).
# Build context: repository root. Needs BuildKit (the default builder of Docker and Compose v2) for the cache mounts.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY Platform/Cloud/trust Platform/Cloud/trust
# ADR-063: the home service shares the Doc 9303 chip protocols with the phone.
COPY Platform/Mobile/Vnti.Mrtd Platform/Mobile/Vnti.Mrtd
COPY Platform/Simulation Platform/Simulation
COPY Platform/Business Platform/Business
COPY Platform/Backplane Platform/Backplane
# One publish of one solution, so shared projects are restored and compiled once and the hosts in parallel. The
# solution is made here from the project files above: Vnti.slnx also lists tests and app projects this image does not
# copy. NuGet packages stay in a cache mount between builds and are not part of the image; the restore is in the same
# step on purpose, so a pruned cache is simply filled again.
RUN --mount=type=cache,id=vnti-nuget-packages,target=/root/.nuget/packages \
    --mount=type=cache,id=vnti-nuget-http,target=/root/.local/share/NuGet/http-cache \
    set -e; \
    { echo '<Solution>'; \
      find Platform -name '*.csproj' | sort | sed 's|.*|  <Project Path="&" />|'; \
      echo '</Solution>'; } > image.slnx; \
    dotnet publish image.slnx -c Release; \
    mkdir /out; \
    for p in Vnti.Api.Main Vnti.Api.Integration Vnti.Api.Operator Vnti.Admin; do \
      mv "Platform/Backplane/$p/bin/Release/net10.0/publish" "/out/$p"; \
    done; \
    for c in Jamaica TrinidadAndTobago Barbados Guyana Bahamas Haiti Suriname Belize Jordan Kenya Rwanda Uganda Ghana Nigeria Senegal CoteDIvoire Angola Zambia SouthAfrica; do \
      mv "Platform/Business/Vnti.Business.$c/bin/Release/net10.0/publish" "/out/Vnti.Business.$c"; \
    done; \
    mv Platform/Simulation/Vnti.Simulation.Api/bin/Release/net10.0/publish /out/Vnti.Simulation.Api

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
