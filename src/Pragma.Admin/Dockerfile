# ==============================================================================
# Pragma LMS - MVC Admin Portal Dockerfile (.NET 10)
# (Context: Repository Root)
# ==============================================================================

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Pragma.Domain/Pragma.Domain.csproj", "src/Pragma.Domain/"]
COPY ["src/Pragma.Application/Pragma.Application.csproj", "src/Pragma.Application/"]
COPY ["src/Pragma.Admin/Pragma.Admin.csproj", "src/Pragma.Admin/"]

RUN dotnet restore "src/Pragma.Admin/Pragma.Admin.csproj"

COPY ["src/Pragma.Domain/", "src/Pragma.Domain/"]
COPY ["src/Pragma.Application/", "src/Pragma.Application/"]
COPY ["src/Pragma.Admin/", "src/Pragma.Admin/"]

WORKDIR "/src/src/Pragma.Admin"
RUN dotnet publish "Pragma.Admin.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

# Install curl for container healthcheck
USER root
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
USER $APP_UID

ENTRYPOINT ["dotnet", "Pragma.Admin.dll"]
