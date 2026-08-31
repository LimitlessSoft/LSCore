FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/SampleApps/ApiClient/Sample.ApiClient.Backend.Api/Sample.ApiClient.Backend.Api.csproj", "src/SampleApps/ApiClient/Sample.ApiClient.Backend.Api/"]
RUN dotnet restore "src/SampleApps/ApiClient/Sample.ApiClient.Backend.Api/Sample.ApiClient.Backend.Api.csproj"
COPY . .
WORKDIR "/src/src/SampleApps/ApiClient/Sample.ApiClient.Backend.Api"
RUN dotnet build "Sample.ApiClient.Backend.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "Sample.ApiClient.Backend.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Sample.ApiClient.Backend.Api.dll"]
