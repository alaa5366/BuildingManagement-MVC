# 06 — النشر و CI

## الموقع (الإنتاج)
- الاستضافة: **Monster ASP.NET** — `building-management.runasp.net` (IIS).
- النشر: عبر **GitHub Actions** (`web-release.yml`) باستخدام **Web Deploy (msdeploy)** إلى `site106727.siteasp.net:8172`.
  - يتطلب الـ Secrets: `MONSTER_FTP_SERVER`، `MONSTER_FTP_USERNAME`، `MONSTER_WEB_DEPLOY_PASSWORD`،
    ومتغير بيئة `MONSTER_DB_BACKUP_REFERENCE` في بيئة `production` كبوابة لنسخة احتياطية قبل النشر.
  - يعمل بعد نجاح `.NET build and test` عبر `workflow_run` (أو تشغيل يدوي) وبموافقة بيئة `production`.
  - يُفعّل `AppOffline` أثناء النشر، يُرفع `publish/` كـ Artifact للرجوع السريع، وتُنظَّف
    `app_offline.htm` بعد الانتهاء، مع استثناء مجلدات البيانات/الرفع/السجلات فقط.
  - التطبيق يعمل كنسخة واحدة (Single Instance): جلسات معاينة الاستعادة ومعدّلات الطلبات محلية في الذاكرة.
  - بديل يدوي: بروفايل `site106727-WebDeploy` من Visual Studio.
- قاعدة البيانات: SQL Server واحدة على Monster؛ الترحيل (migrations) مسؤولية يدوية قبل نشر الكود الذي يحتاجها،
  ويتحقق CI من سلامة الترحيلات عبر `scripts/tools/check-migrations.ps1`.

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

## إصدار iOS المجاني (بدون Mac وبدون حساب مدفوع)
- `ios-unsigned-release.yml`: يبني IPA **غير موقّع** على `macos-latest` بدون أي شهادات Apple، ثم يرفعه إلى `wwwroot/downloads/ios/` عبر FTP ويتحقق من التحميل العام بـ SHA-256.
- الرابط العام: `https://building-management.runasp.net/downloads/ios/BuildingManagement-latest.ipa`
- التثبيت على iPhone حديث (iOS 15+): من ويندوز باستخدام **Sideloadly** أو **AltStore** بحساب **Apple ID مجاني**؛ التوقيع المجاني يصلح 7 أيام ثم يُعاد توقيعه.
- يستخدم نفس أسرار FTP الخاصة بالأندرويد: `MONSTER_FTP_SERVER`، `MONSTER_FTP_USERNAME`، `MONSTER_FTP_PASSWORD` — لا يحتاج أسرار `APPLE_*`.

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
