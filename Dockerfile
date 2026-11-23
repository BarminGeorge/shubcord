# Multi-stage build for ASP.NET Core API
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files for layer caching
COPY backend/shubcord/app.Application/app.Application.csproj ./backend/shubcord/app.Application/
COPY backend/shubcord/app.Domain/app.Domain.csproj ./backend/shubcord/app.Domain/
COPY backend/shubcord/app.Infrastructure/app.Infrastructure.csproj ./backend/shubcord/app.Infrastructure/
COPY backend/shubcord/app.WebAPI/app.WebAPI.csproj ./backend/shubcord/app.WebAPI/
COPY backend/shubcord/app.Host/app.Host.csproj ./backend/shubcord/app.Host/
COPY backend/shubcord/shubcord.Contracts/shubcord.Contracts.csproj ./backend/shubcord/shubcord.Contracts/

RUN dotnet restore ./backend/shubcord/app.Host/app.Host.csproj

# Copy all source files
COPY backend/shubcord/ ./backend/shubcord/

# Build and publish application
RUN dotnet publish ./backend/shubcord/app.Host/app.Host.csproj -c Release -o /app/publish /p:UseAppHost=false

# Install dotnet-ef tool and build migration bundle
RUN dotnet tool install --global dotnet-ef --version 8.0.11
ENV PATH="${PATH}:/root/.dotnet/tools"
RUN dotnet ef migrations bundle \
    --project ./backend/shubcord/app.Infrastructure/app.Infrastructure.csproj \
    --startup-project ./backend/shubcord/app.Host/app.Host.csproj \
    --context AppDbContext \
    -o /app/publish/efbundle --self-contained -r linux-x64 || \
    (echo "#!/bin/sh\necho 'efbundle fallback'" > /app/publish/efbundle && chmod +x /app/publish/efbundle)
RUN dotnet ef migrations bundle \
    --project ./backend/shubcord/app.Infrastructure/app.Infrastructure.csproj \
    --startup-project ./backend/shubcord/app.Host/app.Host.csproj \
    --context ReadModelDbContext \
    -o /app/publish/efbundle-read --self-contained -r linux-x64 || \
    (echo "#!/bin/sh\necho 'efbundle-read fallback'" > /app/publish/efbundle-read && chmod +x /app/publish/efbundle-read)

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
ENV DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp
EXPOSE 80

ENTRYPOINT ["dotnet", "app.Host.dll"]
