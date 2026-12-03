#!/usr/bin/env bash
# ═══════════════════════════════════════════════════════════════════════
#  ServiceDesk — QA KONTROL (macOS / Linux) — qa-kontrol.bat'ın karşılığı
# ═══════════════════════════════════════════════════════════════════════
#  Kullanım (ServiceDesk klasöründe):
#     chmod +x qa-kontrol.sh
#     ./qa-kontrol.sh
#
#  Migration adımı için SQL Server gerekir (LocalDB yalnızca Windows'ta).
#  Docker ile:  docker compose -f ../docker-compose.sqlserver.yml up -d
#  Ardından bu script, deneme veritabanını o sunucuda açıp siler.
#  SQL Server yoksa migration adımı atlanır; diğer adımlar çalışır.
# ═══════════════════════════════════════════════════════════════════════
set -u
cd "$(dirname "$0")" || exit 1
export DOTNET_ROLL_FORWARD=Major
export DOTNET_CLI_TELEMETRY_OPTOUT=1

TS="$(date +%Y%m%d-%H%M)"
OUT="$(pwd)/qa-sonuc-$TS.txt"
HATA=0
SQL_SIFRE="${SQL_SIFRE:-Guclu_Sifre1}"

baslik() { printf '\n===== %s =====\n' "$1" >> "$OUT"; echo "$1"; }

echo "ServiceDesk QA kontrolü - $(date)" > "$OUT"

baslik "1. ORTAM"
{ dotnet --version; dotnet --list-sdks; dotnet --list-runtimes; uname -a; } >> "$OUT" 2>&1

baslik "2. DERLEME"
if ! dotnet build ServiceDesk.Tests/ServiceDesk.Tests.csproj -nologo -v q >> "$OUT" 2>&1; then
    echo "!!! DERLEME BAŞARISIZ" | tee -a "$OUT"; HATA=1
else
    baslik "3. TESTLER"
    if ! dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj --no-build -nologo \
         --logger "trx;LogFileName=qa.trx" --logger "console;verbosity=normal" >> "$OUT" 2>&1; then
        echo "!!! BAZI TESTLER BAŞARISIZ" | tee -a "$OUT"; HATA=1
    else
        echo "    bütün testler geçti"
    fi
fi

baslik "4. NUGET GÜVENLİK AÇIĞI (dolaylı paketler dahil)"
dotnet list ServiceDesk/ServiceDesk.csproj package --vulnerable --include-transitive >> "$OUT" 2>&1
dotnet list ServiceDesk.Tests/ServiceDesk.Tests.csproj package --vulnerable --include-transitive >> "$OUT" 2>&1

baslik "5. ESKİ PAKETLER"
dotnet list ServiceDesk/ServiceDesk.csproj package --outdated >> "$OUT" 2>&1

baslik "6. MIGRATION ZİNCİRİ (boş veritabanında)"
if (exec 3<>/dev/tcp/127.0.0.1/1433) 2>/dev/null; then
    pushd ServiceDesk >/dev/null
    dotnet tool restore >> "$OUT" 2>&1
    export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=ServiceDeskDb_QaMigration;User Id=sa;Password=$SQL_SIFRE;TrustServerCertificate=True"
    dotnet ef database drop --force >> "$OUT" 2>&1
    if dotnet ef database update >> "$OUT" 2>&1; then
        echo "    migration zinciri boş veritabanında tamam"
    else
        echo "!!! MIGRATION ZİNCİRİ BAŞARISIZ" | tee -a "$OUT"; HATA=1
    fi
    dotnet ef migrations list >> "$OUT" 2>&1
    if dotnet ef migrations has-pending-model-changes >> "$OUT" 2>&1; then
        echo "    model ve migration'lar uyumlu"
    else
        echo "!!! Model değişikliği migration'a yansımamış" | tee -a "$OUT"; HATA=1
    fi
    dotnet ef database drop --force >> "$OUT" 2>&1
    unset ConnectionStrings__DefaultConnection
    popd >/dev/null
else
    echo "SQL Server (localhost:1433) yok; migration adımı atlandı. Bkz. README → macOS / Linux" | tee -a "$OUT"
fi

baslik "7. /health"
curl -s -m 5 http://localhost:5220/health >> "$OUT" 2>&1 || echo "uygulama çalışmıyor - atlandı" >> "$OUT"

echo >> "$OUT"
if [ "$HATA" = "0" ]; then echo "SONUÇ: TAMAM" | tee -a "$OUT"; else echo "SONUÇ: SORUN VAR - $OUT" | tee -a "$OUT"; fi
echo "Sonuç dosyası: $OUT"
exit $HATA
