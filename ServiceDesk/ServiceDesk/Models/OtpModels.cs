using System.ComponentModel.DataAnnotations;
using ServiceDesk.Services;

namespace ServiceDesk.Models;

public class LoginVm
{
    [Required(ErrorMessage = Dogrulama.Eposta)]
    [EmailAddress(ErrorMessage = Dogrulama.EpostaBicimi)]
    [StringLength(150)]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.Sifre), DataType(DataType.Password)]
    [StringLength(128)]
    [Display(Name = "Şifre")]
    public string Password { get; set; } = "";

    // Oturum gerektiren bir sayfadan gelindiyse girişten sonra oraya dönülür
    public string? ReturnUrl { get; set; }
}

public class OtpChannelVm
{
    public string MaskedPhone { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.Kanal)]
    public OtpDeliveryChannel Channel { get; set; } = OtpDeliveryChannel.Sms;
}

public class OtpVerifyVm
{
    public string MaskedPhone { get; set; } = "";
    public OtpDeliveryChannel Channel { get; set; }

    // Ekrandaki geri sayımlar için (sunucu saatine göre hesaplanır,
    // böylece kullanıcının bilgisayar saati yanlış olsa da doğru çalışır)
    public int SecondsLeft { get; set; }
    public int ResendInSeconds { get; set; }
    public int SendsLeft { get; set; }
    public int AttemptsLeft { get; set; }

    [Required(ErrorMessage = Dogrulama.Kod)]
    [StringLength(6, MinimumLength = 6, ErrorMessage = Dogrulama.Kod)]
    [RegularExpression(@"^\d{6}$", ErrorMessage = Dogrulama.KodBicimi)]
    public string Code { get; set; } = "";
}

public class ForgotPasswordVm
{
    [Required(ErrorMessage = Dogrulama.Eposta)]
    [EmailAddress(ErrorMessage = Dogrulama.EpostaBicimi)]
    [StringLength(150)]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = "";
}

public class ForgotPasswordSentVm
{
    public string Email { get; set; } = "";
    // Development'ta SMTP yokken bağlantıyı ekranda göstermek için
    public string? DemoResetLink { get; set; }
}

public class ResetPasswordVm
{
    [Required]
    public string Token { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.YeniSifre), DataType(DataType.Password)]
    [StringLength(PasswordRules.MaxLength)]
    [StrongPassword]
    [Display(Name = "Yeni şifre")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.SifreTekrari), DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = Dogrulama.SifrelerAyniOlmali)]
    [Display(Name = "Şifre tekrar")]
    public string ConfirmPassword { get; set; } = "";
}
