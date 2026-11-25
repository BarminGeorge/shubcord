FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY shared/shubcord.Contracts/shubcord.Contracts.csproj shared/shubcord.Contracts/
COPY realtime/realtime.Host/realtime.Host.csproj realtime/realtime.Host/
RUN dotnet restore realtime/realtime.Host/realtime.Host.csproj
COPY shared/ shared/
COPY realtime/ realtime/
RUN dotnet publish realtime/realtime.Host/realtime.Host.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=80
EXPOSE 80
COPY --from=build /out/ ./
USER 10001:10001
ENTRYPOINT ["dotnet", "realtime.Host.dll"]
