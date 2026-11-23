$ErrorActionPreference = 'Stop'
$root = 'D:\Projects\BuildingManagement-MVC'
$resourceDir = Join-Path $root 'Resources'
$actor = 'localization-seed'

# Customer-facing guide text. Each row is Key | English | Arabic | French | German.
$translationRows = @'
UserGuide_SystemCapabilities|System capabilities|إمكانات النظام|Fonctionnalités de la plateforme|Systemfunktionen
UserGuide_SystemCapabilitiesDetails|The platform brings building operations, resident services, finance, communications, security, reporting and platform administration into one role-controlled workspace. Available modules depend on the user role, building assignment and the tenant plan.|تجمع المنصة إدارة المباني وخدمات السكان والعمليات المالية والاتصالات والأمان والتقارير وإدارة المنصة في مساحة عمل واحدة، مع التحكم في الوصول حسب الدور والعمارة وخطة العميل. وقد تختلف الوحدات المتاحة وفق صلاحيات المستخدم وخطة العميل.|La plateforme réunit la gestion des immeubles, les services aux résidents, les opérations financières, les communications, la sécurité, les rapports et l’administration dans un espace contrôlé par rôles. Les modules disponibles dépendent du rôle, du périmètre de l’immeuble et du forfait du client.|Die Plattform vereint Gebäudeverwaltung, Bewohnerdienste, Finanzprozesse, Kommunikation, Sicherheit, Berichte und Plattformverwaltung in einem rollenbasierten Arbeitsbereich. Verfügbare Module richten sich nach Benutzerrolle, Gebäudeumfang und Kundenpaket.
UserGuide_TenantWorkspace|Tenant workspace|مساحة عمل العميل|Espace client|Mandanten-Arbeitsbereich
UserGuide_TenantWorkspaceDetails|In the SaaS edition, a tenant represents the customer organization, not an individual building or user. One tenant can manage multiple buildings and has its own subscription, license, members and plan entitlements.|في إصدار SaaS، يمثل العميل المؤسسة أو الجهة المشتركة في الخدمة، وليس مبنى أو مستخدمًا منفردًا. ويمكن لمساحة العميل إدارة عدة مبانٍ وامتلاك اشتراك وترخيص وأعضاء وميزات خاصة بخطته.|Dans l’édition SaaS, un client représente une organisation, et non un immeuble ou un utilisateur isolé. Un client peut gérer plusieurs immeubles et possède ses propres abonnement, licence, membres et fonctionnalités incluses dans son forfait.|In der SaaS-Version steht ein Mandant für eine Kundenorganisation, nicht für ein einzelnes Gebäude oder einen Benutzer. Ein Mandant kann mehrere Gebäude verwalten und verfügt über eigene Abonnements, Lizenzen, Mitglieder und Paketfunktionen.
UserGuide_TenantRoles|Tenant membership roles|أدوار عضوية العميل|Rôles des membres du client|Mitgliedsrollen des Mandanten
UserGuide_TenantRolesDetails|The Owner manages the tenant workspace and billing. Administrators manage tenant operations and members. Billing Managers submit payment requests. Viewers have read-only tenant access. These roles are separate from Building Admin and Resident roles, which remain scoped to a building or apartment.|يتولى مالك العميل إدارة مساحة العمل والفوترة. ويدير المسؤولون عمليات العميل وأعضاءه. ويتولى مديرو الفوترة تقديم طلبات الدفع. أما المشاهدون فلهم صلاحية الاطلاع فقط. وهذه الأدوار مستقلة عن أدوار مسؤول العمارة والساكن المرتبطة بعمارة أو شقة محددة.|Le propriétaire gère l’espace client et la facturation. Les administrateurs gèrent les opérations et les membres. Les gestionnaires de facturation soumettent les demandes de paiement. Les lecteurs disposent d’un accès en consultation. Ces rôles sont distincts des rôles Administrateur d’immeuble et Résident, limités à un immeuble ou à un appartement.|Der Eigentümer verwaltet den Mandantenbereich und die Abrechnung. Administratoren verwalten Betrieb und Mitglieder. Abrechnungsmanager reichen Zahlungsanträge ein. Betrachter haben Lesezugriff. Diese Rollen sind von den Rollen Gebäudeadministrator und Bewohner getrennt, die jeweils auf ein Gebäude oder eine Wohnung beschränkt sind.
UserGuide_BuildingAndResidents|Buildings, apartments and residents|المباني والشقق والسكان|Immeubles, appartements et résidents|Gebäude, Wohnungen und Bewohner
UserGuide_BuildingAndResidentsDetails|Authorized staff manage buildings, floors, apartments, building settings and resident assignments. They can provision resident access and maintain apartment details. One account may hold multiple roles, but each role is checked in its own scope. Resident access is limited to the active apartment occupancy linked to the account.|يدير الموظفون المصرح لهم المباني والطوابق والشقق وإعدادات المبنى وتعيينات السكان، ويمكنهم تهيئة دخول السكان وتحديث بيانات الشقق. وقد يجمع الحساب الواحد أكثر من دور، لكن يُتحقق من كل دور في نطاقه المستقل. ويقتصر وصول الساكن على إشغال الشقة النشط المرتبط بحسابه.|Le personnel autorisé gère les immeubles, étages, appartements, paramètres et affectations des résidents. Il peut créer les accès des résidents et mettre à jour les informations des appartements. Un compte peut cumuler plusieurs rôles, chacun étant vérifié dans son propre périmètre. L’accès du résident est limité à l’occupation active liée au compte.|Berechtigte Mitarbeiter verwalten Gebäude, Etagen, Wohnungen, Einstellungen und Bewohnerzuordnungen. Sie können Bewohnerzugänge einrichten und Wohnungsdaten pflegen. Ein Konto kann mehrere Rollen besitzen; jede Rolle wird in ihrem eigenen Bereich geprüft. Der Bewohnerzugriff ist auf das aktive, mit dem Konto verknüpfte Wohnverhältnis beschränkt.
UserGuide_FinanceAndReports|Finance, invoices and reports|المالية والفواتير والتقارير|Finances, factures et rapports|Finanzen, Rechnungen und Berichte
UserGuide_FinanceAndReportsDetails|The finance workspace includes apartment wallets and balances, deposits and payment review, expenses, revenues, financial categories and monthly periods. Authorized users can issue apartment invoices, review reports and export permitted data. Sensitive actions such as payment approval, reversals, period closing or reopening may require elevated permission and MFA. Keep receipts and source notes for traceability.|تشمل مساحة العمل المالية محافظ الشقق وأرصدتها والإيداعات ومراجعة المدفوعات والمصروفات والإيرادات والتصنيفات المالية والفترات الشهرية. ويمكن للمستخدمين المصرح لهم إصدار فواتير الشقق ومراجعة التقارير وتصدير البيانات المسموح بها. وقد تتطلب الإجراءات الحساسة مثل اعتماد المدفوعات أو عكس القيود أو إغلاق الفترات وإعادة فتحها صلاحيات مرتفعة ومصادقة ثنائية. احتفظ بالإيصالات والملاحظات الأصلية لضمان إمكانية التتبع.|L’espace financier comprend les portefeuilles et soldes des appartements, les dépôts et leur validation, les dépenses, recettes, catégories financières et périodes mensuelles. Les utilisateurs autorisés peuvent émettre des factures, consulter les rapports et exporter les données permises. Les actions sensibles, comme l’approbation des paiements, les contrepassations ou la clôture et réouverture d’une période, peuvent exiger des droits élevés et la MFA. Conservez les justificatifs et notes d’origine.|Der Finanzbereich umfasst Wohnungskonten und Salden, Einzahlungen und Zahlungsprüfung, Ausgaben, Einnahmen, Finanzkategorien und Monatsperioden. Berechtigte Benutzer können Wohnungsrechnungen erstellen, Berichte prüfen und freigegebene Daten exportieren. Sensible Aktionen wie Zahlungsfreigaben, Stornierungen sowie Abschluss oder Wiederöffnung von Perioden können erhöhte Rechte und MFA erfordern. Bewahren Sie Belege und Quelldaten für die Nachvollziehbarkeit auf.
UserGuide_MaintenanceAndCommunication|Maintenance and communication|الصيانة والتواصل|Maintenance et communication|Wartung und Kommunikation
UserGuide_MaintenanceAndCommunicationDetails|The maintenance workflow records resident requests, assignments, comments, attachments and status changes. Polls collect resident responses. In-app notifications and configured WhatsApp messages deliver operational updates according to provider availability, valid contact details and the permissions assigned to the operator.|يسجل مسار الصيانة طلبات السكان والتكليفات والتعليقات والمرفقات وتغييرات الحالة. وتجمع الاستطلاعات ردود السكان. وتساعد إشعارات التطبيق ورسائل WhatsApp بعد إعدادها على إيصال التحديثات التشغيلية، وفق توافر مزود الخدمة وصحة بيانات الاتصال والصلاحيات الممنوحة للمستخدم.|Le processus de maintenance enregistre les demandes des résidents, affectations, commentaires, pièces jointes et changements de statut. Les sondages recueillent les réponses des résidents. Les notifications intégrées et les messages WhatsApp configurés diffusent les mises à jour selon la disponibilité du fournisseur, les coordonnées et les autorisations de l’opérateur.|Der Wartungsprozess erfasst Bewohneranfragen, Zuweisungen, Kommentare, Anhänge und Statusänderungen. Umfragen sammeln Rückmeldungen der Bewohner. In-App-Benachrichtigungen und konfigurierte WhatsApp-Nachrichten informieren abhängig von Anbieter, gültigen Kontaktdaten und den Berechtigungen des Bedieners.
UserGuide_QrPresenceAndDvr|QR access, presence and cameras|الدخول عبر QR والحضور والكاميرات|Accès QR, présence et caméras|QR-Zugang, Präsenz und Kameras
UserGuide_QrPresenceAndDvrDetails|QR features support approved sign-in or verification flows; some tokens are time-limited or single-use. Presence indicators show recent application activity, not continuous physical tracking. DVR and camera screens are available only when the tenant plan, building configuration and user permissions allow them. Camera credentials and streams remain protected by authenticated access controls.|تدعم وظائف QR مسارات الدخول أو التحقق المعتمدة، وقد تكون بعض الرموز محددة المدة أو للاستخدام مرة واحدة. وتعرض مؤشرات الحضور نشاط التطبيق الأخير، ولا تمثل تتبعًا ماديًا مستمرًا. ولا تتاح شاشات أجهزة التسجيل والكاميرات إلا إذا سمحت خطة العميل وإعدادات المبنى وصلاحيات المستخدم. وتظل بيانات اعتماد الكاميرات والبث محمية بضوابط الوصول المصرح به.|Les fonctions QR prennent en charge les parcours autorisés de connexion ou de vérification ; certains jetons sont temporaires ou à usage unique. Les indicateurs de présence reflètent une activité récente de l’application et non un suivi physique continu. Les écrans DVR et caméras dépendent du forfait, de la configuration de l’immeuble et des droits de l’utilisateur. Les identifiants et flux vidéo restent protégés par des contrôles d’accès authentifiés.|QR-Funktionen unterstützen freigegebene Anmelde- und Prüfabläufe; einige Token sind zeitlich begrenzt oder nur einmal verwendbar. Präsenzanzeigen zeigen die jüngste Anwendungsaktivität und keine kontinuierliche physische Überwachung. DVR- und Kameraseiten hängen vom Paket, der Gebäudekonfiguration und den Benutzerrechten ab. Kamerazugangsdaten und Streams sind durch authentifizierte Zugriffskontrollen geschützt.
UserGuide_PlatformAdministration|Platform administration|إدارة المنصة|Administration de la plateforme|Plattformverwaltung
UserGuide_PlatformAdministrationDetails|Platform SuperAdmins manage tenant onboarding and status, plans, feature entitlements, subscriptions, licenses and manual payment reviews. They also administer platform settings, identity governance, language configuration, application logs and system health. Platform privileges are distinct from tenant membership and building-level permissions.|يدير مسؤول المنصة الأعلى تسجيل العملاء وحالاتهم والخطط وميزات الاشتراك والاشتراكات والتراخيص ومراجعة المدفوعات اليدوية. كما يدير إعدادات المنصة وحوكمة الهوية وإعدادات اللغات وسجلات التطبيق وصحة النظام. وتختلف صلاحيات المنصة عن عضوية العميل وصلاحيات إدارة المباني.|Les SuperAdmins de la plateforme gèrent l’intégration et le statut des clients, les forfaits, les fonctionnalités, les abonnements, les licences et l’examen des paiements manuels. Ils administrent également les paramètres, la gouvernance des identités, les langues, les journaux applicatifs et l’état du système. Ces privilèges sont distincts des rôles des membres du client et des droits par immeuble.|Plattform-SuperAdmins verwalten das Onboarding und den Status von Mandanten, Tarife, Funktionsfreigaben, Abonnements, Lizenzen und die Prüfung manueller Zahlungen. Außerdem verwalten sie Plattformparameter, Identitätsverwaltung, Spracheinstellungen, Anwendungsprotokolle und Systemstatus. Diese Rechte sind von Mandantenmitgliedschaften und Gebäudeberechtigungen getrennt.
UserGuide_SubscriptionsAndPayments|Subscriptions, payments and licenses|الاشتراكات والمدفوعات والتراخيص|Abonnements, paiements et licences|Abonnements, Zahlungen und Lizenzen
UserGuide_SubscriptionsAndPaymentsDetails|A new tenant can begin with the configured 14-day trial. Paid subscriptions can be monthly or annual according to the selected plan. The tenant Owner or Billing Manager submits payment details and proof; submission alone does not activate service. A Platform SuperAdmin reviews and approves the payment before the subscription and license are activated. Expiry may trigger a configured grace or read-only state; customer data is not deleted because a subscription expires.|يمكن أن يبدأ العميل الجديد بفترة تجريبية مدتها 14 يومًا وفق الإعدادات. وتكون الاشتراكات المدفوعة شهرية أو سنوية حسب الخطة المختارة. يقدم مالك العميل أو مدير الفوترة بيانات الدفع وإثباته، لكن الإرسال وحده لا يفعّل الخدمة. يراجع مسؤول المنصة الأعلى الطلب ويوافق عليه قبل تفعيل الاشتراك والترخيص. وقد يؤدي الانتهاء إلى فترة سماح أو وضع قراءة فقط وفق الإعدادات، ولا تُحذف بيانات العميل بسبب انتهاء الاشتراك.|Un nouveau client peut commencer avec la période d’essai configurée de 14 jours. Les abonnements payants peuvent être mensuels ou annuels selon le forfait choisi. Le propriétaire ou le gestionnaire de facturation transmet les informations et le justificatif de paiement ; cette soumission n’active pas le service. Un SuperAdmin examine et approuve le paiement avant l’activation de l’abonnement et de la licence. À l’expiration, une période de grâce ou un mode lecture seule configurable peut s’appliquer ; les données du client ne sont pas supprimées.|Ein neuer Mandant kann mit der konfigurierten 14-tägigen Testphase beginnen. Bezahlte Abonnements sind je nach gewähltem Tarif monatlich oder jährlich möglich. Der Eigentümer oder Abrechnungsmanager reicht Zahlungsdaten und Beleg ein; dadurch wird der Dienst noch nicht aktiviert. Erst nach Prüfung und Freigabe durch einen Plattform-SuperAdmin werden Abonnement und Lizenz aktiviert. Bei Ablauf kann ein konfigurierter Kulanz- oder Nur-Lesezeitraum gelten; Kundendaten werden nicht gelöscht.
UserGuide_SecurityBackupAndLanguages|Security, backup and languages|الأمان والنسخ الاحتياطي واللغات|Sécurité, sauvegarde et langues|Sicherheit, Sicherung und Sprachen
UserGuide_SecurityBackupAndLanguagesDetails|Access is checked against the signed-in identity, active role and assigned scope. MFA protects selected privileged actions; audit logs record important business and security events. Authorized platform operators can create, download and restore supported backups. Restore may replace data and is a high-impact operation: verify the target environment and archive first. The interface supports Arabic, English, French and German, with right-to-left layout for Arabic.|يُتحقق من الوصول وفق هوية المستخدم والدور النشط والنطاق المخصص له. وتحمي المصادقة الثنائية بعض الإجراءات ذات الامتيازات العالية، ويسجل سجل التدقيق الأحداث المهمة للأعمال والأمان. ويمكن لمشغلي المنصة المصرح لهم إنشاء النسخ الاحتياطية المدعومة وتنزيلها واستعادتها. وقد تستبدل الاستعادة بيانات موجودة، لذا فهي عملية عالية التأثير ويجب التحقق من البيئة والأرشيف أولًا. تدعم الواجهة العربية والإنجليزية والفرنسية والألمانية، مع اتجاه من اليمين إلى اليسار للعربية.|L’accès est vérifié selon l’identité connectée, le rôle actif et le périmètre attribué. La MFA protège certaines actions privilégiées ; les journaux d’audit consignent les événements métier et de sécurité. Les opérateurs de plateforme autorisés peuvent créer, télécharger et restaurer les sauvegardes prises en charge. Une restauration peut remplacer des données : vérifiez d’abord l’environnement cible et l’archive. L’interface prend en charge l’arabe, l’anglais, le français et l’allemand, avec une mise en page de droite à gauche pour l’arabe.|Der Zugriff wird anhand der angemeldeten Identität, aktiven Rolle und des zugewiesenen Bereichs geprüft. MFA schützt ausgewählte privilegierte Aktionen; Audit-Protokolle erfassen wichtige Geschäfts- und Sicherheitsereignisse. Berechtigte Plattformbetreiber können unterstützte Sicherungen erstellen, herunterladen und wiederherstellen. Eine Wiederherstellung kann Daten ersetzen; prüfen Sie daher zuerst Zielumgebung und Archiv. Die Oberfläche unterstützt Arabisch, Englisch, Französisch und Deutsch; Arabisch wird von rechts nach links dargestellt.
Choose_New_PIN_And_Confirm|Choose a new PIN and confirm it.|اختر رقم PIN جديدًا وأكّده.|Choisissez un nouveau code PIN et confirmez-le.|Legen Sie eine neue PIN fest und bestätigen Sie sie.
Failed_To_Add_Expense|Failed to add expense.|تعذر إضافة المصروف.|Échec de l’ajout de la dépense.|Ausgabe konnte nicht hinzugefügt werden.
Failed_To_Delete_Expense|Failed to delete expense.|تعذر حذف المصروف.|Échec de la suppression de la dépense.|Ausgabe konnte nicht gelöscht werden.
Failed_To_Add_Revenue|Failed to add revenue.|تعذر إضافة الإيراد.|Échec de l’ajout du revenu.|Einnahme konnte nicht hinzugefügt werden.
Failed_To_Delete_Revenue|Failed to delete revenue.|تعذر حذف الإيراد.|Échec de la suppression du revenu.|Einnahme konnte nicht gelöscht werden.
Please_Check_The_Entered_Data|Please check the entered data.|يرجى مراجعة البيانات المدخلة.|Veuillez vérifier les données saisies.|Bitte überprüfen Sie die eingegebenen Daten.
'@ | ConvertFrom-Csv -Delimiter '|' -Header Key,En,Ar,Fr,De
$arabicFixRows = @'
Mfa_Setup_Title|إعداد المصادقة الثنائية
Mfa_Setup_Authenticator_App|إعداد تطبيق المصادقة
Mfa_Admin_Security_Requirement|متطلب أمان المسؤول
Mfa_Mandatory_Enrollment_Notice|يجب إعداد المصادقة الثنائية قبل الوصول إلى النظام. لن تتمكن من المتابعة حتى إكمال الإعداد.
Mfa_Open_Authenticator_Instructions|افتح تطبيق المصادقة مثل Microsoft Authenticator أو Google Authenticator.
Mfa_Scan_Qr_Instructions|امسح رمز QR باستخدام تطبيق المصادقة.
Mfa_Confirm_Setup_Instructions|أدخل رمز التحقق المكوّن من ستة أرقام لتأكيد الإعداد.
Mfa_Manual_Setup_Key|مفتاح الإعداد اليدوي:
Mfa_Six_Digit_Verification_Code|رمز التحقق المكوّن من ستة أرقام
Mfa_Confirm_And_Enable|تأكيد وتفعيل
Mfa_Enrollment_Expiry_Notice|تنتهي صلاحية جلسة الإعداد لأسباب أمنية بعد مدة قصيرة. إذا انتهت، ابدأ تسجيل الدخول مرة أخرى.
Mfa_Cancel_And_Return_To_Sign_In|إلغاء والعودة إلى تسجيل الدخول
Mfa_Invalid_Code_Try_Again|رمز التحقق غير صحيح. تحقق من الوقت في جهاز المصادقة ثم حاول مرة أخرى.
Mfa_Enrollment_Expired_Sign_In_Again|انتهت صلاحية جلسة الإعداد. سجّل الدخول مرة أخرى.
Mfa_Disable_Not_Allowed|لا يمكن تعطيل المصادقة الثنائية للحسابات المحمية أو عندما تكون مطلوبة بموجب سياسة الأمان.
Mfa_Administrator_Protected_Description|حساب المسؤول محمي بالمصادقة الثنائية. يجب إكمال التحقق قبل تنفيذ الإجراءات الحساسة. احتفظ برموز الاسترداد في مكان آمن.
Mfa_Admin_Not_Enrolled_Title|لم يتم إعداد المصادقة الثنائية للمسؤول.
Mfa_Admin_Enroll_Before_Access|يجب إعداد المصادقة الثنائية قبل الوصول إلى وظائف الإدارة.
Mfa_Authenticator_Setup_Qr_Alt|رمز QR لإعداد تطبيق المصادقة
Mfa_Administrator_Protected_Title|حساب المسؤول محمي.
Mfa_Setup_Authenticator_Button|إعداد تطبيق المصادقة
Mfa_Status_Label|حالة المصادقة الثنائية
Mfa_Status_Enabled|مفعّلة
Mfa_Status_Disabled|غير مفعّلة
Mfa_Unused_Recovery_Codes|رموز الاسترداد غير المستخدمة
Mfa_Enrolled_At_Utc|تاريخ إعداد المصادقة (UTC)
Mfa_Last_Verified_At_Utc|آخر تحقق ناجح للمصادقة (UTC)
Admin_Identity_Mode_Notice|يعمل هذا الحساب في وضع هوية مشترك؛ قد تتمكن من ربط حساب ساكن موجود بدل إنشاء هوية جديدة.
Link_Existing_Resident_Account|ربط حساب ساكن موجود بدل إنشاء حساب جديد
Admin_Shared_Phone_Login_Note|قد يستخدم عدة مستخدمين رقم الهاتف نفسه لتسجيل الدخول، لكن يجب أن يكون لكل حساب رمز PIN شخصي مستقل.
Existing_Resident_PIN_Will_Be_Kept|سيتم الاحتفاظ برمز PIN الخاص بالساكن الموجود دون تغييره.
'@ | ConvertFrom-Csv -Delimiter '|' -Header Key,Value

function Set-ResxValue([string]$Xml, [string]$Key, [string]$Value) {
    $escaped = [System.Security.SecurityElement]::Escape($Value)
    $pattern = '(?s)(<data\b(?=[^>]*\bname="' + [regex]::Escape($Key) + '")[^>]*>\s*<value>).*?(</value>\s*</data>)'
    $match = [regex]::Match($Xml, $pattern)
    if ($match.Success) {
        $evaluator = [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + $escaped + $m.Groups[2].Value }
        return [regex]::Replace($Xml, $pattern, $evaluator, 1)
    }
    $entry = '  <data name="' + $Key + '" xml:space="preserve"><value>' + $escaped + '</value></data>' + [Environment]::NewLine
    return $Xml.Replace('</root>', $entry + '</root>')
}
$resourceFiles = @{
    'Shared.resx' = 'En'
    'Shared.en.resx' = 'En'
    'Shared.ar.resx' = 'Ar'
    'Shared.fr.resx' = 'Fr'
    'Shared.de.resx' = 'De'
}
foreach ($file in $resourceFiles.Keys) {
    $path = Join-Path $resourceDir $file
    $xml = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
    $column = $resourceFiles[$file]
    foreach ($row in $translationRows) { $xml = Set-ResxValue $xml $row.Key $row.$column }
    if ($file -eq 'Shared.ar.resx') {
        foreach ($row in $arabicFixRows) { $xml = Set-ResxValue $xml $row.Key $row.Value }
    }
    [IO.File]::WriteAllText($path, $xml, [Text.UTF8Encoding]::new($true))
    Write-Output "$file updated"
}
# Add a customer-facing capability section to the in-app guide.
$viewPath = Join-Path $root 'Views\Help\Index.cshtml'
$view = [IO.File]::ReadAllText($viewPath, [Text.Encoding]::UTF8)
$tocAnchor = '        <h5>@Loc.T("Contents")</h5>'
$toc = @'
        <a href="#system-capabilities">@Loc.T("UserGuide_SystemCapabilities")</a>
        <a href="#tenant-workspace" class="sub">@Loc.T("UserGuide_TenantWorkspace")</a>
        <a href="#tenant-roles" class="sub">@Loc.T("UserGuide_TenantRoles")</a>
        <a href="#building-residents" class="sub">@Loc.T("UserGuide_BuildingAndResidents")</a>
        <a href="#finance-reports" class="sub">@Loc.T("UserGuide_FinanceAndReports")</a>
        <a href="#maintenance-communication" class="sub">@Loc.T("UserGuide_MaintenanceAndCommunication")</a>
        <a href="#qr-presence-dvr" class="sub">@Loc.T("UserGuide_QrPresenceAndDvr")</a>
        <a href="#platform-administration" class="sub">@Loc.T("UserGuide_PlatformAdministration")</a>
        <a href="#subscriptions-payments" class="sub">@Loc.T("UserGuide_SubscriptionsAndPayments")</a>
        <a href="#security-backup-languages" class="sub">@Loc.T("UserGuide_SecurityBackupAndLanguages")</a>
'@
if (-not $view.Contains($tocAnchor)) { throw 'Help TOC insertion point not found.' }
if (-not $view.Contains('id="system-capabilities"')) {
    $view = $view.Replace($tocAnchor, $tocAnchor + [Environment]::NewLine + $toc.TrimEnd())
    $introEnd = '        </p>' + [Environment]::NewLine + [Environment]::NewLine + '        @* ============================================================ *@' + [Environment]::NewLine + '        @* 1. Getting Started'
    $section = @'
        </p>

        <h2 id="system-capabilities">@Loc.T("UserGuide_SystemCapabilities")</h2>
        <p>@Loc.T("UserGuide_SystemCapabilitiesDetails")</p>
        <h3 id="tenant-workspace">@Loc.T("UserGuide_TenantWorkspace")</h3>
        <p>@Loc.T("UserGuide_TenantWorkspaceDetails")</p>
        <h3 id="tenant-roles">@Loc.T("UserGuide_TenantRoles")</h3>
        <p>@Loc.T("UserGuide_TenantRolesDetails")</p>
        <h3 id="building-residents">@Loc.T("UserGuide_BuildingAndResidents")</h3>
        <p>@Loc.T("UserGuide_BuildingAndResidentsDetails")</p>
        <h3 id="finance-reports">@Loc.T("UserGuide_FinanceAndReports")</h3>
        <p>@Loc.T("UserGuide_FinanceAndReportsDetails")</p>
        <h3 id="maintenance-communication">@Loc.T("UserGuide_MaintenanceAndCommunication")</h3>
        <p>@Loc.T("UserGuide_MaintenanceAndCommunicationDetails")</p>
        <h3 id="qr-presence-dvr">@Loc.T("UserGuide_QrPresenceAndDvr")</h3>
        <p>@Loc.T("UserGuide_QrPresenceAndDvrDetails")</p>
        <h3 id="platform-administration">@Loc.T("UserGuide_PlatformAdministration")</h3>
        <p>@Loc.T("UserGuide_PlatformAdministrationDetails")</p>
        <h3 id="subscriptions-payments">@Loc.T("UserGuide_SubscriptionsAndPayments")</h3>
        <p>@Loc.T("UserGuide_SubscriptionsAndPaymentsDetails")</p>
        <h3 id="security-backup-languages">@Loc.T("UserGuide_SecurityBackupAndLanguages")</h3>
        <p>@Loc.T("UserGuide_SecurityBackupAndLanguagesDetails")</p>

        @* ============================================================ *@
        @* 1. Getting Started
'@
    if (-not $view.Contains($introEnd)) { throw 'Help content insertion point not found.' }
    $view = $view.Replace($introEnd, $section)
    [IO.File]::WriteAllText($viewPath, $view, [Text.UTF8Encoding]::new($false))
}
Write-Output 'Help guide updated.'

# Discover all literal localization keys from controllers, services, views and JavaScript.
$discovered = @{}
$folders = @(
    @{ Path = 'Controllers'; Category = 'Controllers'; Filter = '*.cs' },
    @{ Path = 'Services'; Category = 'Services'; Filter = '*.cs' },
    @{ Path = 'Views'; Category = 'Views'; Filter = '*.cshtml' },
    @{ Path = 'wwwroot\js'; Category = 'JavaScript'; Filter = '*.js' }
)
$keyPattern = [regex]'(?:Loc\.T|Loc\.Js|Loc\.JsonDict|LocalizationService\.Get)\s*\(\s*[""]([A-Za-z0-9_.-]+)[""]'
foreach ($folder in $folders) {
    $base = Join-Path $root $folder.Path
    if (-not (Test-Path $base)) { continue }
    foreach ($file in Get-ChildItem $base -Recurse -File -Filter $folder.Filter) {
        $group = $file.FullName.Substring($base.Length).TrimStart('\').Replace('\', '/')
        if ($group.Length -gt 160) { $group = $group.Substring($group.Length - 160) }
        $source = [IO.File]::ReadAllText($file.FullName, [Text.Encoding]::UTF8)
        foreach ($match in $keyPattern.Matches($source)) {
            $key = $match.Groups[1].Value
            if (-not $discovered.ContainsKey($key)) { $discovered[$key] = @{ Category = $folder.Category; SourceGroup = $group } }
        }
    }
}

# Load resource values. The neutral Shared.resx is the English resource, never Arabic.
$resourceValues = @{}
foreach ($culture in 'en', 'ar', 'fr', 'de') { $resourceValues[$culture] = @{} }
$resourceOrder = @(
    @{ File = 'Shared.en.resx'; Culture = 'en' },
    @{ File = 'Shared.resx'; Culture = 'en' },
    @{ File = 'Shared.ar.resx'; Culture = 'ar' },
    @{ File = 'Shared.fr.resx'; Culture = 'fr' },
    @{ File = 'Shared.de.resx'; Culture = 'de' }
)
foreach ($item in $resourceOrder) {
    [xml]$doc = Get-Content -Raw -Encoding UTF8 (Join-Path $resourceDir $item.File)
    foreach ($data in $doc.root.data) {
        $key = [string]$data.name
        $value = [string]$data.value
        if ([string]::IsNullOrWhiteSpace($key) -or [string]::IsNullOrWhiteSpace($value) -or $key.Length -gt 200 -or $value.Length -gt 4000) { continue }
        if (-not $resourceValues[$item.Culture].ContainsKey($key)) { $resourceValues[$item.Culture][$key] = $value }
        if (-not $discovered.ContainsKey($key)) { $discovered[$key] = @{ Category = 'Shared'; SourceGroup = "Resources/$($item.File)" } }
    }
}

# Prepare idempotent bulk inserts. Existing administrator-edited translations are never overwritten.
$entryTable = [System.Data.DataTable]::new()
[void]$entryTable.Columns.Add('Key', [string]); [void]$entryTable.Columns.Add('Category', [string])
[void]$entryTable.Columns.Add('SourceGroup', [string]); [void]$entryTable.Columns.Add('Description', [string])
[void]$entryTable.Columns.Add('IsArchived', [bool]); [void]$entryTable.Columns.Add('UpdatedAtUtc', [datetime])
[void]$entryTable.Columns.Add('UpdatedBy', [string])
foreach ($key in $discovered.Keys) {
    $row = $entryTable.NewRow(); $row.Key = $key; $row.Category = $discovered[$key].Category
    $row.SourceGroup = $discovered[$key].SourceGroup; $row.Description = [DBNull]::Value
    $row.IsArchived = $false; $row.UpdatedAtUtc = [DateTime]::UtcNow; $row.UpdatedBy = $actor
    [void]$entryTable.Rows.Add($row)
}
$valueTable = [System.Data.DataTable]::new()
[void]$valueTable.Columns.Add('Key', [string]); [void]$valueTable.Columns.Add('CultureCode', [string])
[void]$valueTable.Columns.Add('Value', [string]); [void]$valueTable.Columns.Add('UpdatedAtUtc', [datetime])
[void]$valueTable.Columns.Add('UpdatedBy', [string])
foreach ($culture in 'ar', 'en', 'fr', 'de') {
    foreach ($key in $resourceValues[$culture].Keys) {
        $row = $valueTable.NewRow(); $row.Key = $key; $row.CultureCode = $culture
        $row.Value = $resourceValues[$culture][$key]; $row.UpdatedAtUtc = [DateTime]::UtcNow; $row.UpdatedBy = $actor
        [void]$valueTable.Rows.Add($row)
    }
}
Write-Output ("Discovered keys={0}; resource translations={1}" -f $discovered.Count, $valueTable.Rows.Count)

$qaDatabases = @('BuildingManagement_RestoreTest', 'BuildingManagement_DeepQA_20261120', 'BM_QA_MFA_20261121')
foreach ($database in $qaDatabases) {
    $connectionString = "Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=$database;Integrated Security=True;TrustServerCertificate=True"
    $connection = [System.Data.SqlClient.SqlConnection]::new($connectionString)
    $transaction = $null
    try {
        $connection.Open()
        $transaction = $connection.BeginTransaction()
        $command = $connection.CreateCommand(); $command.Transaction = $transaction
        $command.CommandText = @'
IF OBJECT_ID('dbo.Languages','U') IS NULL OR OBJECT_ID('dbo.TranslationEntries','U') IS NULL OR OBJECT_ID('dbo.TranslationValues','U') IS NULL
    THROW 51000, 'Localization schema is not installed in this QA database.', 1;
IF (SELECT COUNT(*) FROM dbo.Languages WHERE CultureCode IN ('ar','en','fr','de') AND IsEnabled=1) <> 4
    THROW 51001, 'All four supported languages must be enabled before seeding.', 1;
CREATE TABLE #Entries ([Key] nvarchar(200) NOT NULL, Category nvarchar(40) NOT NULL, SourceGroup nvarchar(160) NOT NULL, Description nvarchar(500) NULL, IsArchived bit NOT NULL, UpdatedAtUtc datetime2 NOT NULL, UpdatedBy nvarchar(128) NULL);
CREATE TABLE #Values ([Key] nvarchar(200) NOT NULL, CultureCode nvarchar(20) NOT NULL, Value nvarchar(4000) NOT NULL, UpdatedAtUtc datetime2 NOT NULL, UpdatedBy nvarchar(128) NULL);
'@
        [void]$command.ExecuteNonQuery()
        $bulkEntries = [System.Data.SqlClient.SqlBulkCopy]::new($connection, [System.Data.SqlClient.SqlBulkCopyOptions]::Default, $transaction)
        $bulkEntries.DestinationTableName = '#Entries'
        foreach ($column in $entryTable.Columns) { [void]$bulkEntries.ColumnMappings.Add($column.ColumnName, $column.ColumnName) }
        $bulkEntries.WriteToServer($entryTable); $bulkEntries.Close()
        $bulkValues = [System.Data.SqlClient.SqlBulkCopy]::new($connection, [System.Data.SqlClient.SqlBulkCopyOptions]::Default, $transaction)
        $bulkValues.DestinationTableName = '#Values'
        foreach ($column in $valueTable.Columns) { [void]$bulkValues.ColumnMappings.Add($column.ColumnName, $column.ColumnName) }
        $bulkValues.WriteToServer($valueTable); $bulkValues.Close()
        $command.CommandText = @'
INSERT INTO dbo.TranslationEntries ([Key],Category,SourceGroup,Description,IsArchived,UpdatedAtUtc,UpdatedBy)
SELECT s.[Key],s.Category,s.SourceGroup,s.Description,s.IsArchived,s.UpdatedAtUtc,s.UpdatedBy
FROM #Entries s
WHERE NOT EXISTS (SELECT 1 FROM dbo.TranslationEntries t WHERE t.[Key]=s.[Key]);
INSERT INTO dbo.TranslationValues ([Key],CultureCode,Value,UpdatedAtUtc,UpdatedBy)
SELECT s.[Key],s.CultureCode,s.Value,s.UpdatedAtUtc,s.UpdatedBy
FROM #Values s
WHERE NOT EXISTS (SELECT 1 FROM dbo.TranslationValues t WHERE t.[Key]=s.[Key] AND t.CultureCode=s.CultureCode);
SELECT (SELECT COUNT(*) FROM dbo.TranslationEntries) AS EntryCount,
       (SELECT COUNT(*) FROM dbo.TranslationValues) AS TranslationCount;
'@
        $reader = $command.ExecuteReader()
        $entryCount = 0; $translationCount = 0
        if ($reader.Read()) { $entryCount = $reader.GetInt32(0); $translationCount = $reader.GetInt32(1) }
        $reader.Close()
        $transaction.Commit()
        Write-Output ("{0}: entries={1}; translations={2}" -f $database, $entryCount, $translationCount)
    }
    catch {
        if ($null -ne $transaction) { $transaction.Rollback() }
        throw
    }
    finally {
        if ($null -ne $transaction) { $transaction.Dispose() }
        $connection.Dispose()
    }
}
