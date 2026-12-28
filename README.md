# Fight Club TC Editor

Windowsos FiveM timecycle-szerkesztő, égbolt-, felhő-, köd- és fénybeállításokhoz.

## Fordítás

A fordításhoz Windows és .NET 8 SDK szükséges.

    dotnet build FightClub_TC.csproj -c Release

## Futtatás

    dotnet run --project FightClub_TC.csproj

## Önálló Windows build

    dotnet publish FightClub_TC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true

A fordítási kimenet az obj és bin könyvtárakba kerül.
