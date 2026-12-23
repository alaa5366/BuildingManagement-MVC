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
Subscription_And_Billing|Subscription and billing|الاشتراك والفوترة|Abonnement et facturation|Abonnement und Abrechnung
Current_Subscription|Current subscription|الاشتراك الحالي|Abonnement actuel|Aktuelles Abonnement
Submit_Manual_Payment|Submit a manual payment|إرسال دفعة يدوية|Soumettre un paiement manuel|Manuelle Zahlung einreichen
Payment_Amount_Currency_Approval|The amount and currency are calculated from the selected plan. Uploading proof submits a request only; the subscription and license change only after platform approval.|يُحتسب المبلغ والعملة وفق الخطة المختارة. رفع الإثبات يرسل طلبًا فقط؛ ولا يتغير الاشتراك أو الترخيص إلا بعد موافقة المنصة.|Le montant et la devise sont calculés selon le forfait choisi. Le dépôt du justificatif soumet une demande uniquement ; l’abonnement et la licence ne changent qu’après approbation de la plateforme.|Betrag und Währung werden anhand des gewählten Tarifs berechnet. Der Nachweis übermittelt nur einen Antrag; Abonnement und Lizenz ändern sich erst nach Genehmigung durch die Plattform.
Billing_Cycle|Billing cycle|دورة الفوترة|Cycle de facturation|Abrechnungszeitraum
Payment_Method|Payment method|طريقة الدفع|Mode de paiement|Zahlungsmethode
Bank_Transfer|Bank transfer|تحويل بنكي|Virement bancaire|Banküberweisung
Cash|Cash|نقدًا|Espèces|Barzahlung
Wallet|Wallet|محفظة|Portefeuille|Wallet
Other|Other|أخرى|Autre|Sonstiges
Transfer_Receipt_Reference|Transfer / receipt reference (optional)|مرجع التحويل / الإيصال (اختياري)|Référence du virement / reçu (facultatif)|Überweisungs-/Belegreferenz (optional)
Payment_Proof_File|Payment proof (PDF, PNG or JPEG; maximum 10 MB)|إثبات الدفع (PDF أو PNG أو JPEG؛ بحد أقصى 10 ميجابايت)|Justificatif de paiement (PDF, PNG ou JPEG ; 10 Mo maximum)|Zahlungsnachweis (PDF, PNG oder JPEG; maximal 10 MB)
Private_File_Storage|Files are stored privately outside the public website directory.|تُخزّن الملفات بشكل خاص خارج مجلد الموقع العام.|Les fichiers sont stockés de manière privée hors du répertoire public du site.|Dateien werden privat außerhalb des öffentlichen Website-Verzeichnisses gespeichert.
Submit_Payment_For_Review|Submit payment for review|إرسال الدفعة للمراجعة|Soumettre le paiement pour examen|Zahlung zur Prüfung einreichen
Start_New_Subscription|Start a new subscription|بدء اشتراك جديد|Démarrer un nouvel abonnement|Neues Abonnement starten
Choose_Active_Plan_Billing|Choose an active plan and billing cycle. The new subscription remains read-only until you submit payment proof and the platform team approves it. Previous subscription and payment history are preserved.|اختر خطة نشطة ودورة فوترة. يظل الاشتراك الجديد للقراءة فقط حتى ترسل إثبات الدفع وتعتمده إدارة المنصة. يظل سجل الاشتراكات والمدفوعات السابقة محفوظًا.|Choisissez un forfait actif et un cycle de facturation. Le nouvel abonnement reste en lecture seule jusqu’au dépôt du justificatif et à son approbation par la plateforme. L’historique précédent est conservé.|Wählen Sie einen aktiven Tarif und Abrechnungszeitraum. Das neue Abonnement bleibt schreibgeschützt, bis Sie einen Zahlungsnachweis einreichen und die Plattform ihn genehmigt. Der bisherige Verlauf bleibt erhalten.
Create_Replacement_Subscription|Create replacement subscription|إنشاء اشتراك بديل|Créer un abonnement de remplacement|Ersatzabonnement erstellen
No_Active_Plans|No active plans are currently available. Contact the platform team.|لا توجد خطط نشطة متاحة حاليًا. تواصل مع إدارة المنصة.|Aucun forfait actif n’est disponible actuellement. Contactez l’équipe de la plateforme.|Derzeit sind keine aktiven Tarife verfügbar. Wenden Sie sich an das Plattformteam.
Billing_Read_Only_Role|Your tenant role is read-only for billing. Only the Owner or Billing Manager can submit payment requests.|دورك داخل العميل يسمح بالقراءة فقط في الفوترة. يمكن للمالك أو مدير الفوترة فقط إرسال طلبات الدفع.|Votre rôle dans l’espace client est en lecture seule pour la facturation. Seul le propriétaire ou le responsable de facturation peut soumettre des demandes de paiement.|Ihre Mandantenrolle ist für die Abrechnung schreibgeschützt. Nur Eigentümer oder Abrechnungsmanager können Zahlungsanträge einreichen.
Payment_History|Payment history|سجل المدفوعات|Historique des paiements|Zahlungsverlauf
Payment_Requests_Empty|No payment requests yet.|لا توجد طلبات دفع حتى الآن.|Aucune demande de paiement pour le moment.|Noch keine Zahlungsanträge.
Payment_Proof_Review|Proof / review|الإثبات / المراجعة|Justificatif / examen|Nachweis / Prüfung
Receipt|Receipt|الإيصال|Reçu|Beleg
Save_Recovery_Codes|Save your recovery codes|احفظ رموز الاسترداد|Enregistrez vos codes de récupération|Speichern Sie Ihre Wiederherstellungscodes
Recovery_Codes_One_Time_Warning|These codes are shown only once. Store them somewhere safe. Each code can be used one time.|تظهر هذه الرموز مرة واحدة فقط. احتفظ بها في مكان آمن. يمكن استخدام كل رمز مرة واحدة.|Ces codes ne sont affichés qu’une seule fois. Conservez-les en lieu sûr. Chaque code ne peut être utilisé qu’une fois.|Diese Codes werden nur einmal angezeigt. Bewahren Sie sie sicher auf. Jeder Code kann nur einmal verwendet werden.
Done|Done|تم|Terminé|Fertig
Verify_Identity_Complete_Signin|Verify your identity to complete sign-in|تحقق من هويتك لإكمال تسجيل الدخول|Vérifiez votre identité pour terminer la connexion|Bestätigen Sie Ihre Identität, um die Anmeldung abzuschließen
Two_Step_Verification|Two-step verification|التحقق بخطوتين|Vérification en deux étapes|Zwei-Schritt-Verifizierung
Password_Accepted_Enter_Code|Your password was accepted. Enter the code from your authenticator app, or use a recovery code.|تم قبول كلمة المرور. أدخل الرمز من تطبيق المصادقة أو استخدم رمز استرداد.|Votre mot de passe a été accepté. Saisissez le code de votre application d’authentification ou utilisez un code de récupération.|Ihr Passwort wurde akzeptiert. Geben Sie den Code Ihrer Authentifizierungs-App oder einen Wiederherstellungscode ein.
Authenticator_Or_Recovery_Code|Authenticator or recovery code|رمز تطبيق المصادقة أو رمز الاسترداد|Code d’authentification ou de récupération|Authentifizierungs- oder Wiederherstellungscode
Six_Digit_Or_Recovery_Help|Enter your current six-digit code or one unused recovery code.|أدخل الرمز الحالي المكوّن من ستة أرقام أو رمز استرداد لم يُستخدم.|Saisissez votre code actuel à six chiffres ou un code de récupération non utilisé.|Geben Sie Ihren aktuellen sechsstelligen Code oder einen unbenutzten Wiederherstellungscode ein.
Verify_And_Sign_In|Verify and sign in|تحقق وتسجيل الدخول|Vérifier et se connecter|Bestätigen und anmelden
Back_To_Sign_In|Back to sign in|العودة إلى تسجيل الدخول|Retour à la connexion|Zurück zur Anmeldung
After_Sign_In_Choose_Context|After sign-in, choose an active role and the building or apartment you want to access.|بعد تسجيل الدخول، اختر دورًا نشطًا والعمارة أو الشقة التي تريد الوصول إليها.|Après la connexion, choisissez un rôle actif ainsi que l’immeuble ou l’appartement auquel vous souhaitez accéder.|Wählen Sie nach der Anmeldung eine aktive Rolle sowie das Gebäude oder die Wohnung aus, auf die Sie zugreifen möchten.
Application_System_Health|System Health|سلامة النظام|État du système|Systemzustand
Live_Readiness_Process_Status|Live readiness checks and application process status.|فحوصات الجاهزية المباشرة وحالة تشغيل التطبيق.|Contrôles de disponibilité en direct et état du processus de l’application.|Live-Bereitschaftsprüfungen und Status des Anwendungsprozesses.
Administrative_Sanitized_Health|Administrative view · sanitized health data|عرض إداري · بيانات صحة النظام منقحة|Vue administrative · données de santé assainies|Administrationsansicht · bereinigte Zustandsdaten
Overall_Status|Overall status|الحالة العامة|État général|Gesamtstatus
Health_Check_Duration|Health check duration|مدة فحص الصحة|Durée du contrôle d’état|Dauer der Zustandsprüfung
Latest_Check_Execution|Latest check execution|تنفيذ آخر فحص|Dernière exécution du contrôle|Letzte Prüfausführung
Healthy_Checks|Healthy checks|الفحوصات السليمة|Contrôles sains|Erfolgreiche Prüfungen
Registered_Checks_Passing|Registered checks passing|الفحوصات المسجلة الناجحة|Contrôles enregistrés réussis|Registrierte Prüfungen erfolgreich
Degraded_Checks|Degraded checks|فحوصات متدهورة|Contrôles dégradés|Beeinträchtigte Prüfungen
Unhealthy_Checks|Unhealthy checks|فحوصات غير سليمة|Contrôles défaillants|Fehlerhafte Prüfungen
Checks_Require_Attention|Checks requiring attention|فحوصات تتطلب الانتباه|Contrôles nécessitant une attention|Prüfungen erfordern Aufmerksamkeit
Registered_Health_Checks|Registered health checks|فحوصات الصحة المسجلة|Contrôles d’état enregistrés|Registrierte Zustandsprüfungen
Health_Checks_Only_Safe_Data|Only check names, status, duration and tags are shown. Exception details are never exposed.|يتم عرض أسماء الفحوصات وحالتها ومدتها ووسومها فقط. لا يتم كشف تفاصيل الاستثناءات.|Seuls les noms, états, durées et balises des contrôles sont affichés. Les détails des exceptions ne sont jamais exposés.|Es werden nur Namen, Status, Dauer und Tags der Prüfungen angezeigt. Ausnahmedetails werden niemals offengelegt.
Refresh|Refresh|تحديث|Actualiser|Aktualisieren
No_Health_Checks_Registered|No health checks are registered.|لا توجد فحوصات صحة مسجلة.|Aucun contrôle d’état n’est enregistré.|Keine Zustandsprüfungen registriert.
Application_Process|Application process|عملية التطبيق|Processus de l’application|Anwendungsprozess
Process_Started_UTC|Process started (UTC)|بدء العملية (UTC)|Démarrage du processus (UTC)|Prozessstart (UTC)
Process_Uptime|Process uptime|مدة تشغيل العملية|Durée de fonctionnement du processus|Prozesslaufzeit
Last_Health_Check_UTC|Last health check (UTC)|آخر فحص صحة (UTC)|Dernier contrôle d’état (UTC)|Letzte Zustandsprüfung (UTC)
Working_Set|Working set|الذاكرة المستخدمة|Ensemble de travail|Arbeitsspeicherbelegung
Private_Memory|Private memory|الذاكرة الخاصة|Mémoire privée|Privater Speicher
Managed_Heap|Managed heap|كومة الذاكرة المُدارة|Tas managé|Verwalteter Heap
Threads|Threads|المسارات|Threads|Threads
Handles|Handles|المقابض|Handles|Handles
Observability_Sections|Observability sections|أقسام المراقبة|Sections d’observabilité|Beobachtungsbereiche
Runtime_Events|Runtime events|أحداث التشغيل|Événements d’exécution|Laufzeitereignisse
Business_Activity|Business activity|نشاط الأعمال|Activité métier|Geschäftsaktivität
Readiness_Checks|Readiness checks|فحوصات الجاهزية|Contrôles de disponibilité|Bereitschaftsprüfungen
Audit_Role_Scoped_Read_Only|Role-scoped, read-only audit events|أحداث مراجعة للقراءة فقط وفق نطاق الدور|Événements d’audit en lecture seule selon le rôle|Rollenbezogene Audit-Ereignisse, schreibgeschützt
Matching_Events|Matching events|الأحداث المطابقة|Événements correspondants|Übereinstimmende Ereignisse
All_Filtered_Records|All filtered records|كل السجلات المطابقة للتصفية|Tous les enregistrements filtrés|Alle gefilterten Datensätze
Visible_Page_Only|Visible page only|الصفحة المعروضة فقط|Page visible uniquement|Nur sichtbare Seite
Errors_Critical|Errors / Critical|أخطاء / حرجة|Erreurs / critiques|Fehler / kritisch
Time_Range|Time range|النطاق الزمني|Plage temporelle|Zeitraum
Last_7_Days|Last 7 days|آخر 7 أيام|7 derniers jours|Letzte 7 Tage
Last_30_Days|Last 30 days|آخر 30 يومًا|30 derniers jours|Letzte 30 Tage
Discover|Discover|استكشاف|Découvrir|Entdecken
Correlation_ID|Correlation ID|معرّف الترابط|ID de corrélation|Korrelations-ID
Trace_Correlation_ID|Trace / correlation ID|معرّف التتبع / الترابط|ID de trace / corrélation|Trace-/Korrelations-ID
Immutable_Business_Events|Immutable business events · newest first|أحداث أعمال غير قابلة للتعديل · الأحدث أولًا|Événements métier immuables · du plus récent au plus ancien|Unveränderliche Geschäftsereignisse · neueste zuerst
Event_Stream|Event stream|تدفق الأحداث|Flux d’événements|Ereignisstrom
Adjust_Filters_Discover_Audit|Adjust the filters to discover audit events.|عدّل عوامل التصفية لاستكشاف أحداث المراجعة.|Ajustez les filtres pour explorer les événements d’audit.|Passen Sie die Filter an, um Audit-Ereignisse zu finden.
Filter_By_Correlation_ID|Filter by correlation ID|تصفية حسب معرّف الترابط|Filtrer par ID de corrélation|Nach Korrelations-ID filtern
Receipt_Attached|Receipt attached|الإيصال مرفق|Reçu joint|Beleg angehängt
Tenant_Details|Tenant details|تفاصيل العميل|Détails du client|Mandantendetails
SaaS_Platform|SaaS platform|منصة SaaS|Plateforme SaaS|SaaS-Plattform
Tenant_Portfolio_Subscriptions_Trials|Tenant portfolio, subscriptions and trial status|محفظة العملاء والاشتراكات وحالة التجربة|Portefeuille clients, abonnements et état des essais|Mandantenportfolio, Abonnements und Teststatus
Platform_Tenant_Access_Control|Platform tenant access control|التحكم في وصول العميل من المنصة|Contrôle d’accès du client par la plateforme|Mandantenzugriff durch die Plattform
Tenant_Suspension_Explanation|Suspension blocks tenant access. Reactivation restores access subject to the subscription and license state. No buildings, memberships, financial records or files are deleted.|يؤدي الإيقاف إلى منع وصول العميل. وتعيد إعادة التنشيط الوصول وفق حالة الاشتراك والترخيص. لا يتم حذف المباني أو العضويات أو السجلات المالية أو الملفات.|La suspension bloque l’accès du client. La réactivation rétablit l’accès selon l’état de l’abonnement et de la licence. Aucun immeuble, membre, document financier ou fichier n’est supprimé.|Eine Sperrung blockiert den Mandantenzugriff. Die Reaktivierung stellt den Zugriff entsprechend Abonnement- und Lizenzstatus wieder her. Gebäude, Mitgliedschaften, Finanzdaten oder Dateien werden nicht gelöscht.
Reason_Required_10_500|Reason (required, 10 to 500 characters)|السبب (مطلوب، من 10 إلى 500 حرف)|Motif (obligatoire, de 10 à 500 caractères)|Begründung (erforderlich, 10 bis 500 Zeichen)
Suspend_Tenant|Suspend tenant|إيقاف العميل|Suspendre le client|Mandant sperren
Reactivate_Tenant|Reactivate tenant|إعادة تنشيط العميل|Réactiver le client|Mandant reaktivieren
Assigned_Buildings|Assigned buildings|المباني المخصصة|Immeubles attribués|Zugewiesene Gebäude
No_Buildings_Assigned|No buildings assigned.|لا توجد مبانٍ مخصصة.|Aucun immeuble attribué.|Keine Gebäude zugewiesen.
Subscriptions|Subscriptions|الاشتراكات|Abonnements|Abonnements
No_Subscription_Records|No subscription records.|لا توجد سجلات اشتراك.|Aucun enregistrement d’abonnement.|Keine Abonnementdatensätze.
Tenant_Memberships|Tenant memberships|عضويات العميل|Adhésions du client|Mandantenmitgliedschaften
Tenant_Roles_Separate_Building|Tenant roles are separate from BuildingAdmin and Resident roles. Adding or changing a tenant membership never changes existing building or apartment permissions.|أدوار العميل منفصلة عن أدوار مدير العمارة والساكن. إضافة عضوية عميل أو تغييرها لا يغيّر صلاحيات المباني أو الشقق الحالية.|Les rôles du client sont distincts des rôles administrateur d’immeuble et résident. L’ajout ou la modification d’une adhésion ne change jamais les autorisations existantes des immeubles ou appartements.|Mandantenrollen sind von Gebäudeadministrator- und Bewohnerrollen getrennt. Das Hinzufügen oder Ändern einer Mitgliedschaft verändert niemals bestehende Gebäude- oder Wohnungsberechtigungen.
Existing_Canonical_Account|Existing canonical account|الحساب الأساسي الموجود|Compte canonique existant|Vorhandenes kanonisches Konto
Select_Eligible_Account|Select an eligible account|اختر حسابًا مؤهلًا|Sélectionnez un compte éligible|Geeignetes Konto auswählen
Tenant_Role|Tenant role|دور العميل|Rôle du client|Mandantenrolle
Add_Reactivate_Member|Add / reactivate member|إضافة / إعادة تنشيط عضو|Ajouter / réactiver un membre|Mitglied hinzufügen / reaktivieren
No_Tenant_Memberships|No tenant memberships.|لا توجد عضويات للعميل.|Aucune adhésion au client.|Keine Mandantenmitgliedschaften.
Billing_Plan_Label|Plan|الخطة|Forfait|Tarif
Billing_Current_Cycle|Current billing cycle|دورة الفوترة الحالية|Cycle de facturation actuel|Aktueller Abrechnungszeitraum
Billing_Current_Price_Snapshot|Current price snapshot|نسخة السعر الحالية|Instantané du prix actuel|Aktueller Preisstand
Billing_Period_Start_UTC|Period starts (UTC)|بداية الفترة (UTC)|Début de période (UTC)|Periodenbeginn (UTC)
Billing_Period_End_UTC|Period ends (UTC)|نهاية الفترة (UTC)|Fin de période (UTC)|Periodenende (UTC)
Billing_Trial_End_UTC|Trial ends (UTC)|انتهاء الفترة التجريبية (UTC)|Fin de l’essai (UTC)|Ende der Testphase (UTC)
Billing_Monthly|Monthly|شهري|Mensuel|Monatlich
Billing_Annual|Annual|سنوي|Annuel|Jährlich
Billing_Submitted_UTC|Submitted (UTC)|تاريخ الإرسال (UTC)|Soumis le (UTC)|Eingereicht (UTC)
Billing_Amount|Amount|المبلغ|Montant|Betrag
Billing_Cycle_Short|Cycle|الدورة|Cycle|Zeitraum
Billing_Method|Method|الطريقة|Mode|Methode
Billing_Reference|Reference|المرجع|Référence|Referenz
Billing_Status|Status|الحالة|État|Status
Platform_Member|Member|العضو|Membre|Mitglied
Platform_Contact|Contact|بيانات الاتصال|Contact|Kontakt
Platform_Joined_Created_UTC|Joined / created (UTC)|الانضمام / الإنشاء (UTC)|Inscription / création (UTC)|Beitritt / erstellt (UTC)
Platform_Actions|Actions|الإجراءات|Actions|Aktionen
Audit_Time|TIME|الوقت|HEURE|ZEIT
Audit_Severity|SEVERITY|الخطورة|GRAVITÉ|SCHWEREGRAD
Audit_Event_Action|EVENT / ACTION|الحدث / الإجراء|ÉVÉNEMENT / ACTION|EREIGNIS / AKTION
Audit_Actor|ACTOR|المنفذ|ACTEUR|AKTEUR
Audit_Scope|SCOPE|النطاق|PÉRIMÈTRE|BEREICH
Audit_Correlation|CORRELATION|الترابط|CORRÉLATION|KORRELATION
Audit_Details|DETAILS|التفاصيل|DÉTAILS|DETAILS
Audit_Time_Local|LOCAL|محلي|LOCAL|LOKAL
Health_Check|CHECK|الفحص|CONTRÔLE|PRÜFUNG
Health_Status|STATUS|الحالة|ÉTAT|STATUS
Health_Duration|DURATION|المدة|DURÉE|DAUER
Health_Tags|TAGS|الوسوم|BALISES|TAGS
Audit_Trail|Audit Trail|سجل المراجعة|Piste d'audit|Audit-Protokoll
Logs_Average_Response|Average response|متوسط زمن الاستجابة|Temps de réponse moyen|Durchschnittliche Antwortzeit
Logs_Http_Requests_This_Page|HTTP requests on this page|طلبات HTTP في هذه الصفحة|Requêtes HTTP sur cette page|HTTP-Anfragen auf dieser Seite
Logs_P95_Visible_Requests|95th percentile of visible requests|المئين 95 لزمن استجابة الطلبات المعروضة|95e centile des temps de réponse visibles|95. Perzentil der sichtbaren Antwortzeiten
Logs_Slow_Requests|Slow requests|الطلبات البطيئة|Requêtes lentes|Langsame Anfragen
Logs_Current_Page_Only|current page only|في الصفحة الحالية فقط|page actuelle uniquement|nur aktuelle Seite
Logs_Export_Current_Page_Csv|Export current page CSV|تصدير CSV للصفحة الحالية|Exporter la page actuelle en CSV|Aktuelle Seite als CSV exportieren
Logs_Component_Type|Component type|نوع المكوّن|Type de composant|Komponententyp
Logs_All_Components|All components|كل المكونات|Tous les composants|Alle Komponenten
Logs_Other_Unknown|Other / unknown|أخرى / غير محدد|Autre / inconnu|Sonstiges / unbekannt
Logs_SourceContext_Classification|Classified from recorded SourceContext; events without clear source metadata appear under Other.|يُصنّف حسب SourceContext المسجل؛ وتظهر الأحداث التي لا تحتوي على بيانات مصدر واضحة ضمن أخرى.|Classé selon le SourceContext enregistré ; les événements sans métadonnées de source claires apparaissent sous Autre.|Anhand des aufgezeichneten SourceContext klassifiziert; Ereignisse ohne eindeutige Quellmetadaten erscheinen unter Sonstiges.
Logs_Http_Status|HTTP status|حالة HTTP|Statut HTTP|HTTP-Status
Logs_All_Statuses|All statuses|كل الحالات|Tous les statuts|Alle Statuswerte
Logs_Min_Duration|Min duration (ms)|الحد الأدنى للمدة (ms)|Durée minimale (ms)|Mindestdauer (ms)
Logs_Max_Duration|Max duration (ms)|الحد الأقصى للمدة (ms)|Durée maximale (ms)|Höchstdauer (ms)
Logs_Time_Range|Time range|النطاق الزمني|Plage temporelle|Zeitraum
Logs_Today_Yesterday|Today & yesterday|اليوم والأمس|Aujourd’hui et hier|Heute und gestern
Logs_Correlation_Placeholder|Correlation ID|معرّف الترابط|ID de corrélation|Korrelations-ID
Logs_P95_Response_Time|P95 response time|زمن الاستجابة عند المئين 95|Temps de réponse au 95e centile|Antwortzeit beim 95. Perzentil
Logs_Quick_Time_Ranges|Quick time ranges|نطاقات زمنية سريعة|Plages temporelles rapides|Schnelle Zeiträume
Logs_Http_Duration|HTTP / Duration|HTTP / المدة|HTTP / Durée|HTTP / Dauer
Logs_Filter_By_This_Source|Filter by this source|تصفية حسب هذا المصدر|Filtrer par cette source|Nach dieser Quelle filtern
Logs_Component_Controller|Controller|وحدة التحكم|Contrôleur|Controller
Logs_Component_Service|Service|الخدمة|Service|Dienst
Logs_Component_View|View|واجهة العرض|Vue|Ansicht
Logs_Component_Middleware|Middleware|الوسيط البرمجي|Intergiciel|Middleware
Logs_Component_Repository|Repository / Data|مستودع البيانات|Dépôt / données|Repository / Daten
Logs_Component_Database|Database|قاعدة البيانات|Base de données|Datenbank
Logs_Component_Background_Job|Background Job|مهمة خلفية|Tâche en arrière-plan|Hintergrundaufgabe
Logs_Component_External_Dependency|External Dependency|اعتماد خارجي|Dépendance externe|Externe Abhängigkeit
Choose_Workspace|Choose workspace|اختيار مساحة العمل|Choisir un espace de travail|Arbeitsbereich auswählen
Secure_Workspace|SECURE WORKSPACE|مساحة عمل آمنة|ESPACE DE TRAVAIL SÉCURISÉ|SICHERER ARBEITSBEREICH
Welcome_User|Welcome|أهلاً|Bienvenue|Willkommen
Identity_Verified_Select_Workspace|Your identity has been verified. Choose the workspace you want to continue to.|تم التحقق من هويتك. اختر مساحة العمل التي تريد المتابعة إليها.|Votre identité a été vérifiée. Choisissez l’espace de travail pour continuer.|Ihre Identität wurde bestätigt. Wählen Sie den Arbeitsbereich, in dem Sie fortfahren möchten.
Pin_Change_Required_After_Context|Your PIN has been verified. After you choose a building or apartment, you will be asked to set a new PIN before entering.|تم التحقق من رقمك السري. بعد اختيار العمارة أو الشقة، سيُطلب منك تعيين رقم سري جديد قبل الدخول.|Votre code PIN a été vérifié. Après avoir choisi un immeuble ou un appartement, vous devrez définir un nouveau code PIN avant d’entrer.|Ihre PIN wurde bestätigt. Nachdem Sie ein Gebäude oder eine Wohnung ausgewählt haben, müssen Sie vor dem Zugriff eine neue PIN festlegen.
Resident_Account|Resident account|حساب الساكن|Compte résident|Bewohnerkonto
Choose_Apartment_To_Access|Choose the apartment you want to access|اختر الشقة التي تريد الدخول إليها|Choisissez l’appartement auquel vous souhaitez accéder|Wählen Sie die Wohnung aus, auf die Sie zugreifen möchten
Apartments_Label|apartments|شقق|appartements|Wohnungen
Building_Administration|Building administration|إدارة العمارات|Administration des immeubles|Gebäudeverwaltung
Building_Admin_Workspaces_Separate|Each building has its own administration workspace and independent permissions.|لكل عمارة مساحة إدارة وصلاحيات مستقلة.|Chaque immeuble dispose de son propre espace d’administration et de permissions indépendantes.|Jedes Gebäude verfügt über einen eigenen Verwaltungsbereich mit unabhängigen Berechtigungen.
Buildings_Label|buildings|عمارات|immeubles|Gebäude
Workspace_Selection_Valid_5_Minutes|Selection remains valid for 5 minutes|يظل الاختيار صالحًا لمدة 5 دقائق|La sélection reste valable pendant 5 minutes|Die Auswahl ist 5 Minuten gültig
Return_To_Sign_In|Return to sign in|العودة لتسجيل الدخول|Retour à la connexion|Zurück zur Anmeldung
Settings_Manage_Identity_Security_Preferences|Manage your identity, account security and personal preferences|إدارة هويتك وأمان حسابك وتفضيلاتك الشخصية|Gérez votre identité, la sécurité de votre compte et vos préférences personnelles|Verwalten Sie Ihre Identität, Kontosicherheit und persönlichen Einstellungen
Settings_Profile_Photo_Alt|Profile photo|الصورة الشخصية|Photo de profil|Profilfoto
Settings_Pin_Change_Required|PIN change required|يلزم تغيير رقم PIN|Changement du code PIN requis|PIN-Änderung erforderlich
Settings_Personal_Identity|Personal identity|البيانات الشخصية|Identité personnelle|Persönliche Identität
Settings_Display_Name|Display name|اسم العرض|Nom affiché|Anzeigename
Settings_Legal_Name|Legal name|الاسم القانوني|Nom légal|Rechtlicher Name
Settings_Contact_Email|Contact email|بريد التواصل|E-mail de contact|Kontakt-E-Mail
Settings_Contact_Email_Separate_Login|This contact address is separate from your sign-in identifier.|عنوان التواصل هذا منفصل عن معرّف تسجيل الدخول.|Cette adresse de contact est distincte de votre identifiant de connexion.|Diese Kontaktadresse ist von Ihrer Anmeldekennung getrennt.
Settings_Mobile_Number|Mobile number|رقم الهاتف المحمول|Numéro de mobile|Mobilnummer
Settings_Mobile_Change_Mfa_Explanation|Changing the mobile number requires your current PIN; SuperAdmin contact changes require recent MFA verification.|يتطلب تغيير رقم الهاتف إدخال PIN الحالي؛ كما يتطلب تغيير بيانات اتصال مسؤول المنصة تحققًا حديثًا بالمصادقة متعددة العوامل.|La modification du numéro mobile nécessite votre code PIN actuel ; les changements de coordonnées du SuperAdmin nécessitent une vérification MFA récente.|Zum Ändern der Mobilnummer ist Ihre aktuelle PIN erforderlich; Kontaktänderungen des SuperAdmins erfordern eine aktuelle MFA-Prüfung.
Settings_Whatsapp_Number|WhatsApp number|رقم WhatsApp|Numéro WhatsApp|WhatsApp-Nummer
Settings_Profile_Photo_Url|Profile photo URL|رابط الصورة الشخصية|URL de la photo de profil|URL des Profilfotos
Settings_Apartment_Display_Label|Apartment display label|اسم عرض الشقة|Libellé affiché de l’appartement|Anzeigename der Wohnung
Settings_Account_Security_Information|Account and security information|معلومات الحساب والأمان|Informations du compte et de sécurité|Konto- und Sicherheitsinformationen
Settings_Account_Status|Account status|حالة الحساب|État du compte|Kontostatus
Settings_Sign_In_Identifier|Sign-in identifier|معرّف تسجيل الدخول|Identifiant de connexion|Anmeldekennung
Settings_Not_Configured|Not configured|غير مُعد|Non configuré|Nicht konfiguriert
Settings_External_Sign_In_Provider|External sign-in provider|موفر تسجيل الدخول الخارجي|Fournisseur de connexion externe|Externer Anmeldeanbieter
Settings_Not_Linked|Not linked|غير مرتبط|Non associé|Nicht verknüpft
Settings_Pin_Update_Required|PIN update required|يلزم تحديث PIN|Mise à jour du code PIN requise|PIN-Aktualisierung erforderlich
Settings_Yes|Yes|نعم|Oui|Ja
Settings_No|No|لا|Non|Nein
Settings_Account_Created_Utc|Account created (UTC)|تاريخ إنشاء الحساب (UTC)|Compte créé (UTC)|Konto erstellt (UTC)
Settings_Last_Sign_In_Utc|Last sign-in (UTC)|آخر تسجيل دخول (UTC)|Dernière connexion (UTC)|Letzte Anmeldung (UTC)
Settings_No_Sign_In_Recorded|No sign-in recorded|لا يوجد تسجيل دخول مسجل|Aucune connexion enregistrée|Keine Anmeldung aufgezeichnet
Settings_Change_Pin|Change PIN|تغيير PIN|Changer le code PIN|PIN ändern
Settings_Leave_Pin_Empty|Leave all three fields empty if you do not want to change your PIN.|اترك الحقول الثلاثة فارغة إذا لم تكن تريد تغيير PIN.|Laissez les trois champs vides si vous ne souhaitez pas modifier votre code PIN.|Lassen Sie alle drei Felder leer, wenn Sie Ihre PIN nicht ändern möchten.
Settings_Current_Pin|Current PIN|PIN الحالي|Code PIN actuel|Aktuelle PIN
Settings_New_Pin|New PIN|PIN الجديد|Nouveau code PIN|Neue PIN
Settings_Confirm_New_Pin|Confirm new PIN|تأكيد PIN الجديد|Confirmer le nouveau code PIN|Neue PIN bestätigen
Settings_Show|Show|إظهار|Afficher|Anzeigen
Settings_Personal_Preferences|Personal preferences|التفضيلات الشخصية|Préférences personnelles|Persönliche Einstellungen
Settings_Language|Language|اللغة|Langue|Sprache
Settings_Preferred_Payment_Method|Preferred payment method|طريقة الدفع المفضلة|Mode de paiement préféré|Bevorzugte Zahlungsmethode
Settings_Notification_Channels|Notification channels|قنوات الإشعارات|Canaux de notification|Benachrichtigungskanäle
Settings_Email_Channel|Email|البريد الإلكتروني|E-mail|E-Mail
Settings_In_App_Channel|In-app|داخل التطبيق|Dans l’application|In-App
Settings_Cancel|Cancel|إلغاء|Annuler|Abbrechen
Settings_Save_Changes|Save changes|حفظ التغييرات|Enregistrer les modifications|Änderungen speichern
Account_Status_Pending|Pending|قيد الانتظار|En attente|Ausstehend
Account_Status_Active|Active|نشط|Actif|Aktiv
Account_Status_Suspended|Suspended|موقوف|Suspendu|Gesperrt
Account_Status_Closed|Closed|مغلق|Fermé|Geschlossen
Account_Status_Unknown|Unknown|غير معروف|Inconnu|Unbekannt
Pin_Label|PIN|رقم PIN|Code PIN|PIN
Phone_Incorrect_Or_Need_Correction|My phone number is incorrect or needs correction|رقم هاتفي غير صحيح أو يحتاج إلى تصحيح|Mon numéro de téléphone est incorrect ou doit être corrigé|Meine Telefonnummer ist falsch oder muss korrigiert werden
Platform_Payment_Review|Payment review|مراجعة المدفوعات|Examen des paiements|Zahlungsprüfung
Platform_Subscription_Plans|Subscription plans|خطط الاشتراك|Forfaits d’abonnement|Abonnementtarife
Platform_Provision_Tenant|Provision tenant|إنشاء عميل|Créer un client|Mandant einrichten
Platform_Tenant|Tenant|العميل|Client|Mandant
Platform_Status|Status|الحالة|État|Status
Platform_Buildings|Buildings|المباني|Immeubles|Gebäude
Platform_Members|Members|الأعضاء|Membres|Mitglieder
Platform_Plan_Subscription|Plan / subscription|الخطة / الاشتراك|Forfait / abonnement|Tarif / Abonnement
Platform_Trial_Ends_UTC|Trial ends (UTC)|انتهاء الفترة التجريبية (UTC)|Fin de l’essai (UTC)|Ende der Testphase (UTC)
Platform_No_Tenants|No tenants have been provisioned.|لم يتم إنشاء أي عملاء حتى الآن.|Aucun client n’a encore été créé.|Es wurden noch keine Mandanten eingerichtet.
Platform_Details|Details|التفاصيل|Détails|Details
Platform_Commercial_Catalog|Commercial catalog used for new tenant subscriptions|الكتالوج التجاري المستخدم لاشتراكات العملاء الجدد|Catalogue commercial utilisé pour les nouveaux abonnements clients|Für neue Mandantenabonnements verwendeter Tarifkatalog
Platform_Immutable_Plans_Explanation|Plans are immutable versions. Use New version to change pricing, limits or features without rewriting existing subscription history.|الخطط إصدارات ثابتة. استخدم إصدارًا جديدًا لتغيير الأسعار أو الحدود أو المزايا دون تعديل سجل الاشتراكات الحالية.|Les forfaits sont des versions immuables. Créez une nouvelle version pour modifier les prix, limites ou fonctionnalités sans réécrire l’historique des abonnements existants.|Tarife sind unveränderliche Versionen. Verwenden Sie eine neue Version, um Preise, Limits oder Funktionen zu ändern, ohne bestehende Abonnementverläufe umzuschreiben.
Platform_New_Version|New version|إصدار جديد|Nouvelle version|Neue Version
Platform_Tenants|Tenants|العملاء|Clients|Mandanten
Platform_Create_Plan|Create plan|إنشاء خطة|Créer un forfait|Tarif erstellen
Platform_Plan|Plan|الخطة|Forfait|Tarif
Platform_Monthly|Monthly|شهري|Mensuel|Monatlich
Platform_Annual|Annual|سنوي|Annuel|Jährlich
Platform_Limits|Limits|الحدود|Limites|Limits
Platform_Features|Features|المزايا|Fonctionnalités|Funktionen
Platform_Subscriptions|Subscriptions|الاشتراكات|Abonnements|Abonnements
Platform_No_Plans|No plans configured. Create an approved commercial plan before provisioning tenants.|لم يتم إعداد أي خطط. أنشئ خطة تجارية معتمدة قبل إنشاء العملاء.|Aucun forfait n’est configuré. Créez un forfait commercial approuvé avant d’ajouter des clients.|Keine Tarife konfiguriert. Erstellen Sie vor der Einrichtung von Mandanten einen genehmigten Tarif.
Platform_Unlimited|Unlimited|غير محدود|Illimité|Unbegrenzt
Platform_No_Feature_Modules|No feature modules|لا توجد وحدات مزايا|Aucun module fonctionnel|Keine Funktionsmodule
Platform_Active|Active|نشط|Actif|Aktiv
Platform_Inactive|Inactive|غير نشط|Inactif|Inaktiv
Platform_Deactivate|Deactivate|إلغاء التنشيط|Désactiver|Deaktivieren
Platform_Activate|Activate|تنشيط|Activer|Aktivieren
Platform_Create_Plan_Version|Create subscription plan version|إنشاء إصدار لخطة الاشتراك|Créer une version de forfait d’abonnement|Abonnementtarif-Version erstellen
Platform_Create_Plan_Version_Description|This creates a separate plan version for future subscriptions. Existing subscriptions keep their current plan and price snapshot.|ينشئ هذا إصدارًا منفصلًا للاشتراكات المستقبلية. تحتفظ الاشتراكات الحالية بخطتها ونسخة السعر الخاصة بها.|Cette opération crée une version distincte pour les futurs abonnements. Les abonnements existants conservent leur forfait et leur instantané de prix actuels.|Dadurch wird eine separate Tarifversion für künftige Abonnements erstellt. Bestehende Abonnements behalten ihren Tarif und Preisstand.
Platform_Plan_Code|Plan code|رمز الخطة|Code du forfait|Tarifcode
Platform_Display_Name|Display name|اسم العرض|Nom affiché|Anzeigename
Platform_Currency_ISO|Currency (ISO 4217)|العملة (ISO 4217)|Devise (ISO 4217)|Währung (ISO 4217)
Platform_Monthly_Price|Monthly price|السعر الشهري|Prix mensuel|Monatlicher Preis
Platform_Annual_Price|Annual price|السعر السنوي|Prix annuel|Jahrespreis
Platform_Max_Buildings|Maximum buildings (blank = unlimited)|الحد الأقصى للمباني (فارغ = غير محدود)|Nombre maximal d’immeubles (vide = illimité)|Maximale Gebäude (leer = unbegrenzt)
Platform_Max_Users|Maximum users (blank = unlimited)|الحد الأقصى للمستخدمين (فارغ = غير محدود)|Nombre maximal d’utilisateurs (vide = illimité)|Maximale Benutzer (leer = unbegrenzt)
Platform_Display_Order|Display order|ترتيب العرض|Ordre d’affichage|Anzeigereihenfolge
Platform_Included_Features|Included features|المزايا المضمنة|Fonctionnalités incluses|Enthaltene Funktionen
Platform_Feature_Grants_Description|Feature grants are stored with the plan. Features not selected are not included.|تُحفظ صلاحيات المزايا ضمن الخطة. المزايا غير المحددة غير مضمنة.|Les droits aux fonctionnalités sont enregistrés avec le forfait. Les fonctionnalités non sélectionnées ne sont pas incluses.|Funktionsfreigaben werden im Tarif gespeichert. Nicht ausgewählte Funktionen sind nicht enthalten.
Platform_No_Default_Pricing|No default pricing is assumed. Enter the commercial prices approved by the platform owner.|لا يتم افتراض أسعار افتراضية. أدخل الأسعار التجارية التي اعتمدها مالك المنصة.|Aucun tarif par défaut n’est supposé. Saisissez les prix commerciaux approuvés par le propriétaire de la plateforme.|Es werden keine Standardpreise angenommen. Geben Sie die vom Plattforminhaber genehmigten Preise ein.
Platform_Save_New_Plan|Save new plan version|حفظ إصدار الخطة الجديد|Enregistrer la nouvelle version du forfait|Neue Tarifversion speichern
Platform_Cancel|Cancel|إلغاء|Annuler|Abbrechen
Platform_Provision_Tenant_Title|Provision tenant|إنشاء عميل|Créer un client|Mandant einrichten
Platform_Provision_Tenant_Description|Creates the tenant, owner membership, 14-day trial and license in one transaction.|ينشئ العميل وعضوية المالك والفترة التجريبية لمدة 14 يومًا والترخيص في معاملة واحدة.|Crée le client, l’adhésion du propriétaire, l’essai de 14 jours et la licence dans une seule transaction.|Erstellt Mandant, Eigentümermitgliedschaft, 14-tägige Testphase und Lizenz in einer Transaktion.
Platform_Tenant_Key|Tenant key|مفتاح العميل|Clé du client|Mandantenschlüssel
Platform_Customer_Organization|Customer / organization name|اسم العميل / المؤسسة|Nom du client / de l’organisation|Kunden-/Organisationsname
Platform_Existing_Owner_Account|Existing canonical owner account|حساب المالك الأساسي الحالي|Compte propriétaire canonique existant|Vorhandenes kanonisches Eigentümerkonto
Platform_Select_Active_Account|Select an active account|اختر حسابًا نشطًا|Sélectionnez un compte actif|Aktives Konto auswählen
Platform_Subscription_Plan|Subscription plan|خطة الاشتراك|Forfait d’abonnement|Abonnementtarif
Platform_Select_Active_Plan|Select an active plan|اختر خطة نشطة|Sélectionnez un forfait actif|Aktiven Tarif auswählen
Platform_Existing_Buildings_Optional|Existing buildings to assign (optional)|المباني الحالية المراد تخصيصها (اختياري)|Immeubles existants à attribuer (facultatif)|Vorhandene Gebäude zuweisen (optional)
Platform_Unassigned_Buildings_Only|Only currently unassigned buildings are listed. No building is assigned unless explicitly selected.|تظهر المباني غير المخصصة حاليًا فقط. لن يتم تخصيص أي مبنى ما لم يتم اختياره صراحةً.|Seuls les immeubles actuellement non attribués sont listés. Aucun immeuble n’est attribué sans sélection explicite.|Es werden nur derzeit nicht zugewiesene Gebäude angezeigt. Ohne ausdrückliche Auswahl wird kein Gebäude zugewiesen.
Platform_Ownership_Change_Warning|This operation changes ownership of the selected buildings. Verify the customer, owner account and building list before submitting.|تغيّر هذه العملية ملكية المباني المحددة. تحقق من العميل وحساب المالك وقائمة المباني قبل الإرسال.|Cette opération modifie la propriété des immeubles sélectionnés. Vérifiez le client, le compte propriétaire et la liste des immeubles avant de soumettre.|Dieser Vorgang ändert die Zuordnung der ausgewählten Gebäude. Prüfen Sie vor dem Absenden den Mandanten, das Eigentümerkonto und die Gebäudeliste.
Platform_Create_Tenant_Start_Trial|Create tenant and start trial|إنشاء العميل وبدء الفترة التجريبية|Créer le client et démarrer l’essai|Mandant erstellen und Testphase starten
Platform_Payment_Review_Queue|Payment review queue|قائمة مراجعة المدفوعات|File d’examen des paiements|Zahlungsprüfwarteschlange
Platform_Manual_Payment_Review|Manual payment review|مراجعة الدفع اليدوي|Examen des paiements manuels|Manuelle Zahlungsprüfung
Platform_Only_SuperAdmins_Review|Only platform SuperAdmins can approve or reject payments.|يمكن لمسؤولي المنصة الأعلى فقط الموافقة على المدفوعات أو رفضها.|Seuls les SuperAdmins de la plateforme peuvent approuver ou rejeter les paiements.|Nur Plattform-SuperAdmins dürfen Zahlungen genehmigen oder ablehnen.
Platform_No_Payments_Review|No payments are waiting for review.|لا توجد مدفوعات تنتظر المراجعة.|Aucun paiement n’est en attente d’examen.|Keine Zahlungen warten auf Prüfung.
Platform_Review|Review|مراجعة|Examiner|Prüfen
Platform_Review_Manual_Payment|Review manual payment|مراجعة دفعة يدوية|Examiner un paiement manuel|Manuelle Zahlung prüfen
Platform_Review_Payment|Review payment|مراجعة الدفع|Examiner le paiement|Zahlung prüfen
Platform_Payment_Details|Payment details|تفاصيل الدفع|Détails du paiement|Zahlungsdetails
Platform_External_Reference|External reference|المرجع الخارجي|Référence externe|Externe Referenz
Platform_Proof|Proof|الإثبات|Justificatif|Nachweis
Platform_Download_Private_Proof|Download private proof|تنزيل إثبات الدفع الخاص|Télécharger le justificatif privé|Privaten Nachweis herunterladen
Platform_No_Proof_Attached|No proof attached|لا يوجد إثبات مرفق|Aucun justificatif joint|Kein Nachweis angehängt
Platform_Approval_Atomic_Explanation|Approval activates or renews the subscription and license in the same database transaction. Rejection records the decision and leaves both unchanged. Verify the proof and amount before approving.|تؤدي الموافقة إلى تفعيل الاشتراك والترخيص أو تجديدهما في معاملة قاعدة بيانات واحدة. يسجل الرفض القرار دون تغيير أي منهما. تحقق من الإثبات والمبلغ قبل الموافقة.|L’approbation active ou renouvelle l’abonnement et la licence dans la même transaction de base de données. Le rejet enregistre la décision sans modifier ni l’un ni l’autre. Vérifiez le justificatif et le montant avant d’approuver.|Die Genehmigung aktiviert oder verlängert Abonnement und Lizenz in derselben Datenbanktransaktion. Eine Ablehnung protokolliert die Entscheidung, ohne beides zu ändern. Prüfen Sie Nachweis und Betrag vor der Genehmigung.
Platform_Review_Notes_Optional|Review notes (optional)|ملاحظات المراجعة (اختياري)|Notes d’examen (facultatif)|Prüfnotizen (optional)
Platform_Approve_Activate_Renew|Approve and activate / renew|الموافقة والتفعيل / التجديد|Approuver et activer / renouveler|Genehmigen und aktivieren / verlängern
Platform_Reject_Payment|Reject payment|رفض الدفع|Rejeter le paiement|Zahlung ablehnen
Settings_Whatsapp_Api_Integration|WhatsApp API integration|تكامل واجهة WhatsApp البرمجية|Intégration de l’API WhatsApp|WhatsApp-API-Integration
Settings_Api_Token|API token|رمز API|Jeton API|API-Token
Settings_Phone_Id|Phone ID|معرّف الهاتف|ID du téléphone|Telefon-ID
Settings_Cloudinary_Integration|Cloudinary integration|تكامل Cloudinary|Intégration Cloudinary|Cloudinary-Integration
Settings_Cloud_Name|Cloud name|اسم السحابة|Nom du cloud|Cloud-Name
Settings_Api_Key|API key|مفتاح API|Clé API|API-Schlüssel
Settings_Feature_Flags|Feature flags|مفاتيح تفعيل المزايا|Indicateurs de fonctionnalités|Funktionsschalter
Settings_Qr_Access|QR access|الوصول عبر QR|Accès par QR|QR-Zugriff

PlanFeature_building_management|Buildings and apartments|إدارة المباني والشقق|Gestion des immeubles et appartements|Gebäude- und Wohnungsverwaltung
PlanFeatureDescription_building_management|Building, floor, apartment and occupancy administration.|إدارة المباني والطوابق والشقق والإشغالات.|Administration des immeubles, étages, appartements et occupations.|Verwaltung von Gebäuden, Etagen, Wohnungen und Belegungen.
PlanFeature_resident_management|Resident management|إدارة السكان|Gestion des résidents|Bewohnerverwaltung
PlanFeatureDescription_resident_management|Resident records, account provisioning and apartment assignments.|سجلات السكان وإنشاء الحسابات وربطهم بالشقق.|Dossiers des résidents, création de comptes et affectation aux appartements.|Bewohnerdaten, Kontoeinrichtung und Wohnungszuweisungen.
PlanFeature_building_settings|Building settings|إعدادات المبنى|Paramètres de l’immeuble|Gebäudeeinstellungen
PlanFeatureDescription_building_settings|Building-specific operational, financial and workflow configuration.|إعدادات التشغيل والمالية وسير العمل الخاصة بكل مبنى.|Configuration opérationnelle, financière et des processus propre à chaque immeuble.|Gebäudeindividuelle Betriebs-, Finanz- und Workflow-Einstellungen.
PlanFeature_maintenance|Maintenance requests|طلبات الصيانة|Demandes de maintenance|Wartungsanfragen
PlanFeatureDescription_maintenance|Resident and administrator maintenance workflows.|إجراءات طلبات الصيانة ومتابعتها للسكان والمسؤولين.|Processus de maintenance pour les résidents et les administrateurs.|Wartungsabläufe für Bewohner und Administratoren.
PlanFeature_polls|Polls and voting|استطلاعات وتصويت|Sondages et votes|Umfragen und Abstimmungen
PlanFeatureDescription_polls|Building polls, voting and results.|استطلاعات المبنى والتصويت وعرض النتائج.|Sondages de l’immeuble, votes et résultats.|Gebäudeumfragen, Abstimmungen und Ergebnisse.
PlanFeature_wallet|Resident wallet|محفظة السكان|Portefeuille des résidents|Bewohner-Wallet
PlanFeatureDescription_wallet|Resident wallet, deposits and financial self-service.|محفظة السكان والإيداعات والخدمات المالية الذاتية.|Portefeuille des résidents, dépôts et services financiers en libre-service.|Bewohner-Wallet, Einzahlungen und finanzielle Selbstbedienung.
PlanFeature_expenses|Expense management|إدارة المصروفات|Gestion des dépenses|Ausgabenverwaltung
PlanFeatureDescription_expenses|Building expenses and recurring cost records.|مصروفات المبنى وسجلات التكاليف الدورية.|Dépenses de l’immeuble et enregistrement des coûts récurrents.|Gebäudeausgaben und wiederkehrende Kostenaufzeichnungen.
PlanFeature_revenues|Revenue management|إدارة الإيرادات|Gestion des recettes|Einnahmenverwaltung
PlanFeatureDescription_revenues|Building revenue and collection records.|إيرادات المبنى وسجلات التحصيل.|Recettes de l’immeuble et enregistrement des encaissements.|Gebäudeeinnahmen und Zahlungseingänge.
PlanFeature_financial_categories|Financial categories|التصنيفات المالية|Catégories financières|Finanzkategorien
PlanFeatureDescription_financial_categories|Expense and revenue categories and configuration.|تصنيفات المصروفات والإيرادات وإعداداتها.|Catégories de dépenses et de recettes et leur configuration.|Kategorien und Konfiguration von Ausgaben und Einnahmen.
PlanFeature_invoices|Invoices|الفواتير|Factures|Rechnungen
PlanFeatureDescription_invoices|Resident and building invoice generation and downloads.|إنشاء فواتير السكان والمبنى وتنزيلها.|Génération et téléchargement des factures des résidents et de l’immeuble.|Erstellung und Download von Bewohner- und Gebäuderechnungen.
PlanFeature_whatsapp|WhatsApp notifications|إشعارات WhatsApp|Notifications WhatsApp|WhatsApp-Benachrichtigungen
PlanFeatureDescription_whatsapp|WhatsApp messaging and notification integration.|تكامل رسائل وإشعارات WhatsApp.|Intégration des messages et notifications WhatsApp.|Integration von WhatsApp-Nachrichten und Benachrichtigungen.
PlanFeature_notifications|In-app notifications|إشعارات داخل التطبيق|Notifications dans l’application|In-App-Benachrichtigungen
PlanFeatureDescription_notifications|Resident and administrator notification center.|مركز إشعارات السكان والمسؤولين.|Centre de notifications des résidents et administrateurs.|Benachrichtigungszentrale für Bewohner und Administratoren.
PlanFeature_qr_access|QR access|الوصول عبر QR|Accès par QR|QR-Zugriff
PlanFeatureDescription_qr_access|QR-based resident and visitor access workflows.|إجراءات دخول السكان والزوار باستخدام QR.|Processus d’accès des résidents et visiteurs par QR.|QR-basierte Zugangsabläufe für Bewohner und Besucher.
PlanFeature_dvr_cctv|DVR and CCTV cameras|أجهزة DVR وكاميرات المراقبة|DVR et caméras de vidéosurveillance|DVR- und Überwachungskameras
PlanFeatureDescription_dvr_cctv|DVR device management, camera configuration and live video streaming.|إدارة أجهزة DVR وإعداد الكاميرات وبث الفيديو المباشر.|Gestion des DVR, configuration des caméras et diffusion vidéo en direct.|Verwaltung von DVR-Geräten, Kamerakonfiguration und Live-Videostreaming.
PlanFeature_presence|Presence and activity|الحضور والنشاط|Présence et activité|Anwesenheit und Aktivität
PlanFeatureDescription_presence|Authenticated user presence and activity status.|متابعة حضور المستخدمين الموثقين وحالة نشاطهم.|Suivi de la présence des utilisateurs authentifiés et de leur activité.|Erfassung der Präsenz authentifizierter Benutzer und ihres Aktivitätsstatus.
PlanFeature_reports|Advanced reports|التقارير المتقدمة|Rapports avancés|Erweiterte Berichte
PlanFeatureDescription_reports|Operational and financial reporting and exports.|التقارير التشغيلية والمالية وتصدير البيانات.|Rapports opérationnels et financiers et exportation des données.|Betriebswirtschaftliche und finanzielle Berichte sowie Datenexporte.
PlanFeature_audit_logs|Audit log center|مركز سجل التدقيق|Centre des journaux d’audit|Audit-Protokollzentrum
PlanFeatureDescription_audit_logs|Tenant-scoped business audit history and review tools.|سجل تدقيق أنشطة العميل وأدوات المراجعة ضمن نطاقه.|Historique d’audit métier du client et outils de consultation dédiés.|Mandantenbezogene Geschäftsaudit-Historie und Prüfwerkzeuge.
Platform_Tenant_Status_Active|Active|نشط|Actif|Aktiv
Platform_Tenant_Status_Suspended|Suspended|موقوف|Suspendu|Gesperrt
Platform_Tenant_Status_Archived|Archived|مؤرشف|Archivé|Archiviert
Platform_Membership_Status_Active|Active|نشط|Actif|Aktiv
Platform_Membership_Status_Suspended|Suspended|موقوف|Suspendu|Gesperrt
Platform_Membership_Status_Revoked|Revoked|ملغاة|Révoqué|Widerrufen
Platform_Subscription_Status_Trial|Trial|تجريبي|Essai|Testphase
Platform_Subscription_Status_Active|Active|نشط|Actif|Aktiv
Platform_Subscription_Status_PastDue|Past due|متأخر السداد|En retard de paiement|Überfällig
Platform_Subscription_Status_Expired|Expired|منتهي|Expiré|Abgelaufen
Platform_Subscription_Status_Cancelled|Cancelled|ملغي|Annulé|Gekündigt
Platform_Subscription_Status_Suspended|Suspended|موقوف|Suspendu|Gesperrt
Platform_Suspend_Tenant_Confirm|Suspend this tenant?|هل تريد إيقاف هذا العميل؟|Suspendre ce client ?|Diesen Mandanten sperren?
Platform_Reactivate_Tenant_Confirm|Reactivate this tenant?|هل تريد إعادة تنشيط هذا العميل؟|Réactiver ce client ?|Diesen Mandanten reaktivieren?
Platform_Save|Save|حفظ|Enregistrer|Speichern
Platform_Suspend|Suspend|إيقاف|Suspendre|Sperren
Tenant_Role_Owner|Owner|مالك|Propriétaire|Eigentümer
Tenant_Role_Administrator|Administrator|مسؤول|Administrateur|Administrator
Tenant_Role_BillingManager|Billing manager|مسؤول الفوترة|Responsable de facturation|Abrechnungsmanager
Tenant_Role_Viewer|Viewer|مشاهد|Lecteur|Betrachter
Platform_Current_Period_End|Current period ends (UTC)|نهاية الفترة الحالية (UTC)|Fin de la période en cours (UTC)|Ende des aktuellen Zeitraums (UTC)
Platform_Revoke|Revoke|إلغاء العضوية|Révoquer|Widerrufen
Tenant_Audit_History_Latest_100|Tenant audit history (latest 100)|سجل تدقيق العميل (أحدث 100 حدث)|Historique d’audit du client (100 derniers événements)|Mandanten-Auditverlauf (letzte 100 Ereignisse)
No_Tenant_Audit_Events|No tenant audit events.|لا توجد أحداث تدقيق لهذا العميل.|Aucun événement d’audit pour ce client.|Keine Audit-Ereignisse für diesen Mandanten.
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
