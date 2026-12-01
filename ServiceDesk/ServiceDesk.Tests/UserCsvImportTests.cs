using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests;

public class UserCsvImportTests
{
    [Fact]
    public void Gecerli_csv_satirlari_ayristirilir()
    {
        var csv = "Email;FirstName;LastName;Phone;Role;Department;Team;Password\n" +
                  "ali@ornek.com;Ali;Yılmaz;05321234567;Destek;Bilgi İşlem;Son Kullanıcı Desteği;\n";

        var r = UserCsvImport.Parse(csv);
        Assert.Empty(r.Errors);
        Assert.Single(r.Rows);
        Assert.Equal("ali@ornek.com", r.Rows[0].Email);
        Assert.Equal(UserRole.Agent, r.Rows[0].Role);
        Assert.Equal("05321234567", r.Rows[0].Phone);
        Assert.Equal("Bilgi İşlem", r.Rows[0].DepartmentName);
    }

    [Fact]
    public void Turkce_basliklar_kabul_edilir()
    {
        var csv = "E-posta;Ad;Soyad;Rol\nuser@x.com;Ayşe;Demir;Kullanıcı\n";
        var r = UserCsvImport.Parse(csv);
        Assert.Empty(r.Errors);
        Assert.Equal("Ayşe", r.Rows[0].FirstName);
        Assert.Equal(UserRole.User, r.Rows[0].Role);
    }

    [Fact]
    public void Gecersiz_rol_reddedilir()
    {
        var csv = "Email;FirstName;LastName;Role\na@b.com;A;B;SuperUser\n";
        var r = UserCsvImport.Parse(csv);
        Assert.Empty(r.Rows);
        Assert.Contains(r.Errors, e => e.Error.Contains("Rol"));
    }

    [Fact]
    public void Dosya_ici_tekrar_email_temizlenir()
    {
        var csv = "Email;FirstName;LastName\n" +
                  "a@b.com;A;Bir\n" +
                  "a@b.com;A;Iki\n";
        var r = UserCsvImport.Parse(csv);
        Assert.Single(r.Rows);
        Assert.Contains(r.Errors, e => e.Error.Contains("birden fazla"));
    }

    [Fact]
    public void Tirnakli_alan_ayristirilir()
    {
        var cells = UserCsvImport.SplitCsvLine("\"Yılmaz; Ali\";x;y");
        Assert.Equal(3, cells.Count);
        Assert.Equal("Yılmaz; Ali", cells[0]);
    }

    [Fact]
    public void Gecici_sifre_kurallara_uyar()
    {
        for (var i = 0; i < 20; i++)
            Assert.Null(PasswordRules.Validate(UserCsvImport.GenerateTempPassword()));
    }

    [Theory]
    [InlineData("Admin", UserRole.Admin)]
    [InlineData("yönetici", UserRole.Admin)]
    [InlineData("Agent", UserRole.Agent)]
    [InlineData("destek", UserRole.Agent)]
    [InlineData("", UserRole.User)]
    public void Rol_ayristirma(string raw, UserRole beklenen)
    {
        Assert.True(UserCsvImport.TryParseRole(raw, out var rol));
        Assert.Equal(beklenen, rol);
    }

    // ───── SDS-307 · kabul senaryoları ───────────────────────────────────
    //
    // Her hatalı satır için Türkçe mesaj ve DOSYADAKİ gerçek satır numarası
    // beklenir; kısmi başarıda geçerli satırların aktarılması sürer.

    [Fact]
    public void Bom_ile_baslayan_dosya_ayristirilir()
    {
        var csv = "﻿Email;FirstName;LastName\nbom@ornek.com;Ayşe;Çelik\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Errors);
        Assert.Equal("bom@ornek.com", r.Rows[0].Email);
        Assert.Equal("Ayşe", r.Rows[0].FirstName);
    }

    [Fact]
    public void Bom_olmadan_da_ayni_sonuc_cikar()
    {
        var csv = "Email;FirstName;LastName\nbom@ornek.com;Ayşe;Çelik\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Errors);
        Assert.Equal("bom@ornek.com", r.Rows[0].Email);
    }

    [Fact]
    public void Turkce_karakterli_ad_soyad_bozulmaz()
    {
        var csv = "Email;FirstName;LastName\nsg@ornek.com;Şeyma Gül;İğdır Öztürkçü\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Errors);
        Assert.Equal("Şeyma Gül", r.Rows[0].FirstName);
        Assert.Equal("İğdır Öztürkçü", r.Rows[0].LastName);
    }

    // Türkçe Excel noktalı virgül, İngilizce Excel / Google Sheets virgül yazar.
    // Ayırıcı başlık satırından tanınmazsa virgüllü dosya "başlık eksik"
    // hatasıyla tümden reddediliyordu.
    [Theory]
    [InlineData(';')]
    [InlineData(',')]
    [InlineData('\t')]
    public void Ayirici_baslik_satirindan_taninir(char ayirici)
    {
        var csv = string.Join(ayirici, "Email", "FirstName", "LastName", "Role") + "\n" +
                  string.Join(ayirici, "a@ornek.com", "Ali", "Yılmaz", "Destek") + "\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Errors);
        Assert.Single(r.Rows);
        Assert.Equal("a@ornek.com", r.Rows[0].Email);
        Assert.Equal("Yılmaz", r.Rows[0].LastName);
        Assert.Equal(UserRole.Agent, r.Rows[0].Role);
    }

    [Theory]
    [InlineData("Email;FirstName;LastName;Role", ';')]
    [InlineData("Email,FirstName,LastName,Role", ',')]
    [InlineData("E-posta,Ad,Soyad", ',')]
    public void Ayirici_tanima_baslik_metninden_karar_verir(string baslik, char beklenen) =>
        Assert.Equal(beklenen, UserCsvImport.DetectSeparator(baslik));

    [Fact]
    public void Eksik_zorunlu_kolon_baslikta_bildirilir()
    {
        var csv = "Email;FirstName\na@b.com;Ali\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Rows);
        var hata = Assert.Single(r.Errors);
        Assert.Equal(1, hata.Line);
        Assert.Contains("LastName", hata.Error);
    }

    // Başlık tamam, satırda hücre eksik: dosya değil o satır reddedilir
    [Fact]
    public void Satirda_eksik_hucre_o_satiri_reddeder()
    {
        var csv = "Email;FirstName;LastName\n" +
                  "tam@b.com;Ali;Yılmaz\n" +
                  "eksik@b.com;Ali\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Single(r.Rows);
        Assert.Equal("tam@b.com", r.Rows[0].Email);
        Assert.Contains(r.Errors, e => e.Line == 3 && e.Error.Contains("Soyad"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ali")]
    [InlineData("@ornek.com")]
    [InlineData("ali@")]
    [InlineData("ali@@ornek.com")]
    [InlineData("ali soyad@ornek.com")]
    public void Gecersiz_eposta_reddedilir(string eposta)
    {
        var csv = "Email;FirstName;LastName\n" + eposta + ";Ali;Yılmaz\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Rows);
        Assert.Contains(r.Errors, e => e.Line == 2 && e.Error.Contains("-posta"));
    }

    [Fact]
    public void Gecerli_eposta_kabul_edilir() =>
        Assert.True(UserCsvImport.IsEmail("ali.yilmaz@alt.ornek.com.tr"));

    [Fact]
    public void Gecersiz_rol_yalnizca_o_satiri_dusurur()
    {
        var csv = "Email;FirstName;LastName;Role\n" +
                  "iyi@b.com;Ali;Yılmaz;Destek\n" +
                  "kotu@b.com;Veli;Demir;SuperUser\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Single(r.Rows);
        Assert.Equal("iyi@b.com", r.Rows[0].Email);
        Assert.Contains(r.Errors, e => e.Line == 3 && e.Error.Contains("Rol"));
    }

    [Fact]
    public void Dosya_ici_yinelenen_eposta_ilk_satiri_korur()
    {
        var csv = "Email;FirstName;LastName\n" +
                  "a@b.com;Ali;Bir\n" +
                  "a@b.com;Ali;Iki\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Single(r.Rows);
        Assert.Equal("Bir", r.Rows[0].LastName);
        Assert.Contains(r.Errors, e => e.Line == 3 && e.Error.Contains("birden fazla"));
    }

    // Boş satır atlanır AMA numaralandırmayı kaydırmaz: önceden boş satırdan
    // sonraki her hata bir satır yukarıyı gösteriyordu.
    [Fact]
    public void Bos_satir_atlanir_ve_satir_numarasini_kaydirmaz()
    {
        var csv = "Email;FirstName;LastName\n" +
                  "ilk@b.com;Ali;Yılmaz\n" +
                  "\n" +
                  "   \n" +
                  "gecersiz;Veli;Demir\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Single(r.Rows);
        var hata = Assert.Single(r.Errors);
        Assert.Equal(5, hata.Line);           // dosyadaki gerçek satır
        Assert.Contains("-posta", hata.Error);
    }

    [Fact]
    public void Yalnizca_bos_satirlardan_olusan_dosya_satir_uretmez()
    {
        var r = UserCsvImport.Parse("Email;FirstName;LastName\n\n\n");

        Assert.Empty(r.Rows);
        Assert.Empty(r.Errors);               // hata yok, aktarılacak satır da yok
    }

    [Fact]
    public void Bos_dosya_turkce_hata_verir()
    {
        var r = UserCsvImport.Parse("");

        Assert.Empty(r.Rows);
        Assert.Contains(r.Errors, e => e.Error.Contains("boş"));
    }

    [Fact]
    public void Satir_siniri_asilirsa_dosya_reddedilir()
    {
        var sb = new System.Text.StringBuilder("Email;FirstName;LastName\n");
        for (var i = 0; i < UserCsvImport.MaxRows + 1; i++)
            sb.Append($"k{i}@ornek.com;Ad{i};Soyad{i}\n");

        var r = UserCsvImport.Parse(sb.ToString());

        Assert.Empty(r.Rows);
        var hata = Assert.Single(r.Errors);
        Assert.Contains($"En fazla {UserCsvImport.MaxRows} satır", hata.Error);
    }

    [Fact]
    public void Sinirin_tam_ustunde_dosya_kabul_edilir()
    {
        var sb = new System.Text.StringBuilder("Email;FirstName;LastName\n");
        for (var i = 0; i < UserCsvImport.MaxRows; i++)
            sb.Append($"k{i}@ornek.com;Ad{i};Soyad{i}\n");

        var r = UserCsvImport.Parse(sb.ToString());

        Assert.Empty(r.Errors);
        Assert.Equal(UserCsvImport.MaxRows, r.Rows.Count);
    }

    [Fact]
    public void Zayif_sifre_satir_bazinda_reddedilir()
    {
        var csv = "Email;FirstName;LastName;Password\n" +
                  "a@b.com;Ali;Yılmaz;Gucl!Sifre9\n" +
                  "c@d.com;Veli;Demir;kolay\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Single(r.Rows);
        Assert.Equal("Gucl!Sifre9", r.Rows[0].Password);
        Assert.Contains(r.Errors, e => e.Line == 3 && e.Error.Contains("Şifre"));
    }

    [Fact]
    public void Gecersiz_telefon_satir_bazinda_reddedilir()
    {
        var csv = "Email;FirstName;LastName;Phone\na@b.com;Ali;Yılmaz;123\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Empty(r.Rows);
        Assert.Contains(r.Errors, e => e.Line == 2);
    }

    [Fact]
    public void Hatalar_satir_numarasina_gore_siralanir()
    {
        var csv = "Email;FirstName;LastName;Role\n" +
                  "gecersiz;Ali;Yılmaz;\n" +
                  "b@b.com;Veli;Demir;SuperUser\n" +
                  "c@c.com;;Kaya;\n";

        var r = UserCsvImport.Parse(csv);

        Assert.Equal(new[] { 2, 3, 4 }, r.Errors.Select(e => e.Line).ToArray());
        Assert.All(r.Errors, e => Assert.False(string.IsNullOrWhiteSpace(e.Error)));
    }

    [Fact]
    public void Sablon_kendi_kurallarindan_geciyor()
    {
        var r = UserCsvImport.Parse(UserCsvImport.TemplateCsv());

        Assert.Empty(r.Errors);
        Assert.Single(r.Rows);
        Assert.Equal("ornek@servicedesk.local", r.Rows[0].Email);
    }
}
