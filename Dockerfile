# TechStore : image de l'application ASP.NET Core MVC 8
# Étape 1 : compilation et publication
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY TechStore/TechStore.csproj TechStore/
RUN dotnet restore TechStore/TechStore.csproj
COPY TechStore/ TechStore/
RUN dotnet publish TechStore/TechStore.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Étape 2 : image d'exécution légère
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "TechStore.dll"]
