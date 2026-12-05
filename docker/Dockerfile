# GeZi headless(Docker/NAS 版)多阶段构建
# ⚠️ 构建上下文必须是同时包含两个仓库的父目录(见 docker-compose.yml 的 context),
#    因为 GeZi.Core/Providers/DownloadEngine 以相对路径链接 GeZi-downloader 源码。
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY GeZi-downloader/ GeZi-downloader/
COPY GeZiMobile/ GeZiMobile/
RUN dotnet publish GeZiMobile/src/GeZi.Headless/GeZi.Headless.csproj \
    -c Release -r linux-x64 --self-contained false -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV GEZI_DATA=/data \
    GEZI_OUT=/downloads \
    GEZI_PORT=49527 \
    DOTNET_EnableDiagnostics=0
EXPOSE 49527
VOLUME ["/data", "/downloads"]

ENTRYPOINT ["dotnet", "GeZi.Headless.dll"]
