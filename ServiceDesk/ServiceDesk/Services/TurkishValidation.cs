using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace ServiceDesk.Services;

// DOĞRULAMA METİNLERİNİN TÜRKÇELEŞTİRİLMESİ.
//
// Arayüzün tamamı Türkçe ama .NET'in kendi doğrulama metinleri İngilizce
// geliyordu. Alan ADI [Display] ile Türkçeleştirildiği için kullanıcı
// "The Başlık field is required." gibi yarı Türkçe bir cümle görüyordu;
// açılır listeye hiç değer seçmediğinde ise doğrudan çeviri yapılmamış
// "The value '' is invalid." çıkıyordu (model bağlama hatası).
//
// İki ayrı kaynak var, ikisi de burada toplandı:
//
//   1. MODEL BAĞLAMA hataları (gelen değer alanın türüne hiç çevrilemedi):
//      MvcOptions.ModelBindingMessageProvider. Kurallar burada metin değil
//      fonksiyon olarak tutulur, bu yüzden tek tek yazılır.
//
//   2. DOĞRULAMA attribute'larının varsayılan metinleri ([Required],
//      [StringLength], [EmailAddress] ...): attribute'un ErrorMessage'ı
//      boşsa metadata aşamasında dolduruluyor. Elle yazılmış bir
//      ErrorMessage (ör. UserFormVm'deki "Ad girin") KORUNUR.
//
// Neden her attribute'a tek tek ErrorMessage yazılmadı: model sınıfları
// yüzlerce alan taşıyor ve yeni eklenen bir alan yine İngilizce metinle
// gelirdi. Buradaki çözüm "varsayılanı değiştirmek", tek tek düzeltmek değil.
public static class TurkishValidation
{
    // (1) Model bağlama hataları
    public static void UseTurkishMessages(this MvcOptions options)
    {
        var p = options.ModelBindingMessageProvider;

        // Değer alanın türüne çevrilemedi (ör. boş bırakılmış zorunlu açılır liste)
        p.SetValueIsInvalidAccessor(_ => "Geçerli bir değer seçin.");
        p.SetAttemptedValueIsInvalidAccessor((value, field) =>
            string.IsNullOrWhiteSpace(value)
                ? $"{field} alanı için geçerli bir değer seçin."
                : $"\"{value}\" {field} alanı için geçerli bir değer değil.");
        p.SetNonPropertyAttemptedValueIsInvalidAccessor(value =>
            string.IsNullOrWhiteSpace(value) ? "Geçerli bir değer seçin." : $"\"{value}\" geçerli bir değer değil.");

        // Değer hiç gönderilmedi / boş geldi
        p.SetValueMustNotBeNullAccessor(_ => "Bu alan boş bırakılamaz.");
        p.SetMissingBindRequiredValueAccessor(field => $"{field} alanı gönderilmedi.");
        p.SetMissingKeyOrValueAccessor(() => "Bu alan boş bırakılamaz.");
        p.SetMissingRequestBodyRequiredValueAccessor(() => "İstek gövdesi boş olamaz.");

        // Sayı bekleniyordu
        p.SetValueMustBeANumberAccessor(field => $"{field} alanına bir sayı girin.");
        p.SetNonPropertyValueMustBeANumberAccessor(() => "Bir sayı girin.");

        // Tür bilinmiyor / dönüştürülemedi
        p.SetUnknownValueIsInvalidAccessor(field => $"{field} alanına girilen değer geçerli değil.");
        p.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Girilen değer geçerli değil.");
    }

    internal const string Zorunlu = "{0} alanı zorunludur.";

    // (2) Doğrulama attribute'larının varsayılan metinleri
    public sealed class TurkishMessageProvider : IValidationMetadataProvider
    {
        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var attribute in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
            {
                // Elle yazılmış metin ya da kaynak dosyadan gelen metin dokunulmaz
                if (attribute.ErrorMessage != null || attribute.ErrorMessageResourceName != null) continue;

                if (TurkishMessageFor(attribute) is { } mesaj)
                    attribute.ErrorMessage = mesaj;
            }
        }

        // {0} = alan adı ([Display] ile Türkçe), {1} / {2} = attribute parametreleri
        private static string? TurkishMessageFor(ValidationAttribute attribute) => attribute switch
        {
            RequiredAttribute => Zorunlu,

            // StringLength: {1} en büyük, {2} en küçük uzunluk
            StringLengthAttribute { MinimumLength: > 0 } =>
                "{0} en az {2}, en fazla {1} karakter olabilir.",
            StringLengthAttribute => "{0} en fazla {1} karakter olabilir.",

            MinLengthAttribute => "{0} en az {1} karakter olmalı.",
            MaxLengthAttribute => "{0} en fazla {1} karakter olabilir.",

            EmailAddressAttribute => "{0} geçerli bir e-posta adresi değil.",
            PhoneAttribute => "{0} geçerli bir telefon numarası değil.",
            UrlAttribute => "{0} geçerli bir adres (URL) değil.",

            RangeAttribute => "{0} {1} ile {2} arasında olmalı.",
            CompareAttribute => "{0} ile {1} aynı olmalı.",
            RegularExpressionAttribute => "{0} beklenen biçimde değil.",

            // Tanımadığımız attribute'un varsayılanı değişmez: yanlış bir
            // metinle değiştirmek, İngilizce ama doğru bir metinden kötüdür.
            _ => null
        };
    }

    // (3) ÖRTÜK zorunluluğun istemci tarafı metni.
    //
    // null kabul etmeyen değer türleri (enum, int, DateTime ...) [Required]
    // yazılmasa da zorunludur. MVC bu alanların data-val-required metnini
    // kendi ürettiği BOŞ bir RequiredAttribute ile oluşturur
    // (DataAnnotationsClientModelValidatorProvider), bu yüzden metin
    // metadata'da hiç görünmez ve (2) oraya ulaşamaz: sayfada
    // "The Tür field is required." kalıyordu.
    //
    // Burada yalnızca İSTEMCİ tarafı metni değiştiriliyor; sunucudaki
    // doğrulama kuralına dokunulmuyor (alan zaten zorunluydu).
    public sealed class TurkishImplicitRequiredProvider : IClientModelValidatorProvider
    {
        private static readonly RequiredAttribute Turkce = new() { ErrorMessage = Zorunlu };

        public void CreateValidators(ClientValidatorProviderContext context)
        {
            for (var i = 0; i < context.Results.Count; i++)
            {
                // Elle yazılmış [Required] metni (2)'de zaten Türkçeleşti;
                // yalnızca MVC'nin ürettiği, metni boş olan adaptör değişir.
                if (context.Results[i].Validator is RequiredAttributeAdapter { Attribute: RequiredAttribute { ErrorMessage: null } })
                    context.Results[i] = new ClientValidatorItem { Validator = new RequiredAttributeAdapter(Turkce, null) };
            }
        }
    }
}
