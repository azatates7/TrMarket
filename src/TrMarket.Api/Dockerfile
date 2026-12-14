# Build context: repository root (Directory.*.props and the Common/Data projects are needed).
# docker build -f src/TrMarket.Api/Dockerfile -t trmarket-api .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/TrMarket.Api/TrMarket.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# curl: docker compose healthcheck polls /healthz with it (not in the aspnet image).
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 TZ=Europe/Istanbul TRMARKET_LOG_DIR=/app/logs
EXPOSE 8080
ENTRYPOINT ["dotnet", "TrMarket.Api.dll"]
