# H-Macchanger

**H-Macchanger** هو تطبيق Windows مستقل وحديث (C#، .NET 10، WPF، MVVM) بديل ومتقدم عن أداة `macchanger` في Linux، مخصص لإدارة بطاقات الشبكة التي تملكها، وحماية الخصوصية، والاختبارات المصرح بها، واستعادة الإعدادات السابقة بموثوقية.

---

## المطور ومعلومات التواصل

- **GitHub**: [https://github.com/asydalwr](https://github.com/asydalwr)
- **رقم الهاتف / واتساب**: `+967776797221`
- **إنستغرام (Instagram)**: [riv.m4](https://instagram.com/riv.m4)
- **فيسبوك (Facebook)**: [riv.m4](https://facebook.com/riv.m4)
- **تيلجرام (Telegram)**: [@riv_m4](https://t.me/riv_m4)

---

## الميزات الرئيسية

- **تنفيذ حقيقي عبر واجهات Windows الموثقة مع تحقق لاحق**
  - يعتمد على `Set-NetAdapter -MacAddress` (مع بديل موثق عبر `Set-NetAdapterAdvancedProperty` فقط إذا استخدم التعريف خاصية مختلفة عن `NetworkAddress`) وعلى `Reset-NetAdapterAdvancedProperty` للاستعادة المصنعية الموثقة.
  - لا يكتفي برمز الخروج (Exit Code)؛ بل ينتظر عودة المحول ويعيد قراءة MAC الفعلي من النظام ويقارنه بالعنوان المطلوب قبل إعلان النجاح.
  - لا يكتب أي قيم عشوائية في سجل Windows (Registry).
- **تمييز واضح وصادق بين العناوين**
  - يفصل بصريًا بين **Permanent / Factory MAC** و**Current MAC** و**Previous MAC** و**Requested MAC**.
  - لا يعرض العنوان الحالي على أنه المصنعي إذا لم يوفّر التعريف `PermanentAddress` موثوقًا.
  - لا يدّعي إمكانية استعادة Factory MAC عندما يكون العنوان مخصصًا مسبقًا بدون مسار Reset موثق من التعريف.
- **تصنيف المحولات وتحليل القدرات**
  - يكتشف **Ethernet** و**Wi-Fi** و**USB** و**Virtual** و**VPN** و**Bluetooth** و**WWAN** و**Tunnel**.
  - يعتمد على **Interface GUID** الثابت بدل الاعتماد على اسم المحول فقط.
  - يستبعد المحولات الافتراضية وVPN وBluetooth وWWAN من قائمة التغيير الافتراضية مع عرض سبب الاستبعاد بوضوح.
  - يصنف الدعم إلى: **Supported**، **Possibly Supported**، **Unsupported**، أو **Unknown** باستخدام `Get-NetAdapterAdvancedProperty` و`-AllProperties`.
- **أوضاع التشغيل الخمسة**
  1. **Generate Random MAC**: توليد عشوائي آمن عبر `RandomNumberGenerator` بعنوان Unicast وLocally Administered فقط.
  2. **Custom MAC**: يدعم صيغ `XX-XX-XX-XX-XX-XX` و`XX:XX:XX:XX:XX:XX` و`XXXX.XXXX.XXXX` مع فرض Unicast وLocally Administered ومنع انتحال OUI.
  3. **Restore Previous MAC**: التراجع الدقيق عن آخر تغيير نفذته الأداة من اللقطة المحفوظة مسبقًا.
  4. **Restore Factory MAC**: متاح فقط عند إثبات آلية Reset/Default موثوقة في التعريف.
  5. **View MAC Information**: عرض تفاصيل العناوين والسجل بدون تعديل.
- **حماية الاتصال وتنبيهات RDP**
  - يفحص حالة الاتصال، ووجود Default Gateway، والمسار الأساسي للشبكة، وجلسات **Remote Desktop (RDP TCP/3389)** النشطة المرتبطة بالمحول.
  - يتطلب تأكيدًا صريحًا قبل التنفيذ، ويمنع التغييرات المتزامنة، ويوضح أن تغيير MAC لا يضمن IP جديدًا أو استمرار الاتصال.
- **سجل SQLite محلي بالكامل وواجهة ثنائية اللغة**
  - حفظ السجل واللقطات السابقة محليًا في `%LocalAppData%\H-Macchanger\hmacchanger.db` (عبر `winsqlite3.dll`).
  - ملفات سجل تشخيصية في `%LocalAppData%\H-Macchanger\logs`.
  - دعم فوري للغة **العربية (RTL)** و**الإنجليزية (LTR)** مع الوضع **الداكن** و**الفاتح** من الشريط العلوي مباشرة أو من الإعدادات.

---

## البناء والتشغيل والاختبارات

### المتطلبات
- نظام Windows 10 (19041+) أو Windows 11 (x64)
- حزمة .NET 10 SDK (للبناء من المصدر) أو .NET 10 Windows Desktop Runtime (للتشغيل)

### أوامر البناء والاختبار
```powershell
dotnet restore LocalMacStudio.slnx --source "$env:USERPROFILE\.nuget\packages"
dotnet build LocalMacStudio.slnx --no-restore -c Release
dotnet run --project tests/LocalMacStudio.Tests/LocalMacStudio.Tests.csproj --no-restore
```

### إنشاء نسخة Release وملف التثبيت `setup.exe`
```powershell
powershell -ExecutionPolicy Bypass -File .\installer\Build-Release.ps1
```
المخرجات:
- النسخة التنفيذية: `artifacts/Release/win-x64/H-Macchanger.exe`
- ملف التثبيت المستقل: `artifacts/setup.exe` و`artifacts/H-Macchanger-Setup-v1.0.0.exe`
- الحزمة المضغوطة: `artifacts/H-Macchanger-v1.0.0-win-x64-Installer.zip`
