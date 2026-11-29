# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy shared build properties and project files first for restore layer caching
COPY Directory.Build.props ./
COPY src/Eterna.Domain/Eterna.Domain.csproj src/Eterna.Domain/
COPY src/Eterna.Application/Eterna.Application.csproj src/Eterna.Application/
COPY src/Eterna.Infrastructure/Eterna.Infrastructure.csproj src/Eterna.Infrastructure/
COPY src/Eterna.Web/Eterna.Web.csproj src/Eterna.Web/

RUN dotnet restore src/Eterna.Web/Eterna.Web.csproj

# Copy application source and publish Release output
COPY src/ src/

RUN dotnet publish src/Eterna.Web/Eterna.Web.csproj \
    --configuration Release \
    --no-restore \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0

EXPOSE 8080

COPY --from=build /app/publish ./

USER app

ENTRYPOINT ["dotnet", "Eterna.Web.dll"]
