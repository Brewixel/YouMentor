FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["NotificationService/NotificationService.csproj", "NotificationService/"]
COPY ["Contracts/Contracts.csproj", "Contracts/"]

RUN dotnet restore "NotificationService/NotificationService.csproj"

COPY . .

WORKDIR "/src/NotificationService"

RUN dotnet publish "NotificationService.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false


FROM build AS migration-build
RUN dotnet tool install dotnet-ef --version 10.0.4 --tool-path /tools
RUN ConnectionStrings__DefaultConnection="Host=localhost;Database=notifications;Username=postgres" \
    /tools/dotnet-ef migrations bundle --configuration Release --output /app/migrate

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "NotificationService.dll"]

FROM runtime AS release
COPY --from=migration-build /app/migrate /app/migrate

FROM runtime AS final
