# Load test bots. Build context: repository root.  Test box only:
#   docker run --rm --network host hadal-loadtest --url http://127.0.0.1:19001 --bots 100 --minutes 5 --cleanup
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY shared/Directory.Build.props shared/
COPY shared/HADAL.Shared/ shared/HADAL.Shared/
COPY server/Hadal.LoadTest/ server/Hadal.LoadTest/
RUN dotnet publish server/Hadal.LoadTest/Hadal.LoadTest.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Hadal.LoadTest.dll"]
