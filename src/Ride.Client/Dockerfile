FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/Ride.Contracts/Ride.Contracts.csproj", "src/Ride.Contracts/"]
COPY ["src/Ride.Client/Ride.Client.csproj", "src/Ride.Client/"]
RUN dotnet restore "src/Ride.Client/Ride.Client.csproj"
COPY . .
WORKDIR /src/src/Ride.Client
RUN dotnet publish "Ride.Client.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "Ride.Client.dll"]
