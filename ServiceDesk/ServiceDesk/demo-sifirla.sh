#!/usr/bin/env bash
# ───── DEMO VERİTABANINI SIFIRLAMA (macOS / Linux) ───────────────────────────
# Veritabanını siler, migration'ları baştan uygular ve örnek veriyi üretir.
#
# Kullanım:
#   ./demo-sifirla.sh           -> varsayılan hacim (yaklaşık 18 talep)
#   ./demo-sifirla.sh 1000      -> 1000 talep (yük denemesi, SDS-354)
#
# DİKKAT: veritabanındaki bütün veri kalıcı olarak silinir.
#
# Bağlantı dizesi: appsettings.json içindeki varsayılan değer Windows'a özgü
# SQL Server LocalDB'yi gösterir ve macOS / Linux'ta çalışmaz. Ayrıntı ve
# alternatifler için kurulum.sh dosyasının başındaki açıklamaya bakın.
# Bu betik, ortam değişkeni ile verilmiş bir bağlantı dizesi varsa onu kullanır:
#   export ConnectionStrings__DefaultConnection="Server=localhost,1433;..."

set -u

cd "$(dirname "$0")" || exit 1

# Sadece .NET 9/10 kuruluysa da net8 araçları çalışsın
export DOTNET_ROLL_FORWARD=Major

TALEP="${1:-0}"

if ! [[ "$TALEP" =~ ^[0-9]+$ ]]; then
    echo "HATA: talep sayısı bir tam sayı olmalı. Örnek: ./demo-sifirla.sh 1000"
    exit 1
fi

hata() {
    echo
    echo "HATA olustu: $1"
    echo "Yukarıdaki çıktıyı kopyalayıp gönderin."
    exit 1
}

echo
echo "=========================================================="
echo " DEMO VERİTABANI SIFIRLAMA"
echo "=========================================================="
if [ "$TALEP" = "0" ]; then
    echo " Üretilecek talep sayısı: varsayılan hacim"
else
    echo " Üretilecek talep sayısı: $TALEP"
fi
echo
echo " Bu işlem veritabanındaki BÜTÜN veriyi kalıcı olarak siler:"
echo " talepler, kullanıcılar, ekler, denetim kayıtları."
echo " Geri alınamaz."
echo "=========================================================="
echo

printf "Devam etmek için E yazıp Enter'a bas (iptal için Enter): "
read -r ONAY
case "$ONAY" in
    E|e) ;;
    *)
        echo
        echo "İptal edildi. Veritabanına dokunulmadı."
        exit 0
        ;;
esac

if [ "${ConnectionStrings__DefaultConnection:-}" = "" ]; then
    echo
    echo "BİLGİ: ConnectionStrings__DefaultConnection tanımlı değil."
    echo "       appsettings.json'daki LocalDB adresi macOS / Linux'ta çalışmaz."
    echo "       Bu adım bağlanamazsa kurulum.sh dosyasının başındaki açıklamaya bakın."
fi

echo
echo "[1/4] dotnet-ef aracı kontrol ediliyor..."
if ! dotnet tool restore; then
    echo "Yerel araç yüklenemedi, dotnet-ef global olarak kuruluyor..."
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

echo "[2/4] Veritabanı siliniyor..."
dotnet ef database drop --force || hata "veritabanı silinemedi"

echo "[3/4] Migration'lar uygulanıyor..."
dotnet ef database update || hata "migration'lar uygulanamadı"

echo "[4/4] Örnek veri üretiliyor (1000+ talepte biraz sürebilir)..."
export DevData__SeedTicketCount="$TALEP"
export ASPNETCORE_ENVIRONMENT=Development
dotnet run -- --seed || hata "örnek veri üretilemedi"

echo
echo "TAMAM! Demo veritabanı sıfırlandı."
echo "Uygulamayı başlatmak için:  dotnet run"
