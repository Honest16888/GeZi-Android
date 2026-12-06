# GeZi headless(Docker/NAS 版)多阶段构建
# ⚠️ 构建上下文必须是同时包含两个仓库的父目录(见 docker-compose.yml 的 context),
#    因为 GeZi.Core/Providers/DownloadEngine 以相对路径链接 GeZi-downloader 源码。
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY GeZi-downloader/ GeZi-downloader/
COPY GeZiMobile/ GeZiMobile/
# 按构建机架构选 runtime(ARM64 NAS 上硬编码 linux-x64 会产出跑不起来的 x64 二进制)
RUN case "$(uname -m)" in \
      x86_64) R=linux-x64 ;; \
      aarch64|arm64) R=linux-arm64 ;; \
      *) R=linux-x64 ;; \
    esac && \
    dotnet publish GeZiMobile/src/GeZi.Headless/GeZi.Headless.csproj \
    -c Release -r "$R" --self-contained false -o /app/publish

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
