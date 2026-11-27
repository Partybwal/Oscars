#See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
USER app
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Oscars/Oscars.csproj", "Oscars/"]
RUN dotnet restore "./Oscars/./Oscars.csproj"
COPY . .
WORKDIR "/src/Oscars"
RUN dotnet build "./Oscars.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Oscars.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
# Folder for the login-cookie encryption keys. Mount a volume here (e.g. -v oscars-keys:/keys)
# so logins survive container updates.
USER root
RUN mkdir -p /keys && chown app:app /keys
USER app
ENV DataProtectionKeysPath=/keys
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Oscars.dll"]