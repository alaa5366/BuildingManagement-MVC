# 03 — تطبيق الموبايل

تطبيق **.NET MAUI** في `src/BuildingManagement.Mobile` يتحدث مع الـ API عبر `/api/v1/mobile/` (المعرّفة في `Services/MobileApiRegistration.cs`).

## البنية (بعد إعادة الهيكلة)
```
MainPage (دخول)  →  AppShell (تابات حسب الدور)
                      ├── HomePage      (إقلاع: بطاقات الخدمات حسب الدور)
                      ├── Pages/*       (صفحة XAML مستقلة لكل ميزة)
                      └── SettingsPage

Services/
  MobileApiClient.cs            (+ .Wallet .Media .Platform .Sections .TenantBilling)
  MobileLocalization.cs         قاموس ar/en/fr/de
  MobileStrings.cs              ترجمة نص-المصدر إلى en/fr/de
  MobileTextLocalizer.cs        يطبّق الترجمة على شجرة الصفحة
  MobileOfflineCache.cs
```

## الصفحات
`Pages/`: Notifications · Wallet · Maintenance · Announcements · Polls · BuildingManagement · Residents · Reports · Finance · QR · ResidentHome · PhoneCorrections · Cameras · Platform · PlatformBuildings · PlatformBuildingDetails · Accounts · Demos · Payments · AuditLog · Plans · TenantBilling · ChangePin.

## ما تم إنجازه في آخر تطوير
- التخلص من الصفحة العملاقة القديمة (`MobileFeaturePage` 155KB) نهائياً.
- Shell بتبويبات سفلية حسب الدور + ألوان الهوية.
- نظام تصميم (ألوان دلالية) + ترجمة متعددة اللغات.
- تغيير PIN إلزامي عند أول دخول (ثغرة أُغلقت).
- إدارة هيكل العمارة من الموبايل: إضافة دور، مسح/استرجاع شقة أو دور.
- صفحات منصة SaaS: المدفوعات (اعتماد/رفض + إثبات)، سجل التدقيق، تمديد/إيقاف المستأجر، تعديل/حذف عمارة، الخطط، واشتراكات المستأجر (TenantBilling).
- إصلاحات جذرية: ترتيب الموارد عند الإقلاع، خطأ تزامن تسجيل الدخول، Host Filtering للمحاكي، لمس بطاقات السياق، خيط الشبكة، وصلاحيات إشعارات الساكن.

## لماذا التطبيق مهم
يمنح الساكن والأدمن إدارة يومية من الهاتف بنفس أمان الويب (Bearer tokens، تحقق صلاحيات على الخادم، جلسات قابلة للإبطال).

## البث المباشر للكاميرات
صفحة «البث المباشر» تدرج الكاميرات النشطة، وتصدر رابط HLS قصير الأجل (30 دقيقة) عبر بروكسي آمن على الخادم — ثم إما:
- **مشاهدة داخل التطبيق** عبر مشغل مدمج (CommunityToolkit MediaElement)، أو
- نسخ/مشاركة الرابط أو فتحه في مشغل خارجي.
التشغيل الفعلي يتطلب جهاز DVR متصلاً وخدمة MediaMTX.
