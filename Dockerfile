FROM node:24-bookworm-slim AS client
WORKDIR /app/client
COPY client/package*.json ./
RUN npm ci
COPY client/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY src/AwgPortal.Api/AwgPortal.Api.csproj src/AwgPortal.Api/
RUN dotnet restore src/AwgPortal.Api/AwgPortal.Api.csproj
COPY src/AwgPortal.Api/ src/AwgPortal.Api/
RUN dotnet publish src/AwgPortal.Api/AwgPortal.Api.csproj --no-restore -c Release -o /publish -p:SkipClientBuild=true

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish .
COPY --from=client /app/client/dist/ ./wwwroot/
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "AwgPortal.Api.dll"]
