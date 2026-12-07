FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY StoreService.csproj ./
RUN dotnet restore StoreService.csproj
COPY . .
RUN dotnet publish StoreService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "StoreService.dll"]