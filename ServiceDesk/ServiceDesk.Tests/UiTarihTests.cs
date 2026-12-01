using System.Globalization;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests;

// SDS-350 — TARİH GÖSTERİMİ
//
// Veritabanındaki her tarih UTC; ekranda, CSV'de ve e-postada Türkiye
// saatiyle gösterilir. Çevrim tek yoldan (AppTime.ToLocal), biçim tek
// yerden (Ui sabitleri) gelir.
//
// Bu testler iki şeyi birden korur:
//   • Gösterim tarafı UTC'yi yerel saate ÇEVİRİYOR (3 saat geride kalmıyor).
//   • Çevrim YALNIZCA gösterimde: AppTime.UtcNow ve karşılaştırmalar UTC.
public class UiTarihTests
{
    // 1 Aralık 2026 09:30 UTC → Türkiye saatiyle 12:30 (UTC+3, yaz saati yok)
    private static readonly DateTime KisUtc = new(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);

    // 1 Temmuz: Türkiye 2016'dan beri tüm yıl UTC+3, yaz saati uygulanmıyor
    private static readonly DateTime YazUtc = new(2026, 7, 1, 9, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Tarih_saat_turkiye_saatine_cevrilir()
    {
        Assert.Equal("01.12.2026 12:30", Ui.TarihSaat(KisUtc));
        Assert.Equal("01.07.2026 12:30", Ui.TarihSaat(YazUtc));
    }

    [Fact]
    public void Gun_sinirini_gecen_saat_dogru_gune_yazilir()
    {
        // 23:30 UTC → ertesi gün 02:30
        var geceUtc = new DateTime(2026, 12, 1, 23, 30, 0, DateTimeKind.Utc);

        Assert.Equal("02.12.2026 02:30", Ui.TarihSaat(geceUtc));
        Assert.Equal("02.12.2026", Ui.Tarih(geceUtc));
    }

    [Fact]
    public void Butun_bicimler_ayni_ani_gosterir()
    {
        Assert.Equal("01.12.2026 12:30", Ui.TarihSaat(KisUtc));
        Assert.Equal("01.12.2026", Ui.Tarih(KisUtc));
        Assert.Equal("01.12 12:30", Ui.KisaTarihSaat(KisUtc));
        Assert.Equal("01.12.2026 12:30:00", Ui.TarihSaatSaniye(KisUtc));
        Assert.Equal("01.12", Ui.GunAy(KisUtc));
        Assert.Equal("01.12 12:30:00", Ui.KisaSaniyeli(KisUtc));
    }

    [Fact]
    public void Form_alanlari_iso_bicimde_ama_yerel_saatle_doldurulur()
    {
        // Tarayıcının date / datetime-local alanı yalnızca ISO okur,
        // ama GÖSTERİLEN saat yerel olmalı
        Assert.Equal("2026-12-01T12:30", Ui.FormAni(KisUtc));
        Assert.Equal("2026-12-01", Ui.FormGunu(KisUtc));
    }

    [Fact]
    public void Dosya_damgasi_yerel_saatten_uretilir()
    {
        Assert.Equal("20261201-1230", Ui.DosyaDamgasi(KisUtc));
        Assert.Equal("20261201", Ui.DosyaGunu(KisUtc));
    }

    [Fact]
    public void Bos_tarih_yer_tutucuya_doner()
    {
        Assert.Equal("-", Ui.TarihSaat((DateTime?)null));
        Assert.Equal("-", Ui.Tarih((DateTime?)null));
        Assert.Equal("-", Ui.KisaTarihSaat((DateTime?)null));
        Assert.Equal("-", Ui.TarihSaatSaniye((DateTime?)null));
        Assert.Equal("-", Ui.KisaSaniyeli((DateTime?)null));

        // Çağıran kendi yer tutucusunu verebilir
        Assert.Equal("yok", Ui.TarihSaat(null, "yok"));

        // Form alanı BOŞ kalır: "-" yazılırsa tarayıcı değeri reddeder
        Assert.Equal("", Ui.FormAni((DateTime?)null));
        Assert.Equal("", Ui.FormGunu((DateTime?)null));
    }

    [Fact]
    public void Dolu_tarih_yer_tutucuyu_kullanmaz()
    {
        Assert.Equal("01.12.2026 12:30", Ui.TarihSaat((DateTime?)KisUtc));
        Assert.Equal("01.12.2026", Ui.Tarih((DateTime?)KisUtc));
    }

    // Ay adı işletim sisteminin diline göre değişmemeli: biçimleme tr-TR ile
    [Fact]
    public void Ay_adi_her_makinede_turkce()
    {
        var onceki = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Aralık 2026", Ui.AyYil(KisUtc));
            Assert.Equal("01.12.2026 12:30", Ui.TarihSaat(KisUtc));
        }
        finally
        {
            CultureInfo.CurrentCulture = onceki;
        }
    }

    // GÖSTERİM dışına taşmamalı: AppTime.UtcNow hâlâ UTC üretiyor ve
    // ToUtc / ToLocal birbirinin tersi
    [Fact]
    public void Hesaplama_tarafi_utc_kalir()
    {
        Assert.Equal(DateTimeKind.Utc, AppTime.UtcNow.Kind);

        var yerel = AppTime.ToLocal(KisUtc);
        Assert.Equal(KisUtc, AppTime.ToUtc(yerel));

        // Saat farkı 3 saat (Türkiye kalıcı UTC+3)
        Assert.Equal(3, (yerel - KisUtc).TotalHours);
    }

    [Fact]
    public void Ui_sabitleri_tek_bicim_kaynagi()
    {
        Assert.Equal("dd.MM.yyyy HH:mm", Ui.TarihSaatBicimi);
        Assert.Equal("dd.MM.yyyy", Ui.TarihBicimi);
        Assert.Equal("dd.MM HH:mm", Ui.KisaTarihSaatBicimi);

        // Yardımcılar sabitlerle aynı sonucu üretir
        Assert.Equal(AppTime.ToLocal(KisUtc).ToString(Ui.TarihSaatBicimi, Ui.Kultur), Ui.TarihSaat(KisUtc));
    }
}
