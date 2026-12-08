FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY backend/PriorityDelivery.Api/PriorityDelivery.Api.csproj backend/PriorityDelivery.Api/
RUN dotnet restore backend/PriorityDelivery.Api
COPY backend backend
RUN dotnet publish backend/PriorityDelivery.Api -c Release -o /out --no-restore
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
RUN mkdir /app/keys && chown app:app /app/keys
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "PriorityDelivery.Api.dll"]
