FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY FlowOS.sln ./
COPY Directory.Build.props ./
COPY src/ ./src/
COPY tests/ ./tests/
COPY tools/ ./tools/

RUN dotnet restore FlowOS.sln
RUN dotnet publish ./src/Web/FlowOS.Web/FlowOS.Web.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "FlowOS.Web.dll"]
