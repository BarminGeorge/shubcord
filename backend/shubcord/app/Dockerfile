# Multi-stage build for ASP.NET Core API
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files for layer caching
COPY shared/shubcord.Contracts/shubcord.Contracts.csproj shared/shubcord.Contracts/
COPY app/app.Domain/app.Domain.csproj app/app.Domain/
COPY app/app.Application/app.Application.csproj app/app.Application/
COPY app/app.Infrastructure/app.Infrastructure.csproj app/app.Infrastructure/
COPY app/app.WebAPI/app.WebAPI.csproj app/app.WebAPI/
COPY app/app.Host/app.Host.csproj app/app.Host/

RUN dotnet restore app/app.Host/app.Host.csproj

# Copy all source files
COPY shared/ shared/
COPY app/ app/

# Build and publish application
RUN dotnet publish app/app.Host/app.Host.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Ensure non-root user (UID 10001) as required by cluster security context
RUN groupadd -g 10001 appgroup && \
    useradd -u 10001 -g appgroup -s /bin/false appuser && \
    mkdir -p /app /tmp && \
    chown -R appuser:appgroup /app /tmp

COPY --from=build --chown=appuser:appgroup /app/publish ./

USER 10001
ENV ASPNETCORE_HTTP_PORTS=80
EXPOSE 80

ENTRYPOINT ["dotnet", "app.Host.dll"]
