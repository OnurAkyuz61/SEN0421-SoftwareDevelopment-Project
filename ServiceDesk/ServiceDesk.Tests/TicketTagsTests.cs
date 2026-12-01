using ServiceDesk.Services;

namespace ServiceDesk.Tests;

// Talep etiketlerinin normalleştirilmesi (SDS-311 / UAT D-12).
//
// Etiket serbest metindir: aynı etiketin farklı yazımları tek kayda inmezse
// liste ve raporlar aynı şeyi iki satır gösterir.
public class TicketTagsTests
{
    [Fact]
    public void Buyuk_harfli_etiketler_kucuk_harfe_cevrilir()
    {
        Assert.Equal("vpn,laptop", TicketTags.Parse("VPN, Laptop").Value);
    }

    // Türkçe küçültme: I → ı, İ → i
    [Theory]
    [InlineData("İZİN", "izin")]
    [InlineData("ACİL", "acil")]
    [InlineData("IŞIK", "ışık")]
    [InlineData("Ağ Sorunu", "ağ sorunu")]
    public void Turkce_karakterler_dogru_kucultulur(string girilen, string beklenen)
    {
        Assert.Equal(beklenen, TicketTags.Parse(girilen).Value);
    }

    [Fact]
    public void Ayni_etiket_iki_kez_girilirse_bir_kez_durur()
    {
        Assert.Equal("vpn,laptop", TicketTags.Parse("VPN, laptop ,vpn, LAPTOP").Value);
    }

    // Aradaki fazla boşluk da normalleştirilmezse "ağ   sorunu" ile
    // "ağ sorunu" iki ayrı etiket sayılıyordu.
    [Fact]
    public void Aradaki_fazla_bosluk_teke_indirilir_ve_tekrar_sayilmaz()
    {
        Assert.Equal("ağ sorunu", TicketTags.Normalize("  Ağ   Sorunu  "));
        Assert.Equal("ağ sorunu", TicketTags.Parse("  Ağ   Sorunu  , ağ sorunu ").Value);
    }

    [Fact]
    public void Bos_giris_etiket_uretmez()
    {
        Assert.Null(TicketTags.Parse("").Value);
        Assert.Null(TicketTags.Parse(null).Value);
        Assert.Null(TicketTags.Parse("  ,  , ").Value);
    }

    [Fact]
    public void Etiket_sayisi_sinirini_asarsa_hata_doner()
    {
        var cok = string.Join(",", Enumerable.Range(1, TicketTags.MaxTags + 1).Select(i => $"e{i}"));
        var (value, error) = TicketTags.Parse(cok);

        Assert.Null(value);
        Assert.Equal($"En fazla {TicketTags.MaxTags} etiket girilebilir.", error);
    }

    [Fact]
    public void Tek_etiket_cok_uzunsa_hata_doner()
    {
        var (value, error) = TicketTags.Parse(new string('a', TicketTags.MaxTagLength + 1));

        Assert.Null(value);
        Assert.Equal($"Bir etiket en fazla {TicketTags.MaxTagLength} karakter olabilir.", error);
    }

    [Fact]
    public void Sinirdaki_degerler_kabul_edilir()
    {
        var tam = string.Join(",", Enumerable.Range(1, TicketTags.MaxTags).Select(i => $"e{i}"));
        Assert.Null(TicketTags.Parse(tam).Error);
        Assert.Null(TicketTags.Parse(new string('a', TicketTags.MaxTagLength)).Error);
    }
}
