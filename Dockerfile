# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NutritionApi.slnx ./
COPY src/NutritionApi/NutritionApi.csproj src/NutritionApi/
COPY src/NutritionApi.Data/NutritionApi.Data.csproj src/NutritionApi.Data/
COPY src/NutritionApi.Worker/NutritionApi.Worker.csproj src/NutritionApi.Worker/
RUN dotnet restore src/NutritionApi/NutritionApi.csproj && dotnet restore src/NutritionApi.Worker/NutritionApi.Worker.csproj
COPY src/ src/
RUN dotnet publish src/NutritionApi/NutritionApi.csproj -c Release -o /app/api --no-restore \
 && dotnet publish src/NutritionApi.Worker/NutritionApi.Worker.csproj -c Release -o /app/worker --no-restore

# ---------- api ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app/api ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "NutritionApi.dll"]

# ---------- worker ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=build /app/worker ./
ENTRYPOINT ["dotnet", "NutritionApi.Worker.dll"]
