FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/Ride.Contracts/Ride.Contracts.csproj", "src/Ride.Contracts/"]
COPY ["src/Ride.NotificationService/Ride.NotificationService.csproj", "src/Ride.NotificationService/"]
RUN dotnet restore "src/Ride.NotificationService/Ride.NotificationService.csproj"
COPY . .
WORKDIR /src/src/Ride.NotificationService
RUN dotnet publish "Ride.NotificationService.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8082
EXPOSE 8082
USER $APP_UID
ENTRYPOINT ["dotnet", "Ride.NotificationService.dll"]
