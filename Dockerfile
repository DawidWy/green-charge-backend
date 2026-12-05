# syntax=docker/dockerfile:1

# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so the layer is cached until a project file changes.
COPY Directory.Build.props GreenCharge.slnx ./
COPY src/GreenCharge.Domain/GreenCharge.Domain.csproj src/GreenCharge.Domain/
COPY src/GreenCharge.Infrastructure/GreenCharge.Infrastructure.csproj src/GreenCharge.Infrastructure/
COPY src/GreenCharge.Api/GreenCharge.Api.csproj src/GreenCharge.Api/
# PublishReadyToRun must be set at restore too, so the crossgen package is downloaded.
RUN dotnet restore src/GreenCharge.Api/GreenCharge.Api.csproj -r linux-x64 -p:PublishReadyToRun=true

COPY src/ src/
RUN dotnet publish src/GreenCharge.Api/GreenCharge.Api.csproj \
        -c Release \
        -r linux-x64 \
        --self-contained false \
        --no-restore \
        -p:PublishReadyToRun=true \
        -o /app

# ---- runtime ----
# Chiseled: no shell, no package manager, non-root user (app, UID 1654), listens on 8080.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS final
WORKDIR /app

# Chiseled images ship without tzdata; UkTime needs Europe/London.
COPY --from=build /usr/share/zoneinfo/Europe/London /usr/share/zoneinfo/Europe/London

COPY --from=build /app .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "GreenCharge.Api.dll"]
