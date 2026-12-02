FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/Ride.Contracts/Ride.Contracts.csproj", "src/Ride.Contracts/"]
COPY ["src/Ride.Api/Ride.Api.csproj", "src/Ride.Api/"]
RUN dotnet restore "src/Ride.Api/Ride.Api.csproj"
COPY . .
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
