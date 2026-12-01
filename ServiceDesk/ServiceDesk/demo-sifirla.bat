@echo off
rem ───── DEMO VERITABANINI SIFIRLAMA (Windows) ─────────────────────────────
rem Veritabanini siler, migration'lari bastan uygular ve ornek veriyi uretir.
rem Kullanim:
rem   demo-sifirla.bat          -> varsayilan hacim (yaklasik 18 talep)
rem   demo-sifirla.bat 1000     -> 1000 talep (yuk denemesi, SDS-354)
rem DIKKAT: veritabanindaki butun veri kalici olarak silinir.

cd /d "%~dp0"
rem Sadece .NET 9/10 kuruluysa da net8 araclari calissin
set DOTNET_ROLL_FORWARD=Major

set TALEP=%~1
if "%TALEP%"=="" set TALEP=0

echo.
echo ==========================================================
echo  DEMO VERITABANI SIFIRLAMA
echo ==========================================================
echo  Veritabani: ServiceDeskDb (localdb\MSSQLLocalDB)
if "%TALEP%"=="0" (
    echo  Uretilecek talep sayisi: varsayilan hacim
) else (
    echo  Uretilecek talep sayisi: %TALEP%
)
echo.
echo  Bu islem veritabanindaki BUTUN veriyi kalici olarak siler:
echo  talepler, kullanicilar, ekler, denetim kayitlari.
echo  Geri alinamaz.
echo ==========================================================
echo.

set ONAY=
set /p ONAY="Devam etmek icin E yazip Enter'a bas (iptal icin Enter): "
if /i not "%ONAY%"=="E" goto :iptal

echo.
echo [1/5] dotnet-ef araci kontrol ediliyor...
dotnet tool restore
if errorlevel 1 (
    echo Yerel arac yuklenemedi, dotnet-ef global olarak kuruluyor...
    dotnet tool install --global dotnet-ef --version 8.0.10 >nul 2>&1
    dotnet tool update --global dotnet-ef --version 8.0.10 >nul 2>&1
)
dotnet ef --version >nul 2>&1 || goto :arac_yok

echo [2/5] LocalDB baslatiliyor...
sqllocaldb start MSSQLLocalDB

echo [3/5] Veritabani siliniyor...
dotnet ef database drop --force || goto :hata

echo [4/5] Migration'lar uygulaniyor...
dotnet ef database update || goto :hata

echo [5/5] Ornek veri uretiliyor (bu adim 1000+ talepte biraz surebilir)...
set DevData__SeedTicketCount=%TALEP%
set ASPNETCORE_ENVIRONMENT=Development
rem "--seed" web sunucusunu baslatmaz: veriyi uretip cikar
dotnet run -- --seed || goto :hata

echo.
echo TAMAM! Demo veritabani sifirlandi.
echo Uygulamayi baslatmak icin:  dotnet run
pause
exit /b 0

:iptal
echo.
echo Iptal edildi. Veritabanina dokunulmadi.
pause
exit /b 0

:arac_yok
echo.
echo HATA: dotnet-ef bulunamadi.
echo Elle kurmak icin:  dotnet tool install --global dotnet-ef --version 8.0.10
echo Surum 8.0.10 olmali; EF 10 araclari model snapshot'ini bozuyor.
pause
exit /b 1

:hata
echo.
echo HATA olustu. Yukaridaki ciktiyi kopyalayip gonder.
pause
exit /b 1
