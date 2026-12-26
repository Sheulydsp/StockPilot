FROM node:24-alpine AS frontend-build
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src
COPY backend/StockPilot.Domain/StockPilot.Domain.csproj backend/StockPilot.Domain/
COPY backend/StockPilot.Application/StockPilot.Application.csproj backend/StockPilot.Application/
COPY backend/StockPilot.Infrastructure/StockPilot.Infrastructure.csproj backend/StockPilot.Infrastructure/
COPY backend/StockPilot.Api/StockPilot.Api.csproj backend/StockPilot.Api/
RUN dotnet restore backend/StockPilot.Api/StockPilot.Api.csproj
COPY backend/ backend/
COPY --from=frontend-build /src/frontend/dist backend/StockPilot.Api/wwwroot
RUN dotnet publish backend/StockPilot.Api/StockPilot.Api.csproj --configuration Release --no-restore --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=backend-build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys
ENTRYPOINT ["dotnet", "StockPilot.Api.dll"]
