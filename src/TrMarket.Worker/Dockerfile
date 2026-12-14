# Build context: repository root (Directory.*.props and the Common/Data/Logger projects are needed).
# docker build -f src/TrMarket.Worker/Dockerfile -t trmarket-worker .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/TrMarket.Worker/TrMarket.Worker.csproj -c Release -o /app

# aspnet, not runtime: TrMarket.Logger references the ASP.NET Core shared framework (middleware, NLog.Web).
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV TZ=Europe/Istanbul TRMARKET_LOG_DIR=/app/logs
ENTRYPOINT ["dotnet", "TrMarket.Worker.dll"]
