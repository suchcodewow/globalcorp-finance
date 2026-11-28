# syntax=docker/dockerfile:1
# Globalcorp Finance API. Tests run in the pipeline's Test step, not here.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/Finance.Api/Finance.Api.csproj src/Finance.Api/
RUN dotnet restore src/Finance.Api/Finance.Api.csproj
COPY src/ src/
RUN dotnet publish src/Finance.Api/Finance.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# Chiseled: no shell or package manager, runs as non-root UID 1654 ("app").
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
LABEL org.opencontainers.image.title="globalcorp-finance" \
      org.opencontainers.image.description="Globalcorp Finance API (accounts, transactions, transfers)"
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0 \
    DOTNET_GCHeapHardLimitPercent=0x4B \
    STORAGE_MODE=memory
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Finance.Api.dll"]
