FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY realtime.Host/realtime.Host.csproj realtime.Host/
COPY shubcord.Contracts/shubcord.Contracts.csproj shubcord.Contracts/
COPY shubcord.Logging/shubcord.Logging.csproj shubcord.Logging/
RUN dotnet restore realtime.Host/realtime.Host.csproj
COPY realtime.Host/ realtime.Host/
COPY shubcord.Contracts/ shubcord.Contracts/
COPY shubcord.Logging/ shubcord.Logging/
RUN dotnet publish realtime.Host/realtime.Host.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=80
EXPOSE 80
COPY --from=build /out/ ./
USER 10001:10001
ENTRYPOINT ["dotnet", "realtime.Host.dll"]
