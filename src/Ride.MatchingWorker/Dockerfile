FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/Ride.Contracts/Ride.Contracts.csproj", "src/Ride.Contracts/"]
COPY ["src/Ride.MatchingWorker/Ride.MatchingWorker.csproj", "src/Ride.MatchingWorker/"]
RUN dotnet restore "src/Ride.MatchingWorker/Ride.MatchingWorker.csproj"
COPY . .
WORKDIR /src/src/Ride.MatchingWorker
RUN dotnet publish "Ride.MatchingWorker.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
RUN mkdir -p /data && chown -R $APP_UID:$APP_UID /data
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8081
EXPOSE 8081
USER $APP_UID
ENTRYPOINT ["dotnet", "Ride.MatchingWorker.dll"]
