FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY shared/shubcord.Contracts/shubcord.Contracts.csproj shared/shubcord.Contracts/
COPY worker/worker.Domain/worker.Domain.csproj worker/worker.Domain/
COPY worker/worker.Application/worker.Application.csproj worker/worker.Application/
COPY worker/worker.Infrastructure/worker.Infrastructure.csproj worker/worker.Infrastructure/
COPY worker/worker.Host/worker.Host.csproj worker/worker.Host/
RUN dotnet restore worker/worker.Host/worker.Host.csproj

COPY shared/ shared/
COPY worker/ worker/
RUN dotnet publish worker/worker.Host/worker.Host.csproj --no-restore -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./

USER 10001:10001
ENV ASPNETCORE_HTTP_PORTS=80
EXPOSE 80
ENTRYPOINT ["dotnet", "worker.Host.dll"]
