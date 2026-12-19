# 06 — النشر و CI

## الموقع (الإنتاج)
- الاستضافة: **Monster ASP.NET** — `building-management.runasp.net` (IIS).
- النشر: عبر **GitHub Actions** (`web-release.yml`) باستخدام **Web Deploy (msdeploy)** إلى `site106727.siteasp.net:8172`.
  - يتطلب الـ Secrets: `MONSTER_FTP_SERVER`، `MONSTER_FTP_USERNAME`، `MONSTER_WEB_DEPLOY_PASSWORD`.
  - يُفعّل `AppOffline` أثناء النشر ويحافظ على الملفات غير المنشورة (`DoNotDeleteRule`).
  - بديل يدوي: بروفايل `site106727-WebDeploy` من Visual Studio.
- قاعدة البيانات: SQL Server واحدة على Monster؛ الترحيل (migrations) مسؤولية يدوية قبل نشر الكود الذي يحتاجها.

## تطبيق الأندرويد
- `android-release.yml`: يبني APK موقّعاً (arm64)، يتحقق من شهادة الإنتاج، يرفعه إلى `wwwroot/downloads/android/` عبر FTP، ثم يتحقق من التحميل العام بـ SHA-256.
- يعمل تلقائياً عند تغييرات كود الموبايل (ويمكن تشغيله يدوياً من Actions).
- الـ APK لم يعد مخزناً في المستودع؛ هو أصل إصدار يديره CI.

## الاختبارات
- `dotnet-ci.yml`: يبني الحل ويشغّل اختبارات الويب والموبايل وتكامل SQL Server، ويبني تطبيق الأندرويد.

## المحاكي المحلي (للتطوير)
```powershell
# SDK في مجلد المستخدم
$sdk = "$env:LOCALAPPDATA\Android\Sdk"
& "$sdk\emulator\emulator.exe" -avd BuildingManagementEmu
# تشغيل الخادم المحلي
dotnet run
# نشر التطبيق على المحاكي
dotnet build src\BuildingManagement.Mobile -f net10.0-android -t:Run
```
- التطبيق في Debug يتصل بـ `http://10.0.2.2:8080` (عنوان اللابتوب من داخل المحاكي).
- `hw.keyboard=yes` في إعدادات AVD لتفعيل كيبورد اللابتوب.
