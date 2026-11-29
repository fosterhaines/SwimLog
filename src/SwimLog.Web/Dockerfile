# Build context is the repository root (see docker-compose.yml).
# Pinned to the same SDK as global.json (and the runtime it ships), so the Mac and the image
# build alike. To upgrade: install the new SDK, then bump global.json and both tags together.
FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build
WORKDIR /src
COPY src/SwimLog.Web/SwimLog.Web.csproj src/SwimLog.Web/
RUN dotnet restore src/SwimLog.Web/SwimLog.Web.csproj
COPY src/SwimLog.Web/ src/SwimLog.Web/
# No --no-restore: the restore above only sees the .csproj, and the package that carries
# _framework/blazor.web.js is only added once the SDK sees the .razor files. Without it the app
# renders but nothing on a page responds (no Blazor script).
RUN dotnet publish src/SwimLog.Web/SwimLog.Web.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.10 AS final
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SwimLog.Web.dll"]
