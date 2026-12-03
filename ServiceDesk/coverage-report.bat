@echo off
REM ===================================================================
REM  Tum birim + entegrasyon testlerini calistirir ve kapsam raporu uretir.
REM  Rapor: TestResults\CoverageReport\index.html
REM  Ilk calistirmada reportgenerator araci (dotnet global tool) kurulur.
REM ===================================================================
chcp 65001 >nul
cd /d "%~dp0"

if exist TestResults rmdir /s /q TestResults

dotnet test ServiceDesk.Tests\ServiceDesk.Tests.csproj --settings ServiceDesk.Tests\coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
if errorlevel 1 (
    echo.
    echo Testlerde hata var. Yukaridaki ciktiyi kontrol edin.
    exit /b 1
)

dotnet tool update --global dotnet-reportgenerator-globaltool >nul 2>&1 || dotnet tool install --global dotnet-reportgenerator-globaltool
reportgenerator -reports:"TestResults\**\coverage.cobertura.xml" -targetdir:"TestResults\CoverageReport" -reporttypes:"Html;TextSummary"

echo.
type TestResults\CoverageReport\Summary.txt
start "" "TestResults\CoverageReport\index.html"
