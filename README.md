# Fight Club TC Editor

Windows FiveM timecycle editor for sky, cloud, fog, and lighting settings.

## Building

Windows and the .NET 8 SDK are required to build the project.

    dotnet build FightClub_TC.csproj -c Release

## Running

    dotnet run --project FightClub_TC.csproj

## Standalone Windows Build

    dotnet publish FightClub_TC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true

The build output is generated in the `obj` and `bin` directories.
