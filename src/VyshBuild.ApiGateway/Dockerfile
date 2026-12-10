FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/VyshBuild.Contracts/VyshBuild.Contracts.csproj src/VyshBuild.Contracts/
COPY src/VyshBuild.ApiGateway/VyshBuild.ApiGateway.csproj src/VyshBuild.ApiGateway/
RUN dotnet restore src/VyshBuild.ApiGateway/VyshBuild.ApiGateway.csproj

COPY src/VyshBuild.Contracts/ src/VyshBuild.Contracts/
COPY src/VyshBuild.ApiGateway/ src/VyshBuild.ApiGateway/
RUN dotnet publish src/VyshBuild.ApiGateway/VyshBuild.ApiGateway.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080
ENV FILE_STORING_URL=http://file-storing:8080
ENV FILE_ANALYSIS_URL=http://file-analysis:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "VyshBuild.ApiGateway.dll"]
