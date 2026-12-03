#!/usr/bin/env bash
# ───── KURULUM (macOS / Linux) ───────────────────────────────────────────────
# kurulum.bat dosyasının macOS / Linux karşılığı. Yaptığı işler:
#   1) NuGet paketlerini indirir
#   2) dotnet-ef aracını (8.0.10) hazırlar
#   3) Model değişikliği varsa yeni migration üretir (Code First)
#   4) Veritabanını günceller
#
# Kullanım:
#   chmod +x kurulum.sh
#   ./kurulum.sh
# Ardından:  dotnet run
#
# ───── VERİTABANI BAĞLANTISI (ÖNEMLİ) ────────────────────────────────────────
# appsettings.json'daki varsayılan bağlantı dizesi SQL Server LocalDB'yi
# gösterir:
#     Server=(localdb)\MSSQLLocalDB;Database=ServiceDeskDb;...
# LocalDB yalnızca Windows'ta vardır. macOS / Linux'ta iki yol var:
#
# A) Docker içinde SQL Server (projede kod değişikliği gerektirmez)
#       docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=Guclu_Sifre1" \
#         -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
#    Sonra bu betiği çalıştırmadan önce:
#       export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=ServiceDeskDb;User Id=sa;Password=Guclu_Sifre1;TrustServerCertificate=True"
#
# B) SQLite (Docker istemiyorsanız; Program.cs'te sağlayıcı değişmelidir)
#    Program.cs içindeki opt.UseSqlServer(...) satırı opt.UseSqlite(...) olarak
#    değiştirilir ve Microsoft.EntityFrameworkCore.Sqlite paketi eklenir.
#    Entegrasyon testleri zaten bellekte SQLite ile çalışıyor; aynı yaklaşım.
#       export ConnectionStrings__DefaultConnection="Data Source=ServiceDeskDb.sqlite"
#    Not: Migration'lar SQL Server için üretildiğinden SQLite'ta yeniden
#    üretilmeleri gerekir. Hızlı deneme için A seçeneği daha az iş çıkarır.

set -u

cd "$(dirname "$0")" || exit 1

# Sadece .NET 9/10 kuruluysa da net8 araçları çalışsın
export DOTNET_ROLL_FORWARD=Major

hata() {
    echo
    echo "HATA olustu: $1"
    echo "Yukarıdaki çıktıyı kopyalayıp gönderin."
    exit 1
}

if ! command -v dotnet >/dev/null 2>&1; then
    echo "HATA: dotnet bulunamadı."
    echo ".NET SDK 8 kurun: https://dotnet.microsoft.com/download/dotnet/8.0"
    exit 1
fi

# ───── Platform notu ────────────────────────────────────────────────────────
# kurulum.bat'taki "sqllocaldb start MSSQLLocalDB" adımı burada çalıştırılamaz;
# sessizce atlamak yerine neden atlandığını söylüyoruz.
ISLETIM="$(uname -s)"
echo "[0/4] Platform: $ISLETIM"
echo "      LocalDB adımı atlandı: LocalDB yalnızca Windows'ta çalışır."
if [ "${ConnectionStrings__DefaultConnection:-}" = "" ]; then
    echo "      UYARI: ConnectionStrings__DefaultConnection tanımlı değil."
    echo "      appsettings.json'daki LocalDB adresiyle bağlantı kurulamaz."
    echo "      Bu dosyanın başındaki A / B seçeneklerinden birini uygulayın."
else
    echo "      Bağlantı dizesi ortam değişkeninden alınacak."
fi

echo "[1/4] NuGet paketleri yükleniyor..."
dotnet restore || hata "paketler indirilemedi"

echo "[2/4] dotnet-ef aracı yükleniyor..."
if ! dotnet tool restore; then
    echo "      Yerel araç yüklenemedi, dotnet-ef global olarak kuruluyor..."
    dotnet tool install --global dotnet-ef --version 8.0.10 >/dev/null 2>&1
    dotnet tool update --global dotnet-ef --version 8.0.10 >/dev/null 2>&1
    export PATH="$PATH:$HOME/.dotnet/tools"
fi
if ! dotnet ef --version >/dev/null 2>&1; then
    echo
    echo "HATA: dotnet-ef bulunamadı."
    echo "Elle kurmak için: dotnet tool install --global dotnet-ef --version 8.0.10"
    echo "Sürüm 8.0.10 olmalı; EF 10 araçları model snapshot'ını bozuyor."
    exit 1
fi

echo "[3/4] Model değişikliği var mı kontrol ediliyor (Code First)..."
# has-pending-model-changes: bekleyen değişiklik YOKSA 0, VARSA sıfırdan farklı
# çıkış kodu döner. (kurulum.bat ile aynı mantık.)
if dotnet ef migrations has-pending-model-changes >/dev/null 2>&1; then
    echo "      Model güncel, yeni migration gerekmiyor."
else
    TS="$(date +%Y%m%d%H%M)"
    echo "      Yeni migration olusturuluyor: Guncelleme_$TS"
    dotnet ef migrations add "Guncelleme_$TS" || hata "migration üretilemedi"
fi

echo "[4/4] Veritabanı güncelleniyor..."
dotnet ef database update || hata "veritabanı güncellenemedi"

echo
echo "TAMAM! Uygulamayı başlatmak için bu klasörde:  dotnet run"
