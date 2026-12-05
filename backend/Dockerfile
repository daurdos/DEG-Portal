FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY DegPortal.Api.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Шрифты с кириллицей и казахскими буквами для PDF сертификатов
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core libfontconfig1 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
# Папка для ключей шифрования сессий (на неё монтируется том)
RUN mkdir -p /keys && chown app:app /keys
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_GCHeapHardLimit=0xC800000 \
    DOTNET_TieredPGO=0
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "DegPortal.Api.dll"]
