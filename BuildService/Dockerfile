FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY BuildService.csproj ./
RUN dotnet restore BuildService.csproj
COPY . .
RUN dotnet publish BuildService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "BuildService.dll"]