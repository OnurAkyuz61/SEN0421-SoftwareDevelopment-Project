@echo off
rem =======================================================================
rem  ServiceDesk - QA KONTROL (SDS bug-bash haftasi)
rem =======================================================================
rem  Cift tikla ya da bu klasorde:  qa-kontrol.bat
rem
rem  Sirayla yapar ve HER SEYI tek dosyaya yazar (qa-sonuc-TARIH.txt):
rem    1) Ortam bilgisi (dotnet --info, SDK listesi)
rem    2) Derleme (uygulama + test projesi)
rem    3) Butun testler (birim + entegrasyon)            -> TestResults\qa.trx
rem    4) NuGet guvenlik acigi taramasi (dolayli paketler dahil)
rem    5) Eski NuGet paketleri listesi
rem    6) Migration zinciri: BOS bir veritabaninda bastan calistirilir,
rem       sonra model <-> migration farki kontrol edilir (has-pending-model-changes).
rem       Asil veritabanina (ServiceDeskDb) DOKUNULMAZ; ayri bir deneme
rem       veritabani (ServiceDeskDb_QaMigration) acilip sonunda silinir.
rem    7) Uygulama aciksa /health
rem
rem  Bitince sonuc dosyasini ekibe / Claude'a gonder.
rem =======================================================================
setlocal EnableExtensions
chcp 65001 >nul
cd /d "%~dp0"
set DOTNET_ROLL_FORWARD=Major
set DOTNET_CLI_TELEMETRY_OPTOUT=1

for /f %%i in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmm"') do set TS=%%i
set OUT=%~dp0qa-sonuc-%TS%.txt
set HATA=0

echo ServiceDesk QA kontrolu - %DATE% %TIME% > "%OUT%"
echo Sonuc dosyasi: %OUT%
echo.

echo [1/7] Ortam bilgisi...
echo. >> "%OUT%"
echo ===== 1. ORTAM ===== >> "%OUT%"
dotnet --version >> "%OUT%" 2>&1
dotnet --list-sdks >> "%OUT%" 2>&1
dotnet --list-runtimes >> "%OUT%" 2>&1

echo [2/7] Derleme...
echo. >> "%OUT%"
echo ===== 2. DERLEME ===== >> "%OUT%"
dotnet build ServiceDesk.Tests\ServiceDesk.Tests.csproj -nologo -v q >> "%OUT%" 2>&1
if errorlevel 1 (
    set HATA=1
    echo     DERLEME BASARISIZ - ayrinti sonuc dosyasinda
    echo !!! DERLEME BASARISIZ >> "%OUT%"
    goto :ozet
)
echo     derleme tamam

echo [3/7] Testler (birkac dakika surebilir)...
echo. >> "%OUT%"
echo ===== 3. TESTLER ===== >> "%OUT%"
dotnet test ServiceDesk.Tests\ServiceDesk.Tests.csproj --no-build -nologo --logger "trx;LogFileName=qa.trx" --logger "console;verbosity=normal" >> "%OUT%" 2>&1
if errorlevel 1 (
    set HATA=1
    echo     BAZI TESTLER BASARISIZ - ayrinti sonuc dosyasinda
) else (
    echo     butun testler gecti
)

echo [4/7] NuGet guvenlik acigi taramasi...
echo. >> "%OUT%"
echo ===== 4. NUGET GUVENLIK ACIGI (dolayli paketler dahil) ===== >> "%OUT%"
dotnet list ServiceDesk\ServiceDesk.csproj package --vulnerable --include-transitive >> "%OUT%" 2>&1
dotnet list ServiceDesk.Tests\ServiceDesk.Tests.csproj package --vulnerable --include-transitive >> "%OUT%" 2>&1

echo [5/7] Eski paketler...
echo. >> "%OUT%"
echo ===== 5. ESKI PAKETLER ===== >> "%OUT%"
dotnet list ServiceDesk\ServiceDesk.csproj package --outdated >> "%OUT%" 2>&1

echo [6/7] Migration zinciri (bos veritabaninda)...
echo. >> "%OUT%"
echo ===== 6. MIGRATION ZINCIRI ===== >> "%OUT%"
pushd ServiceDesk
dotnet tool restore >> "%OUT%" 2>&1
sqllocaldb start MSSQLLocalDB >> "%OUT%" 2>&1
set "ConnectionStrings__DefaultConnection=Server=(localdb)\MSSQLLocalDB;Database=ServiceDeskDb_QaMigration;Trusted_Connection=True;TrustServerCertificate=True"
echo --- deneme veritabani siliniyor (varsa) >> "%OUT%"
dotnet ef database drop --force >> "%OUT%" 2>&1
echo --- butun migration'lar bastan uygulaniyor >> "%OUT%"
dotnet ef database update >> "%OUT%" 2>&1
if errorlevel 1 (
    set HATA=1
    echo     MIGRATION ZINCIRI BASARISIZ
    echo !!! MIGRATION ZINCIRI BASARISIZ >> "%OUT%"
) else (
    echo     migration zinciri bos veritabaninda tamam
)
echo --- migration listesi >> "%OUT%"
dotnet ef migrations list >> "%OUT%" 2>&1
echo --- model ile migration'lar arasinda fark var mi? >> "%OUT%"
dotnet ef migrations has-pending-model-changes >> "%OUT%" 2>&1
if errorlevel 1 (
    set HATA=1
    echo     MODELDE MIGRATION'A YANSIMAMIS DEGISIKLIK VAR
    echo !!! Model degisikligi migration'a yansimamis: dotnet ef migrations add ... gerekli >> "%OUT%"
) else (
    echo     model ve migration'lar uyumlu
)
echo --- deneme veritabani siliniyor >> "%OUT%"
dotnet ef database drop --force >> "%OUT%" 2>&1
set "ConnectionStrings__DefaultConnection="
popd

echo [7/7] /health (uygulama aciksa)...
echo. >> "%OUT%"
echo ===== 7. /health ===== >> "%OUT%"
curl -s -m 5 http://localhost:5220/health >> "%OUT%" 2>&1
if errorlevel 1 echo uygulama calismiyor - atlandi >> "%OUT%"
echo. >> "%OUT%"

:ozet
echo. >> "%OUT%"
if "%HATA%"=="0" (
    echo SONUC: TAMAM >> "%OUT%"
    echo.
    echo SONUC: TAMAM
) else (
    echo SONUC: SORUN VAR - yukaridaki !!! satirlarina bak >> "%OUT%"
    echo.
    echo SONUC: SORUN VAR - %OUT% dosyasini ac
)
echo.
echo Sonuc dosyasi: %OUT%
echo Test ayrintisi: %~dp0ServiceDesk.Tests\TestResults\qa.trx
pause
endlocal
