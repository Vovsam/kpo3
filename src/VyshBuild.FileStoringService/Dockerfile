FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/VyshBuild.Contracts/VyshBuild.Contracts.csproj src/VyshBuild.Contracts/
COPY src/VyshBuild.FileStoringService/VyshBuild.FileStoringService.csproj src/VyshBuild.FileStoringService/
RUN dotnet restore src/VyshBuild.FileStoringService/VyshBuild.FileStoringService.csproj

COPY src/VyshBuild.Contracts/ src/VyshBuild.Contracts/
COPY src/VyshBuild.FileStoringService/ src/VyshBuild.FileStoringService/
RUN dotnet publish src/VyshBuild.FileStoringService/VyshBuild.FileStoringService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080
ENV STORAGE_PATH=/app/data
EXPOSE 8080

ENTRYPOINT ["dotnet", "VyshBuild.FileStoringService.dll"]
