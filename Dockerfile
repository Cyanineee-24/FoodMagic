# Food Magic: container image for Render (or any Docker host).

# 1) Build stage: uses the .NET 10 SDK to compile and publish the app.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/FoodMagic/ src/FoodMagic/
RUN dotnet publish src/FoodMagic/FoodMagic.csproj -c Release -o /app

# 2) Run stage: a smaller image with only the ASP.NET runtime.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
ENV PORT=8080
EXPOSE 8080

CMD ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT} exec dotnet FoodMagic.dll"]