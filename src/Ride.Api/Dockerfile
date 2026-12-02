FROM node:22-alpine AS web-build
WORKDIR /web
COPY ["src/Ride.Api/WebAssets/package.json", "src/Ride.Api/WebAssets/package-lock.json", "./"]
RUN npm ci
COPY ["src/Ride.Api/WebAssets/", "./"]
RUN npm run build -- /web/dist

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/Ride.Contracts/Ride.Contracts.csproj", "src/Ride.Contracts/"]
COPY ["src/Ride.Api/Ride.Api.csproj", "src/Ride.Api/"]
RUN dotnet restore "src/Ride.Api/Ride.Api.csproj"
COPY . .
COPY --from=web-build /web/dist /src/src/Ride.Api/wwwroot
WORKDIR /src/src/Ride.Api
RUN dotnet publish "Ride.Api.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
RUN mkdir -p /data && chown -R $APP_UID:$APP_UID /data
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Ride.Api.dll"]
