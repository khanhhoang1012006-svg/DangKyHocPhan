FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY src/Registration.AuditWorker/Registration.AuditWorker.csproj src/Registration.AuditWorker/

RUN dotnet restore src/Registration.AuditWorker/Registration.AuditWorker.csproj

COPY src/Registration.AuditWorker/ src/Registration.AuditWorker/

RUN dotnet publish src/Registration.AuditWorker/Registration.AuditWorker.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0

WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "Registration.AuditWorker.dll"]
