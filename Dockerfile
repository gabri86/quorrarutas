FROM --platform=$BUILDPLATFORM node:24-alpine AS web
WORKDIR /repo/src/web
COPY src/web/package*.json ./
RUN npm ci
COPY src/web/ ./
RUN npm run build

# The build runs on the host's architecture and cross-compiles, so ARM images need no emulation.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /repo
COPY Directory.Build.props ./
COPY src/QuorraRutas.Web/*.csproj src/QuorraRutas.Web/
RUN dotnet restore src/QuorraRutas.Web -a $TARGETARCH
COPY src/QuorraRutas.Web/ src/QuorraRutas.Web/
COPY --from=web /repo/src/QuorraRutas.Web/wwwroot/ src/QuorraRutas.Web/wwwroot/
RUN dotnet publish src/QuorraRutas.Web -a $TARGETARCH --no-restore --no-self-contained -o /out && mkdir /empty

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out ./
COPY --from=build --chown=$APP_UID:$APP_UID /empty /data
ENV Rutas__DataFolder=/data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "QuorraRutas.Web.dll"]
