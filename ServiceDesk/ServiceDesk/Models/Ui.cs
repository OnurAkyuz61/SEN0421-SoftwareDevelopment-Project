using System.Globalization;
using ServiceDesk.Services;

namespace ServiceDesk.Models;

// Arayüzde etiket renkleri (site.css .tag-*) ve Türkçe metinler
public static class Ui
{
    // ───── TARİH VE SAAT GÖSTERİMİ (SDS-350) ─────────────────────────────
    //
    // Veritabanındaki her tarih UTC'dir; ekranda, CSV'de ve e-postada
    // TÜRKİYE SAATİYLE gösterilir. Çevrim tek yoldan yapılır
    // (AppTime.ToLocal) ve BİÇİM de tek yerde durur: aşağıdaki sabitler.
    //
    // Eskiden her görünüm kendi biçimini yazıyordu; aynı ekranda
    // "dd.MM.yyyy HH:mm" ile "dd.MM.yy HH:mm" yan yana çıkabiliyordu ve
    // yeni bir ekran ToLocal'ı unutursa tarih 3 saat geride görünüyordu.
    //
    // Neden HtmlHelper / TagHelper değil: aynı biçimlendirme görünümlerin
    // DIŞINDA da gerekiyor (CSV dışa aktarımı, e-posta gövdesi, denetim
    // kaydı metni). Statik yardımcı üç yerde de aynı sonucu verir; görünüm
    // tarafında "@Ui.TarihSaat(x)" yazımı da bir TagHelper kadar kısa.
    //
    // DİKKAT: bu yardımcılar YALNIZCA GÖSTERİM içindir. Karşılaştırma,
    // SLA hesabı ve arka plan işleri UTC üzerinde çalışmaya devam eder
    // (bkz. AppTime.UtcNow / SlaCalculator).

    public const string TarihBicimi = "dd.MM.yyyy";
    public const string TarihSaatBicimi = "dd.MM.yyyy HH:mm";
    public const string KisaTarihSaatBicimi = "dd.MM HH:mm";
    public const string SaniyeliBicimi = "dd.MM.yyyy HH:mm:ss";
    public const string AyYilBicimi = "MMMM yyyy";

    // Boş tarihlerde ekranda gösterilen yer tutucu
    public const string BosTarih = "-";

    // Türkçe ay adları ve sayı biçimi işletim sisteminin diline bağlı
    // kalmasın: biçimlendirme her zaman tr-TR ile yapılır.
    public static readonly CultureInfo Kultur = CultureInfo.GetCultureInfo("tr-TR");

    private static string Bicimle(DateTime utc, string bicim) =>
        AppTime.ToLocal(utc).ToString(bicim, Kultur);

    /// <summary>UTC tarihi "gg.aa.yyyy ss:dd" olarak Türkiye saatiyle yazar.</summary>
    public static string TarihSaat(DateTime utc) => Bicimle(utc, TarihSaatBicimi);

    public static string TarihSaat(DateTime? utc, string bos = BosTarih) =>
        utc == null ? bos : TarihSaat(utc.Value);

    /// <summary>Yalnızca gün: "gg.aa.yyyy".</summary>
    public static string Tarih(DateTime utc) => Bicimle(utc, TarihBicimi);

    public static string Tarih(DateTime? utc, string bos = BosTarih) =>
        utc == null ? bos : Tarih(utc.Value);

    /// <summary>Dar sütunlar için yılsız gösterim: "gg.aa ss:dd".</summary>
    public static string KisaTarihSaat(DateTime utc) => Bicimle(utc, KisaTarihSaatBicimi);

    public static string KisaTarihSaat(DateTime? utc, string bos = BosTarih) =>
        utc == null ? bos : KisaTarihSaat(utc.Value);

    /// <summary>Denetim kaydı gibi saniyenin önemli olduğu yerler.</summary>
    public static string TarihSaatSaniye(DateTime utc) => Bicimle(utc, SaniyeliBicimi);

    public static string TarihSaatSaniye(DateTime? utc, string bos = BosTarih) =>
        utc == null ? bos : TarihSaatSaniye(utc.Value);

    /// <summary>Grafik ve dar listelerde yalnızca gün/ay: "01.12".</summary>
    public static string GunAy(DateTime utc) => Bicimle(utc, "dd.MM");

    /// <summary>Kuyruk gibi saniyenin önemli olduğu DAR sütunlar: "01.12 14:30:05".</summary>
    public static string KisaSaniyeli(DateTime utc) => Bicimle(utc, "dd.MM HH:mm:ss");

    public static string KisaSaniyeli(DateTime? utc, string bos = BosTarih) =>
        utc == null ? bos : KisaSaniyeli(utc.Value);

    /// <summary>Dönem başlığı: "Aralık 2026".</summary>
    public static string AyYil(DateTime utc) => Bicimle(utc, AyYilBicimi);

    /// <summary>
    /// Tarayıcının datetime-local / date alanına yazılacak değer.
    /// ISO biçimi zorunlu (tarayıcı başka biçimi okumaz) ama gösterilen
    /// saat yine Türkiye saatidir.
    /// </summary>
    public static string FormAni(DateTime utc) =>
        AppTime.ToLocal(utc).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);

    public static string FormGunu(DateTime utc) =>
        AppTime.ToLocal(utc).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Boş tarihte alan BOŞ kalır ("-" yazılırsa tarayıcı değeri reddeder)
    public static string FormAni(DateTime? utc) => utc == null ? "" : FormAni(utc.Value);

    public static string FormGunu(DateTime? utc) => utc == null ? "" : FormGunu(utc.Value);

    /// <summary>İndirilen dosya adındaki zaman damgası: "20261201-1430".</summary>
    public static string DosyaDamgasi(DateTime utc) =>
        AppTime.ToLocal(utc).ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);

    public static string DosyaGunu(DateTime utc) =>
        AppTime.ToLocal(utc).ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    /// <summary>Dakikayı kısa Türkçe süre metnine çevirir (örn. "4 sa", "1 sa 30 dk").</summary>
    public static string DurationText(int minutes)
    {
        if (minutes < 0) minutes = 0;
        if (minutes < 60) return $"{minutes} dk";
        var h = minutes / 60;
        var m = minutes % 60;
        if (h >= 24 && m == 0 && h % 24 == 0) return $"{h / 24} gün";
        return m == 0 ? $"{h} sa" : $"{h} sa {m} dk";
    }

    public static string PriorityText(Priority p) => p switch
    {
        Priority.Critical => "Kritik", Priority.High => "Yüksek", Priority.Medium => "Orta", _ => "Düşük"
    };

    public static string PriorityTag(Priority p) => p switch
    {
        Priority.Critical => "tag-red", Priority.High => "tag-amber", Priority.Medium => "tag-blue", _ => "tag-gray"
    };

    public static string StatusText(TicketStatus s) => s switch
    {
        TicketStatus.New => "Yeni", TicketStatus.InProgress => "İşlemde",
        TicketStatus.WaitingForCustomer => "Müşteri bekleniyor",
        TicketStatus.Resolved => "Çözüldü", _ => "Kapandı"
    };

    public static string StatusTag(TicketStatus s) => s switch
    {
        TicketStatus.New => "tag-blue", TicketStatus.InProgress => "tag-amber",
        TicketStatus.WaitingForCustomer => "tag-gray",
        TicketStatus.Resolved => "tag-green", _ => "tag-gray"
    };

    public static string ResolutionText(ResolutionCode? c) => c switch
    {
        null => "-",
        ResolutionCode.Fixed => "Kalıcı çözüm",
        ResolutionCode.Workaround => "Geçici çözüm",
        ResolutionCode.Information => "Bilgi verildi",
        ResolutionCode.UserError => "Kullanıcı hatası",
        ResolutionCode.CannotReproduce => "Tekrarlanamadı",
        ResolutionCode.ChangeImplemented => "Değişiklik uygulandı",
        ResolutionCode.Duplicate => "Mükerrer (birleştirildi)",
        _ => "İptal edildi"
    };

    public static string TypeText(TicketType t) => t == TicketType.Incident ? "Arıza" : "Değişiklik";

    // Kategori artık enum değil tablo; ad doğrudan kayıttan gelir
    public static string CategoryText(Category? c) =>
        c is null ? "-"
        : c.Parent != null ? $"{c.Parent.Name} › {c.Name}"
        : c.Name;

    // Açılır listelerde girintili / yollu gösterim (Parent yüklenmiş olmalı)
    public static string CategoryOptionLabel(Category c, int depth = 0)
    {
        if (depth <= 0 && c.ParentId == null) return c.Name;
        if (c.Parent != null) return $"{c.Parent.Name} › {c.Name}";
        return depth > 0 ? new string('\u00A0', depth * 2) + "↳ " + c.Name : c.Name;
    }

    public static string NonconformityStatusText(NonconformityStatus s) => s switch
    {
        NonconformityStatus.Closed => "Kapalı", NonconformityStatus.InProgress => "İşlemde", _ => "Açık"
    };

    // Renk eşlemesi Nonconformities/Index görünümünün içinde satır arasında
    // duruyordu; etiket rengi de metin gibi tek yerden okunsun diye buraya alındı
    public static string NonconformityStatusTag(NonconformityStatus s) => s switch
    {
        NonconformityStatus.Closed => "tag-green", NonconformityStatus.InProgress => "tag-amber", _ => "tag-red"
    };

    public static string NonconformitySourceText(NonconformitySource s) => s switch
    {
        NonconformitySource.SlaBreach => "SLA ihlali",
        NonconformitySource.LowSatisfaction => "Düşük memnuniyet",
        NonconformitySource.Audit => "İç denetim",
        _ => "Elle açıldı"
    };

    public static string KnowledgeStatusText(KnowledgeArticleStatus s) => s switch
    {
        KnowledgeArticleStatus.Draft => "Taslak",
        KnowledgeArticleStatus.PendingApproval => "Onay bekliyor",
        KnowledgeArticleStatus.Published => "Yayında",
        _ => "Reddedildi"
    };

    public static string KnowledgeStatusTag(KnowledgeArticleStatus s) => s switch
    {
        KnowledgeArticleStatus.Draft => "tag-gray",
        KnowledgeArticleStatus.PendingApproval => "tag-amber",
        KnowledgeArticleStatus.Published => "tag-green",
        _ => "tag-red"
    };

    public static string RiskText(RiskLevel r) => r switch
    {
        RiskLevel.High => "Yüksek", RiskLevel.Medium => "Orta", _ => "Düşük"
    };

    public static string LoginResultText(LoginResult r) => r switch
    {
        LoginResult.Success => "Başarılı",
        LoginResult.WrongPassword => "Şifre hatalı",
        LoginResult.UnknownEmail => "Hesap yok",
        LoginResult.NoPhone => "Telefon tanımsız",
        LoginResult.OtpFailed => "OTP hatalı",
        LoginResult.OtpExpired => "OTP süresi doldu",
        LoginResult.DevLogin => "Geliştirme girişi",
        LoginResult.Inactive => "Hesap pasif",
        _ => "Çok fazla deneme"
    };

    public static string LoginResultTag(LoginResult r) => r switch
    {
        LoginResult.Success => "tag-green",
        LoginResult.DevLogin => "tag-blue",
        LoginResult.NoPhone or LoginResult.OtpExpired or LoginResult.Inactive => "tag-amber",
        _ => "tag-red"
    };

    public static string RoleText(UserRole r) => r switch
    {
        UserRole.Admin => "Yönetici", UserRole.Agent => "Destek", _ => "Kullanıcı"
    };

    // INC-2026-00042 / CHG-2026-00007. Id benzersiz olduğu için numara da benzersizdir.
    public static string BuildTicketNumber(Ticket t) =>
        $"{(t.Type == TicketType.Change ? "CHG" : "INC")}-{Services.AppTime.ToLocal(t.CreatedAt):yyyy}-{t.Id:D5}";

    // Numarası henüz üretilmemiş eski kayıtlar için geri düşüş
    public static string TicketNo(Ticket t) => t.Number ?? $"#{t.Id}";

    public static string ApprovalText(ApprovalStatus a) => a switch
    {
        ApprovalStatus.Pending => "Onay bekliyor", ApprovalStatus.Approved => "Onaylandı",
        ApprovalStatus.Rejected => "Reddedildi", _ => "-"
    };

    public static string ApprovalTag(ApprovalStatus a) => a switch
    {
        ApprovalStatus.Pending => "tag-amber", ApprovalStatus.Approved => "tag-green",
        ApprovalStatus.Rejected => "tag-red", _ => "tag-gray"
    };

    public static string ScanStatusText(AttachmentScanStatus s) => s switch
    {
        AttachmentScanStatus.Clean => "Temiz",
        AttachmentScanStatus.Suspicious => "Şüpheli",
        AttachmentScanStatus.Failed => "Taranamadı",
        AttachmentScanStatus.Skipped => "Tarama kapsamı dışı",
        _ => "Taranıyor"
    };

    public static string ScanStatusTag(AttachmentScanStatus s) => s switch
    {
        AttachmentScanStatus.Clean or AttachmentScanStatus.Skipped => "tag-green",
        AttachmentScanStatus.Suspicious => "tag-red",
        AttachmentScanStatus.Failed => "tag-amber",
        _ => "tag-gray"
    };

    public static string FileSize(long bytes) =>
        bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024.0):0.#} KB" : $"{bytes / 1024.0 / 1024.0:0.#} MB";

    public static string ImplementationText(ImplementationStatus s) => s switch
    {
        ImplementationStatus.InProgress => "Uygulanıyor",
        ImplementationStatus.Implemented => "Uygulandı",
        ImplementationStatus.Failed => "Başarısız",
        ImplementationStatus.RolledBack => "Geri alındı",
        _ => "Başlamadı"
    };

    public static string ImplementationTag(ImplementationStatus s) => s switch
    {
        ImplementationStatus.InProgress => "tag-blue",
        ImplementationStatus.Implemented => "tag-green",
        ImplementationStatus.Failed => "tag-red",
        ImplementationStatus.RolledBack => "tag-amber",
        _ => "tag-gray"
    };

    public static string EscalationTargetText(EscalationTarget t) =>
        t == EscalationTarget.TeamLead ? "Ekip lideri" : "Rol";

    public static string OtpStatusText(OtpDeliveryStatus s) => s switch
    {
        OtpDeliveryStatus.Queued => "Kuyrukta",
        OtpDeliveryStatus.Sent => "Gönderildi",
        OtpDeliveryStatus.Delivered => "Teslim edildi",
        OtpDeliveryStatus.Read => "Okundu",
        OtpDeliveryStatus.Disabled => "Kanal kapalı",
        _ => "Başarısız"
    };

    public static string OtpStatusTag(OtpDeliveryStatus s) => s switch
    {
        OtpDeliveryStatus.Delivered or OtpDeliveryStatus.Read => "tag-green",
        OtpDeliveryStatus.Sent or OtpDeliveryStatus.Queued => "tag-blue",
        OtpDeliveryStatus.Disabled => "tag-gray",
        _ => "tag-red"
    };

    public static string AuditActionText(AuditAction a) => a switch
    {
        AuditAction.OtpFailed => "OTP hatalı kod",
        AuditAction.OtpExpired => "OTP süresi doldu",
        AuditAction.OtpAttemptsExceeded => "OTP deneme sınırı",
        AuditAction.OtpSendLimitExceeded => "OTP gönderim sınırı",
        AuditAction.OtpDeliveryFailed => "OTP gönderilemedi",
        AuditAction.AccountLocked => "Hesap kilitlendi",
        AuditAction.ManualEscalation => "Manuel eskalasyon",
        AuditAction.DelegationCreated => "Vekalet verildi",
        AuditAction.DelegationRevoked => "Vekalet kaldırıldı",
        AuditAction.ChangeResubmitted => "Yeniden onaya gönderildi",
        AuditAction.ChangeImplementationUpdated => "Uygulama durumu",
        AuditAction.RateLimited => "İstek sınırı aşıldı",
        AuditAction.AttachmentPurged => "Ek dosya kalıcı silindi",
        AuditAction.AttachmentOrphanDeleted => "Sahipsiz dosya silindi",
        AuditAction.ForceLogout => "Zorla çıkış",
        AuditAction.CatalogChanged => "Katalog değişikliği",
        AuditAction.UserInvited => "Kullanıcı daveti",
        AuditAction.UserInviteAccepted => "Davet kabul edildi",
        AuditAction.UsersCsvImported => "Kullanıcı CSV içe aktarma",
        AuditAction.DepartmentTransferReassigned => "Departman transferi yeniden atama",
        AuditAction.InactiveUserTicketsReleased => "Pasif kullanıcı talep bırakma",
        AuditAction.UserAnonymized => "Kullanıcı anonimleştirme",
        AuditAction.UserFieldsChanged => "Kullanıcı alan değişikliği",
        AuditAction.AdminUserDeactivated => "Hesap pasifleştirildi",
        AuditAction.AdminUserActivated => "Hesap aktifleştirildi",
        AuditAction.AdminUserRoleChanged => "Rol değiştirildi",
        AuditAction.TicketArchived => "Talep arşivlendi",
        AuditAction.TicketRestored => "Talep geri yüklendi",
        _ => a.ToString()
    };
}
