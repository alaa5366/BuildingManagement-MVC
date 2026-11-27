using System.Globalization;

namespace BuildingManagement.Mobile.Services;

public sealed record MobileLanguageOption(string Culture, string Label);
public sealed record MobileRoleOption(string Value, string Label);

public static class MobileLocalization
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Text =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["ar"] = new Dictionary<string, string>
            {
                ["appTitle"] = "BuildingManagement", ["tagline"] = "إدارة مبناك... من مكان واحد",
                ["subtitle"] = "بوابتك للسكان وإدارة المبنى", ["signIn"] = "تسجيل الدخول",
                ["language"] = "اللغة", ["apiUrl"] = "رابط خادم التطبيق (API URL)",
                ["role"] = "نوع الحساب", ["resident"] = "ساكن", ["admin"] = "مسؤول مبنى",
                ["superadmin"] = "مسؤول المنصة", ["identifier"] = "رقم الهاتف أو البريد الإلكتروني",
                ["credential"] = "الرقم السري / PIN", ["building"] = "كود المبنى (عند الحاجة)",
                ["apartment"] = "رقم الشقة (للساكن)", ["chooseContext"] = "اختر المبنى / الشقة",
                ["login"] = "تسجيل الدخول", ["logout"] = "تسجيل الخروج",
                ["checking"] = "جارٍ التحقق من بيانات الدخول...", ["invalidResponse"] = "لم يتم استلام استجابة صحيحة من الخادم.",
                ["chooseContextHint"] = "لديك أكثر من سياق دخول. اختر المبنى والشقة ثم اضغط تسجيل الدخول مرة أخرى.",
                ["loginSuccess"] = "تم تسجيل الدخول بنجاح. أهلاً ", ["connectionError"] = "تعذر الاتصال بالخادم. تحقق من عنوان API والاتصال.",
                ["loginError"] = "تعذر إكمال تسجيل الدخول. راجع البيانات أو حاول مرة أخرى.",
                ["mfaRequired"] = "تم تفعيل المصادقة الثنائية لهذا الحساب. أدخل رمز تطبيق المصادقة.", ["mfaCode"] = "رمز المصادقة الثنائية", ["verify"] = "تحقق", ["mfaInvalid"] = "الرمز غير صحيح أو انتهت مهلة التحقق.",
                ["footer"] = "اتصال آمن بمنصة BuildingManagement.",
                ["home"] = "الرئيسية", ["welcome"] = "مرحبًا", ["notifications"] = "الإشعارات", ["maintenance"] = "الصيانة", ["noMaintenance"] = "لا توجد سجلات صيانة", ["status_open"] = "مفتوح", ["status_inprogress"] = "قيد التنفيذ", ["status_done"] = "مكتمل", ["status_cancelled"] = "ملغي",
                ["refresh"] = "تحديث", ["signOut"] = "خروج", ["noNotifications"] = "لا توجد إشعارات حاليًا",
                ["unread"] = "غير مقروء", ["total"] = "الإجمالي", ["markRead"] = "تحديد كمقروء",
                ["sessionExpired"] = "انتهت الجلسة. سجّل الدخول مرة أخرى.", ["connectionUnavailable"] = "تعذر الاتصال بالخادم.",
                ["loadError"] = "تعذر تحميل البيانات. حاول مرة أخرى.", ["readError"] = "تعذر تحديث حالة الإشعار.",
                ["logoutError"] = "تعذر إكمال تسجيل الخروج.",
                ["walletUnavailable"] = "بيانات المحفظة غير متاحة.", ["balance"] = "الرصيد",
                ["pendingDeposits"] = "إيداعات معلقة", ["transactions"] = "المعاملات",
                ["totalWallet"] = "إجمالي أرصدة المحافظ", ["collected"] = "المتحصلات", ["expenses"] = "المصروفات",
                ["walletTitle"] = "المحفظة", ["submitDeposit"] = "إرسال إيداع للمراجعة", ["issueInvoice"] = "إصدار فاتورة الشهر الحالي",
                ["invalidDepositAmount"] = "أدخل مبلغًا صحيحًا أكبر من صفر.", ["depositSubmitted"] = "تم إرسال الإيداع للمراجعة:",
                ["depositFailed"] = "تعذر إرسال الإيداع. راجع الفترة المالية وحاول مرة أخرى.", ["invoiceIssued"] = "تم إصدار الفاتورة", ["invoiceUnavailable"] = "الفاتورة غير متاحة لهذه الفترة.",
                ["confirmDeposit"] = "تأكيد الإيداع", ["confirmDepositPrompt"] = "هل راجعت الإيداع وتريد اعتماده وإضافته للرصيد؟", ["yes"] = "نعم", ["no"] = "لا",
                ["depositConfirmed"] = "تم اعتماد الإيداع وترحيله إلى الدفتر المالي.", ["depositConfirmFailed"] = "تعذر اعتماد الإيداع. تحقق من الصلاحيات وحالة الفترة المالية.",
                ["announcementTitle"] = "إعلان جديد للمبنى", ["announcementSubject"] = "عنوان الإعلان", ["announcementBody"] = "تفاصيل الإعلان",
                ["publishAnnouncement"] = "نشر لجميع الشقق النشطة", ["announcementRequired"] = "اكتب عنوان الإعلان ومحتواه أولًا.",
                ["announcementPublished"] = "تم نشر الإعلان", ["announcementRecipients"] = "تم إرسال الإعلان إلى {0} شقة نشطة.", ["announcementFailed"] = "تعذر نشر الإعلان. تحقق من صلاحية إرسال الإشعارات.",
                ["chooseReceipt"] = "اختيار صورة الإيصال", ["receiptUploadFailed"] = "تم إرسال الإيداع لكن تعذر رفع صورة الإيصال.", ["receiptPickFailed"] = "تعذر اختيار صورة الإيصال.", ["receipt"] = "إيصال الدفع", ["receiptUnavailable"] = "تعذر فتح صورة الإيصال.",
                ["polls"] = "استطلاعات المبنى", ["pollQuestion"] = "سؤال الاستطلاع", ["pollOptions"] = "الاختيارات مفصولة بفواصل", ["pollDeadline"] = "الموعد النهائي YYYY-MM-DD (اختياري)", ["createPoll"] = "نشر الاستطلاع", ["pollRequired"] = "أدخل السؤال واختيارين على الأقل.", ["pollCreated"] = "تم نشر الاستطلاع.", ["pollCreateFailed"] = "تعذر نشر الاستطلاع.", ["voteRecorded"] = "تم تسجيل صوتك.", ["voteFailed"] = "تعذر تسجيل التصويت أو سبق التصويت في هذا الاستطلاع."
            },
            ["en"] = new Dictionary<string, string>
            {
                ["appTitle"] = "BuildingManagement", ["tagline"] = "Your building, managed in one place",
                ["subtitle"] = "Resident and building management portal", ["signIn"] = "Sign in",
                ["language"] = "Language", ["apiUrl"] = "Mobile API base URL", ["role"] = "Account type",
                ["resident"] = "Resident", ["admin"] = "Building administrator", ["superadmin"] = "Platform administrator",
                ["identifier"] = "Phone number or email", ["credential"] = "Password / PIN", ["building"] = "Building code (if needed)",
                ["apartment"] = "Apartment number (resident)", ["chooseContext"] = "Choose building / apartment",
                ["login"] = "Sign in", ["logout"] = "Sign out", ["checking"] = "Checking your credentials...",
                ["invalidResponse"] = "The server returned an invalid response.",
                ["chooseContextHint"] = "You have more than one access context. Select the building and apartment, then sign in again.",
                ["loginSuccess"] = "Signed in successfully. Welcome ", ["connectionError"] = "Could not connect to BuildingManagement. Check your internet connection and try again.",
                ["loginError"] = "Sign-in failed. Check your details and try again.",
                ["mfaRequired"] = "Two-factor authentication is enabled. Enter your authenticator code.", ["mfaCode"] = "Authenticator code", ["verify"] = "Verify", ["mfaInvalid"] = "The code is invalid or the challenge expired.",
                ["footer"] = "Secure connection to the BuildingManagement platform.",
                ["home"] = "Home", ["welcome"] = "Welcome", ["notifications"] = "Notifications", ["maintenance"] = "Maintenance", ["platformOverview"] = "Platform overview", ["newMaintenanceRequest"] = "New maintenance request", ["requestTitle"] = "Request title", ["requestDescription"] = "Describe the issue", ["submitRequest"] = "Submit request", ["requestSubmitted"] = "Your maintenance request was submitted.", ["requestFailed"] = "Could not submit the maintenance request.", ["startWork"] = "Start work", ["completeWork"] = "Complete", ["totalTenants"] = "Total tenants", ["activeTenants"] = "Active tenants", ["demoTenants"] = "Demo tenants", ["totalSubscriptions"] = "Total subscriptions", ["activeSubscriptions"] = "Active subscriptions", ["trialSubscriptions"] = "Trial subscriptions", ["noMaintenance"] = "No maintenance records", ["status_open"] = "Open", ["status_inprogress"] = "In progress", ["status_done"] = "Completed", ["status_cancelled"] = "Cancelled",
                ["refresh"] = "Refresh", ["signOut"] = "Sign out", ["noNotifications"] = "No notifications yet",
                ["unread"] = "Unread", ["total"] = "Total", ["markRead"] = "Mark as read",
                ["sessionExpired"] = "Your session expired. Please sign in again.", ["connectionUnavailable"] = "Unable to connect to the server.",
                ["loadError"] = "Could not load data. Please try again.", ["readError"] = "Could not update the notification.",
                ["logoutError"] = "Could not complete sign out.",
                ["walletUnavailable"] = "Wallet information is unavailable.", ["balance"] = "Balance",
                ["pendingDeposits"] = "Pending deposits", ["transactions"] = "Transactions",
                ["totalWallet"] = "Total wallet", ["collected"] = "Collected", ["expenses"] = "Expenses",
                ["walletTitle"] = "Wallet", ["submitDeposit"] = "Submit deposit", ["issueInvoice"] = "Issue current invoice",
                ["invalidDepositAmount"] = "Enter a valid amount greater than zero.", ["depositSubmitted"] = "Deposit submitted for review:",
                ["depositFailed"] = "Could not submit the deposit. Check the financial period and try again.", ["invoiceIssued"] = "Invoice issued", ["invoiceUnavailable"] = "The invoice is unavailable for this period.",
                ["confirmDeposit"] = "Confirm deposit", ["confirmDepositPrompt"] = "Have you reviewed this deposit and want to post it to the ledger?", ["yes"] = "Yes", ["no"] = "No",
                ["depositConfirmed"] = "Deposit confirmed and posted to the financial ledger.", ["depositConfirmFailed"] = "Could not confirm the deposit. Check permissions and period status.",
                ["announcementTitle"] = "New building announcement", ["announcementSubject"] = "Announcement title", ["announcementBody"] = "Announcement details",
                ["publishAnnouncement"] = "Publish to all active apartments", ["announcementRequired"] = "Enter an announcement title and message.",
                ["announcementPublished"] = "Announcement published", ["announcementRecipients"] = "The announcement was sent to {0} active apartments.", ["announcementFailed"] = "Could not publish the announcement. Check notification permissions.",
                ["chooseReceipt"] = "Choose receipt image", ["receiptUploadFailed"] = "Deposit submitted, but the receipt image could not be uploaded.", ["receiptPickFailed"] = "Could not select the receipt image.", ["receipt"] = "Payment receipt", ["receiptUnavailable"] = "The receipt image is unavailable.",
                ["polls"] = "Building polls", ["pollQuestion"] = "Poll question", ["pollOptions"] = "Options separated by commas", ["pollDeadline"] = "Deadline YYYY-MM-DD (optional)", ["createPoll"] = "Publish poll", ["pollRequired"] = "Enter a question and at least two options.", ["pollCreated"] = "Poll published.", ["pollCreateFailed"] = "Could not publish the poll.", ["voteRecorded"] = "Your vote has been recorded.", ["voteFailed"] = "Could not record your vote, or this apartment has already voted."
            },
            ["fr"] = new Dictionary<string, string>
            {
                ["appTitle"] = "BuildingManagement", ["tagline"] = "Votre immeuble, géré en un seul endroit",
                ["subtitle"] = "Portail des résidents et de gestion de l'immeuble", ["signIn"] = "Connexion",
                ["language"] = "Langue", ["apiUrl"] = "Adresse de l'API mobile", ["role"] = "Type de compte",
                ["resident"] = "Résident", ["admin"] = "Administrateur d'immeuble", ["superadmin"] = "Administrateur plateforme",
                ["identifier"] = "Téléphone ou adresse e-mail", ["credential"] = "Mot de passe / PIN", ["building"] = "Code de l'immeuble (si nécessaire)",
                ["apartment"] = "Numéro d'appartement (résident)", ["chooseContext"] = "Choisir l'immeuble / l'appartement",
                ["login"] = "Connexion", ["logout"] = "Déconnexion", ["checking"] = "Vérification des identifiants...",
                ["invalidResponse"] = "Réponse invalide du serveur.",
                ["chooseContextHint"] = "Plusieurs contextes sont disponibles. Choisissez l'immeuble et l'appartement, puis reconnectez-vous.",
                ["loginSuccess"] = "Connexion réussie. Bienvenue ", ["connectionError"] = "Connexion à BuildingManagement impossible. Vérifiez votre connexion Internet et réessayez.",
                ["loginError"] = "Échec de la connexion. Vérifiez vos informations.",
                ["mfaRequired"] = "L'authentification à deux facteurs est activée. Saisissez le code de votre application.", ["mfaCode"] = "Code d'authentification", ["verify"] = "Vérifier", ["mfaInvalid"] = "Code invalide ou défi expiré.",
                ["footer"] = "Connexion sécurisée à la plateforme BuildingManagement.",
                ["home"] = "Accueil", ["welcome"] = "Bienvenue", ["notifications"] = "Notifications", ["maintenance"] = "Maintenance", ["noMaintenance"] = "Aucun dossier de maintenance", ["status_open"] = "Ouvert", ["status_inprogress"] = "En cours", ["status_done"] = "Terminé", ["status_cancelled"] = "Annulé",
                ["refresh"] = "Actualiser", ["signOut"] = "Quitter", ["noNotifications"] = "Aucune notification",
                ["unread"] = "Non lues", ["total"] = "Total", ["markRead"] = "Marquer comme lue",
                ["sessionExpired"] = "Session expirée. Veuillez vous reconnecter.", ["connectionUnavailable"] = "Serveur inaccessible.",
                ["loadError"] = "Impossible de charger les données.", ["readError"] = "Impossible de mettre à jour la notification.",
                ["logoutError"] = "Déconnexion impossible."
            },
            ["de"] = new Dictionary<string, string>
            {
                ["appTitle"] = "BuildingManagement", ["tagline"] = "Ihr Gebäude – zentral verwaltet",
                ["subtitle"] = "Portal für Bewohner und Gebäudeverwaltung", ["signIn"] = "Anmelden",
                ["language"] = "Sprache", ["apiUrl"] = "Basisadresse der Mobile-API", ["role"] = "Kontotyp",
                ["resident"] = "Bewohner", ["admin"] = "Gebäudeverwalter", ["superadmin"] = "Plattformadministrator",
                ["identifier"] = "Telefonnummer oder E-Mail", ["credential"] = "Passwort / PIN", ["building"] = "Gebäudecode (falls nötig)",
                ["apartment"] = "Wohnungsnummer (Bewohner)", ["chooseContext"] = "Gebäude / Wohnung auswählen",
                ["login"] = "Anmelden", ["logout"] = "Abmelden", ["checking"] = "Anmeldedaten werden geprüft...",
                ["invalidResponse"] = "Ungültige Serverantwort.",
                ["chooseContextHint"] = "Mehrere Zugriffskontexte gefunden. Gebäude und Wohnung auswählen und erneut anmelden.",
                ["loginSuccess"] = "Erfolgreich angemeldet. Willkommen ", ["connectionError"] = "Server nicht erreichbar. API-Adresse prüfen.",
                ["loginError"] = "Anmeldung fehlgeschlagen. Bitte Angaben prüfen.",
                ["mfaRequired"] = "Zwei-Faktor-Authentifizierung ist aktiviert. Authenticator-Code eingeben.", ["mfaCode"] = "Authenticator-Code", ["verify"] = "Bestätigen", ["mfaInvalid"] = "Code ungültig oder Anfrage abgelaufen.",
                ["footer"] = "Sichere Verbindung zur BuildingManagement-Plattform.",
                ["home"] = "Startseite", ["welcome"] = "Willkommen", ["notifications"] = "Benachrichtigungen", ["maintenance"] = "Wartung", ["noMaintenance"] = "Keine Wartungseinträge", ["status_open"] = "Offen", ["status_inprogress"] = "In Bearbeitung", ["status_done"] = "Abgeschlossen", ["status_cancelled"] = "Abgebrochen",
                ["refresh"] = "Aktualisieren", ["signOut"] = "Abmelden", ["noNotifications"] = "Keine Benachrichtigungen",
                ["unread"] = "Ungelesen", ["total"] = "Gesamt", ["markRead"] = "Als gelesen markieren",
                ["sessionExpired"] = "Sitzung abgelaufen. Bitte erneut anmelden.", ["connectionUnavailable"] = "Server nicht erreichbar.",
                ["loadError"] = "Daten konnten nicht geladen werden.", ["readError"] = "Benachrichtigung konnte nicht aktualisiert werden.",
                ["logoutError"] = "Abmeldung fehlgeschlagen."
            }
        };

    public static string GetLoginError(MobileApiException error)
    {
        var title = error.Title ?? "";
        if (error.StatusCode == 401)
            return CurrentLanguage == "ar" ? "بيانات الدخول غير صحيحة، أو لا يوجد حساب نشط لهذا النوع من الحسابات. تأكد من اختيار الدور الصحيح." : "The credentials are invalid or no active account exists for this account type. Check the selected role.";
        if (error.StatusCode == 403 && title.Contains("MFA enrollment", StringComparison.OrdinalIgnoreCase))
            return CurrentLanguage == "ar" ? "حساب مسؤول المنصة يحتاج إلى تفعيل المصادقة الثنائية من الموقع أولاً، ثم أعد المحاولة." : "The platform administrator must enroll an authenticator in the website before mobile sign-in.";
        if (error.StatusCode == 403 && title.Contains("Context", StringComparison.OrdinalIgnoreCase))
            return CurrentLanguage == "ar" ? "تم التعرف على الحساب، لكن لا يوجد مبنى أو شقة نشطة ومصرح بها لهذا الدور. راجع صلاحيات الحساب." : "The account was recognized, but it has no active authorized building or apartment context.";
        if (error.StatusCode == 429)
            return CurrentLanguage == "ar" ? "محاولات الدخول كثيرة. انتظر دقيقة ثم حاول مرة أخرى." : "Too many sign-in attempts. Wait one minute and try again.";
        if (error.StatusCode == 400)
            return CurrentLanguage == "ar"
                ? "بيانات الطلب غير مكتملة: " + (error.ValidationMessage ?? "راجع رقم الهاتف/البريد ونوع الحساب.")
                : "The sign-in request is incomplete: " + (error.ValidationMessage ?? "Check the identifier and account type.");
        if (error.StatusCode >= 500)
        {
            var reference = string.IsNullOrWhiteSpace(error.TraceId) ? "" : $" المرجع: {error.TraceId}";
            return CurrentLanguage == "ar" ? "حدث خطأ داخل الخادم أثناء تسجيل الدخول. حاول لاحقاً." + reference : "The server encountered an error during sign-in. Try again later." + reference;
        }
        return CurrentLanguage == "ar"
            ? $"تعذر تسجيل الدخول (HTTP {error.StatusCode}). {error.Detail ?? error.Title}"
            : $"Sign-in failed (HTTP {error.StatusCode}). {error.Detail ?? error.Title}";
    }
    public static string CurrentLanguage { get; private set; } = "ar";

    public static IReadOnlyList<MobileLanguageOption> Languages { get; } =
    [
        new("ar-EG", "العربية"), new("en", "English"), new("fr", "Français"), new("de", "Deutsch")
    ];

    public static IReadOnlyList<MobileRoleOption> Roles =>
    [
        new("resident", Get("resident")), new("admin", Get("admin")), new("superadmin", Get("superadmin"))
    ];

    public static void Initialize()
    {
        var saved = Preferences.Default.Get("mobile_culture", "ar-EG");
        SetCulture(saved, persist: false);
    }

    public static void SetCulture(string culture, bool persist = true)
    {
        var language = (culture ?? "ar").Split('-', StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
        if (!Text.ContainsKey(language)) language = "ar";
        var cultureInfo = CultureInfo.GetCultureInfo(language == "ar" ? "ar-EG" : language);
        CurrentLanguage = language;
        CultureInfo.CurrentCulture = cultureInfo;
        CultureInfo.CurrentUICulture = cultureInfo;
        if (persist) Preferences.Default.Set("mobile_culture", cultureInfo.Name);
    }

    public static string Get(string key)
    {
        if (key is "customerSubscriptions" or "noSubscriptions" or "receipt" or "confirm" or "vote" or "noPendingDeposits" or "noDepositHistory" or "noPolls")
        {
            return (key, CurrentLanguage) switch
            {
                ("customerSubscriptions", "ar") => "\u0627\u0634\u062a\u0631\u0627\u0643\u0627\u062a \u0627\u0644\u0639\u0645\u0644\u0627\u0621",
                ("noSubscriptions", "ar") => "\u0644\u0627 \u062a\u0648\u062c\u062f \u0627\u0634\u062a\u0631\u0627\u0643\u0627\u062a",
                ("receipt", "ar") => "\u0627\u0644\u0625\u064a\u0635\u0627\u0644",
                ("confirm", "ar") => "\u062a\u0623\u0643\u064a\u062f",
                ("vote", "ar") => "\u062a\u0635\u0648\u064a\u062a",
                ("noPendingDeposits", "ar") => "\u0644\u0627 \u062a\u0648\u062c\u062f \u0625\u064a\u062f\u0627\u0639\u0627\u062a \u0645\u0639\u0644\u0642\u0629",
                ("noDepositHistory", "ar") => "\u0644\u0627 \u064a\u0648\u062c\u062f \u0633\u062c\u0644 \u0625\u064a\u062f\u0627\u0639\u0627\u062a",
                ("noPolls", "ar") => "\u0644\u0627 \u062a\u0648\u062c\u062f \u0627\u0633\u062a\u0637\u0644\u0627\u0639\u0627\u062a \u0645\u062a\u0627\u062d\u0629",
                ("customerSubscriptions", "fr") => "Abonnements clients",
                ("noSubscriptions", "fr") => "Aucun abonnement trouvé",
                ("receipt", "fr") => "Reçu",
                ("confirm", "fr") => "Confirmer",
                ("vote", "fr") => "Voter",
                ("noPendingDeposits", "fr") => "Aucun dépôt en attente",
                ("noDepositHistory", "fr") => "Aucun historique de dépôt",
                ("noPolls", "fr") => "Aucun sondage disponible",
                ("customerSubscriptions", "de") => "Kundenabonnements",
                ("noSubscriptions", "de") => "Keine Abonnements gefunden",
                ("receipt", "de") => "Beleg",
                ("confirm", "de") => "Bestätigen",
                ("vote", "de") => "Abstimmen",
                ("noPendingDeposits", "de") => "Keine ausstehenden Einzahlungen",
                ("noDepositHistory", "de") => "Kein Einzahlungsverlauf",
                ("noPolls", "de") => "Keine Umfragen verfügbar",                ("customerSubscriptions", _) => "Customer subscriptions",
                ("noSubscriptions", _) => "No subscriptions found",
                ("receipt", _) => "Receipt",
                ("confirm", _) => "Confirm",
                ("vote", _) => "Vote",
                ("noPendingDeposits", _) => "No pending deposits",
                ("noDepositHistory", _) => "No deposit history",
                ("noPolls", _) => "No polls available",
                _ => key
            };
        }

        if (key is "closePoll" or "reopenPoll" or "closePollPrompt" or "reopenPollPrompt" or "pollClosed" or "pollReopened" or "pollStatusFailed" or "cancelDeposit" or "cancelDepositReasonPrompt" or "cancelDepositReason" or "depositCancelled" or "depositCancelFailed" or "reverseDeposit" or "reverseDepositReasonPrompt" or "reverseDepositReason" or "depositReversed" or "depositReverseFailed" or "depositHistory" or "offlineReadOnly" or "openFile" or "shareFile" or "fileActionTitle" or "settings" or "announcements" or "platformOverview" or "wallet" or "qrAccess" or "residentHomeSummary")
        {
            var arabic = CurrentLanguage == "ar";
            return key switch
            {
                "closePoll" => arabic ? "إغلاق الاستطلاع" : "Close poll",
                "reopenPoll" => arabic ? "إعادة فتح الاستطلاع" : "Reopen poll",
                "closePollPrompt" => arabic ? "هل تريد إغلاق التصويت ومنع استقبال أصوات جديدة؟" : "Close voting and stop accepting new votes?",
                "reopenPollPrompt" => arabic ? "هل تريد إعادة فتح التصويت؟" : "Reopen voting for this poll?",
                "pollClosed" => arabic ? "تم إغلاق الاستطلاع." : "Poll closed.",
                "pollReopened" => arabic ? "تم إعادة فتح الاستطلاع." : "Poll reopened.",
                "cancelDeposit" => arabic ? "إلغاء الإيداع" : "Cancel deposit",
                "cancelDepositReasonPrompt" => arabic ? "اكتب سبب إلغاء الإيداع المعلّق. سيتم حفظ السبب في سجل التدقيق." : "Enter a reason for cancelling this pending deposit. The reason is audited.",
                "cancelDepositReason" => arabic ? "سبب الإلغاء" : "Cancellation reason",
                "depositCancelled" => arabic ? "تم إلغاء الإيداع المعلّق." : "Pending deposit cancelled.",
                "depositCancelFailed" => arabic ? "تعذر إلغاء الإيداع. قد تكون الدفعة لم تعد معلّقة أو الفترة المالية مغلقة أو لا تملك الصلاحية." : "Could not cancel the deposit. It may no longer be pending, the period may be closed, or permission may be missing.",
                "reverseDeposit" => arabic ? "عكس الإيداع المؤكد" : "Reverse confirmed deposit",
                "reverseDepositReasonPrompt" => arabic ? "اكتب سبب عكس الإيداع. سيتم إنشاء قيد عكسي ولن يُحذف القيد الأصلي." : "Enter a reason. A compensating ledger entry will be created; the original entry will remain.",
                "reverseDepositReason" => arabic ? "سبب العكس" : "Reversal reason",
                "depositReversed" => arabic ? "تم عكس الإيداع وإنشاء القيد المقابل." : "Deposit reversed with a compensating ledger entry.",
                "depositReverseFailed" => arabic ? "تعذر عكس الإيداع. تحقق من الصلاحية والفترة المالية وحالة الدفعة." : "Could not reverse the deposit. Check permission, financial period and deposit status.",
                "depositHistory" => arabic ? "سجل الإيداعات" : "Deposit history",
                "offlineReadOnly" => "Offline • Read-only",
                "openFile" => CurrentLanguage switch { "ar" => "فتح الملف", "fr" => "Ouvrir le fichier", "de" => "Datei öffnen", _ => "Open file" },
                "shareFile" => CurrentLanguage switch { "ar" => "مشاركة الملف", "fr" => "Partager le fichier", "de" => "Datei teilen", _ => "Share file" },
                "fileActionTitle" => CurrentLanguage switch { "ar" => "ماذا تريد أن تفعل بالملف؟", "fr" => "Que souhaitez-vous faire du fichier ?", "de" => "Was möchten Sie mit der Datei tun?", _ => "What would you like to do with this file?" },
                "settings" => CurrentLanguage switch { "ar" => "الإعدادات", "fr" => "Paramètres", "de" => "Einstellungen", _ => "Settings" },
                "qrAccess" => CurrentLanguage switch { "ar" => "رموز QR والدخول", "fr" => "Codes QR et accès", "de" => "QR-Codes und Zugang", _ => "QR access" },
                "residentHomeSummary" => CurrentLanguage switch { "ar" => "ملخص الشقة", "fr" => "Résumé du logement", "de" => "Wohnungsübersicht", _ => "Apartment summary" },
                "announcements" => CurrentLanguage switch { "ar" => "الإعلانات", "fr" => "Annonces", "de" => "Ankündigungen", _ => "Announcements" },
                "platformOverview" => CurrentLanguage switch { "ar" => "\u0646\u0638\u0631\u0629 \u0639\u0627\u0645\u0629 \u0639\u0644\u0649 \u0627\u0644\u0645\u0646\u0635\u0629", "fr" => "Vue d’ensemble", "de" => "Plattformübersicht", _ => "Platform overview" },
                "wallet" => CurrentLanguage switch { "ar" => "\u0627\u0644\u0645\u062d\u0641\u0638\u0629 \u0648\u0627\u0644\u0641\u0648\u0627\u062a\u064a\u0631", "fr" => "Portefeuille et factures", "de" => "Wallet und Rechnungen", _ => "Wallet and invoices" },
                _ => arabic ? "تعذر تحديث حالة الاستطلاع." : "Could not update poll status."
            };
        }
        return Text[CurrentLanguage].TryGetValue(key, out var value) ? value :
            Text["en"].TryGetValue(key, out value) ? value : key;
    }

    public static string CustomerSubscriptions => Get("customerSubscriptions");
    public static string NoSubscriptions => Get("noSubscriptions");
    public static string Receipt => Get("receipt");
    public static string Confirm => Get("confirm");
    public static string Vote => Get("vote");
    public static string NoPendingDeposits => Get("noPendingDeposits");
    public static string NoDepositHistory => Get("noDepositHistory");
    public static string NoPolls => Get("noPolls");
    public static string CancelDeposit => Get("cancelDeposit");
    public static string ReverseDeposit => Get("reverseDeposit");
    public static string ClosePoll => Get("closePoll");
    public static string ReopenPoll => Get("reopenPoll");
    public static string StartWork => Get("startWork");
    public static string CompleteWork => Get("completeWork");
    public static string MarkRead => Get("markRead");

    public static FlowDirection Direction =>
        CurrentLanguage == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
}
