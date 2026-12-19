# 07 — التطوير والاختبارات

## المتطلبات
- .NET 10 SDK
- SQL Server محلي (أو قاعدة QA)
- Android SDK + محاكي (لتطوير الموبايل)
- Visual Studio 2022+ (اختياري للويب والـ MAUI)

## الإعداد
- أسرار التطوير في User Secrets:
  ```
  ConnectionStrings:Default   (قاعدة البيانات)
  Encryption:SecretKey · Qr:SecretKey · Excel:SecretKey
  Auth:SuperAdminEmails
  Cloudinary:CloudName / ApiKey / ApiSecret
  ```
- لا تضع أسراراً حقيقية في `appsettings.json`.

## أوامر سريعة
```powershell
dotnet build                      # بناء الحل كاملاً
dotnet test                       # كل الاختبارات
dotnet test Tests\BuildingManagement.Tests\BuildingManagement.Tests.csproj
dotnet test Tests\BuildingManagement.Mobile.Tests\BuildingManagement.Mobile.Tests.csproj
dotnet run                        # تشغيل الموقع محلياً
dotnet ef migrations add <Name>    # ترحيل قاعدة البيانات
dotnet ef database update
```

## البناء والتشغيل للموبايل
```powershell
dotnet build src\BuildingManagement.Mobile -f net10.0-android -t:Run
```

## الاختبارات الحالية
- الويب والخدمات: `Tests/BuildingManagement.Tests` (954 ناجح، 9 متخطى).
- الموبايل: `Tests/BuildingManagement.Mobile.Tests` (17 ناجح).
- تكامل SQL Server: `BuildingManagement.SqlServerIntegration` (يتطلب متغير اتصال).

## نمط التطوير المتبع
- كل تغيير: بناء نظيف (0 تحذير/خطأ) + اختبارات خضراء + دفعة واحدة واضحة الرسالة.
- صفحات الموبايل المستقلة في `src/BuildingManagement.Mobile/Pages`.

## قاعدة الملفات الصغيرة (Partials)
الخدمات والواجهات والوحدات الكبيرة تُقسَّم حسب النطاق إلى `partial` في ملفات منفصلة، مثل:
- `MobileApiRegistration.<Domain>.cs` (endpoints الموبايل)
- `ResidentsService.<Domain>.cs`، `WalletService.<Domain>.cs` …
- `AccountController.<Area>.cs`
- `Views/<Controller>/_Panel<Name>.cshtml`

عند إضافة كود جديد: ضعه في الملف المناسب للنطاق (أو أنشئ ملف نطاق جديداً) بدل تضخيم الملف الأساسي، وأضف تعليق XML على إعلان الـ partial. أداة التقسيم الآمنة تعتمد Roslyn (تحافظ على الترتيب والمتغيرات المحلية) وتُشغَّل من خارج المستودع.
