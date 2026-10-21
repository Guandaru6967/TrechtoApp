$ErrorActionPreference = "Stop"
dotnet restore .\Trechto.TestAutomation.sln
dotnet build .\Trechto.TestAutomation.sln -c Release
