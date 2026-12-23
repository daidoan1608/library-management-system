# syntax=docker/dockerfile:1
# Stage 1: build & publish
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore trước để tận dụng Docker layer cache
COPY LibraryManagement.sln ./
COPY LibraryManagement/LibraryManagement.csproj LibraryManagement/
RUN dotnet restore LibraryManagement/LibraryManagement.csproj

COPY LibraryManagement/ LibraryManagement/
RUN dotnet publish LibraryManagement/LibraryManagement.csproj -c Release -o /app/publish --no-restore

# Stage 2: runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    App__UploadDir=/app/uploads \
    TZ=Asia/Ho_Chi_Minh

RUN mkdir -p /app/uploads && chown -R $APP_UID /app/uploads
COPY --from=build /app/publish .

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "LibraryManagement.dll"]
