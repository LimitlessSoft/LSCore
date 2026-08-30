FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/SampleApps/AuthPermission/Sample.AuthPermission.Api/Sample.AuthPermission.Api.csproj", "src/SampleApps/AuthPermission/Sample.AuthPermission.Api/"]
RUN dotnet restore "src/SampleApps/AuthPermission/Sample.AuthPermission.Api/Sample.AuthPermission.Api.csproj"
COPY . .
WORKDIR "/src/src/SampleApps/AuthPermission/Sample.AuthPermission.Api"
RUN dotnet build "Sample.AuthPermission.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "Sample.AuthPermission.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Sample.AuthPermission.Api.dll"]
