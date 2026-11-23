FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY backend/shubcord/app.Domain/app.Domain.csproj app.Domain/
COPY backend/shubcord/app.Application/app.Application.csproj app.Application/
COPY backend/shubcord/worker.Domain/worker.Domain.csproj worker.Domain/
COPY backend/shubcord/worker.Application/worker.Application.csproj worker.Application/
COPY backend/shubcord/worker.Infrastructure/worker.Infrastructure.csproj worker.Infrastructure/
COPY backend/shubcord/worker.Host/worker.Host.csproj worker.Host/
RUN dotnet restore worker.Host/worker.Host.csproj

COPY backend/shubcord/ ./
RUN dotnet publish worker.Host/worker.Host.csproj --no-restore -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./

USER 10001:10001
ENV ASPNETCORE_HTTP_PORTS=80
EXPOSE 80
ENTRYPOINT ["dotnet", "worker.Host.dll"]
