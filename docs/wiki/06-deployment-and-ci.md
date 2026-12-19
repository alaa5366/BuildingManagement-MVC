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

## إصدار iOS (App Store)
- **لا يمكن بناء iOS على ويندوز**: يحتاج macOS مع Xcode (أو خادم macOS عبر SSH من Visual Studio).
- `ios-release.yml` (في GitHub Actions) يبني حزمة IPA موقعة على `macos-latest` يدوياً.
- الأسرار المطلوبة في GitHub: `APPLE_DISTRIBUTION_CERTIFICATE_BASE64`، `APPLE_DISTRIBUTION_CERTIFICATE_PASSWORD`، `APPLE_PROVISIONING_PROFILE_BASE64`، `APPLE_CODESIGN_KEY`، `APPLE_CODESIGN_PROVISION` (من حساب Apple Developer).
- الرفع إلى App Store Connect ثم TestFlight/المراجعة يتم بحسابك عبر Transporter أو Xcode.
- للمعاينة دون Mac: أجهزة سحابية (BrowserStack / LambdaTest / Appetize) أو جهاز iPhone حقيقي مع TestFlight.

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
