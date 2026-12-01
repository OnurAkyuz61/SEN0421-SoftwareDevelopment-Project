using System.ComponentModel.DataAnnotations;
using ServiceDesk.Services;

namespace ServiceDesk.Models;

public class ProfileVm
{
    [Required(ErrorMessage = Dogrulama.Ad)]
    [StringLength(50)]
    [Display(Name = "Ad")]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.Soyad)]
    [StringLength(50)]
    [Display(Name = "Soyad")]
    public string LastName { get; set; } = "";

    [StringLength(20)]
    [Phone(ErrorMessage = Dogrulama.TelefonBicimi)]
    [Display(Name = "Telefon")]
    public string? PhoneNumber { get; set; }

    // Salt okunur gösterim
    public string Email { get; set; } = "";
    public string RoleText { get; set; } = "";
}

public class ChangePasswordVm
{
    [Required(ErrorMessage = Dogrulama.MevcutSifre), DataType(DataType.Password)]
    [Display(Name = "Mevcut şifre")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.YeniSifre), DataType(DataType.Password)]
    [StringLength(PasswordRules.MaxLength)]
    [StrongPassword]
    [Display(Name = "Yeni şifre")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = Dogrulama.SifreTekrari), DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = Dogrulama.SifrelerAyniOlmali)]
    [Display(Name = "Şifre tekrar")]
    public string ConfirmPassword { get; set; } = "";
}

public class ProfilePageVm
{
    public ProfileVm Profile { get; set; } = new();
    public ChangePasswordVm Password { get; set; } = new();

    // Bildirim türü × kanal tercihleri ve günlük özet
    public List<NotificationPreference> Preferences { get; set; } = new();
    public bool DailyDigestEnabled { get; set; }
    public bool HasPhone { get; set; }
}

// Tercih formundan gelen satır
public class NotificationPreferenceInput
{
    public NotificationType Type { get; set; }
    public bool InApp { get; set; }
    public bool Email { get; set; }
    public bool Sms { get; set; }
}
