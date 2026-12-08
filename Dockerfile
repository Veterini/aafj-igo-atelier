# ---------- Build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/AafjIgoAtelier.Core/AafjIgoAtelier.Core.csproj src/AafjIgoAtelier.Core/
COPY src/AafjIgoAtelier.Web/AafjIgoAtelier.Web.csproj src/AafjIgoAtelier.Web/
RUN dotnet restore src/AafjIgoAtelier.Web/AafjIgoAtelier.Web.csproj
COPY src/ src/
RUN dotnet publish src/AafjIgoAtelier.Web/AafjIgoAtelier.Web.csproj -c Release -o /app --no-restore

# ---------- Exécution ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    TZ=Europe/Paris \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    Database__DataDirectory=/data \
    DisableHttpsRedirection=true
RUN mkdir -p /data && chown app:app /data
VOLUME ["/data"]
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "AafjIgoAtelier.Web.dll"]
