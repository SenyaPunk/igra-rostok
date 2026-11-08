# Pure C# tests

Run with .NET 8, C# 9, NUnit 3:

```sh
dotnet test Tools/CoreTests/CoreTests.csproj --configuration Release
```

The project compiles the actual Unity Core sources and all EditMode test sources.
No UnityEngine assembly is referenced. Build output and the NuGet cache are not committed.
