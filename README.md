<p align="center"><img src="app/CarsVIMod.png" width="96" alt="CarsVIMod"></p>

<h1 align="center">CarsVIMod</h1>
<p align="center">By Lqpv</p>

[العربية](#العربية) | [English](#english)

<div dir="rtl">

## رسالة النسخة الأخيرة · 1.9.0

السلام عليكم، شكراً لكل من جرّب المود وبلّغ عن مشكلة فيه.

- **المود كامل والكمال لله:** هذا آخر تحديث للمود. وصل للشكل اللي كنت أبيه له، وما ينقصه شي.
- **حذفت نظام التحديثات:** عشان أضمن لكم إنه ما يوصلكم أي ملف ضار عن طريقه. البرنامج ما يتحدّث ولا ينزّل أي برنامج من النت، والمود كله
  موجود داخله.
- **النسخة نظيفة، لكن حماية مايكروسوفت تعتبرها فيروس:** لأن المود يشتغل داخل اللعبة ويعدّل عليها، فتشتبه فيه بالتخمين. هذي نتيجة فحص نفس
  الملفات بحوالي 70 برنامج حماية، والكود كله موجود هنا لمن يبي يتأكد.
- **المعرض مستمر:** السيارات ما وقفت، وبتنزل في [المعرض](https://github.com/Lqpv/CarsVIMod-Showroom) سيارات من تصميمي.

| الملف | كم برنامج اشتبه فيه (اضغط الرقم تشوف التقرير) |
|---|---|
| `CarsVIMod.exe` | [**1 / 68**](https://www.virustotal.com/gui/file/b301aa2bb5374653684288572b74a533d744cc0343259925e666b598b9a62005) |
| `CarsVIMod.dll` | [**1 / 68**](https://www.virustotal.com/gui/file/43c90adcae6f4aef44528425abc1d2eafb8811adeee47434010d4da70bafb853) |
| `CarsVIMod-Gauge.exe` | [**2 / 70**](https://www.virustotal.com/gui/file/9a70ecf19fb4fe4896192bdba2034cfd4e815480b285567a9aaef6e0641f2941) |

الاشتباه من مايكروسوفت، وفي العداد من SecureAge معها. باقي البرامج ما لقت شي. [تفاصيل أكثر](#تنبيه-الحماية-أو-فيروس)

</div>

## A word on the last version · 1.9.0

Thank you to everyone who tried the mod and reported a problem.

- **This mod is complete:** this is its last update. It is what I wanted it to be, and nothing is missing.
- **The update system is gone:** I took it out so that no harmful file can ever reach you through it. The app does not update itself or
  download any program: the whole mod is inside it.
- **This version is clean, but Microsoft's protection takes it for a virus:** the mod works inside the game and changes it, so it is
  suspected by guessing. Below is what about 70 antivirus engines said of these same files, and all the code is here for anyone to check.
- **The showroom goes on:** cars of my design will keep coming to the [showroom](https://github.com/Lqpv/CarsVIMod-Showroom).

| File | Engines that suspected it (press the number for the report) |
|---|---|
| `CarsVIMod.exe` | [**1 / 68**](https://www.virustotal.com/gui/file/b301aa2bb5374653684288572b74a533d744cc0343259925e666b598b9a62005) |
| `CarsVIMod.dll` | [**1 / 68**](https://www.virustotal.com/gui/file/43c90adcae6f4aef44528425abc1d2eafb8811adeee47434010d4da70bafb853) |
| `CarsVIMod-Gauge.exe` | [**2 / 70**](https://www.virustotal.com/gui/file/9a70ecf19fb4fe4896192bdba2034cfd4e815480b285567a9aaef6e0641f2941) |

The suspicion is Microsoft's, and SecureAge's too for the gauge. The other engines found nothing. [More on this](#a-protection-or-virus-warning)

---

<div dir="rtl">

## العربية

مود واحد وبرنامج واحد للسيارات في اللعبة (GTA VI، نسخة إكس بوكس **1.0.2.1**) على **كل لانشرات اللعبة** من عائلة larp
(larp وكل اللي مبني عليه، مهما كان اسمه). يجمع اللي كان في مودين: **ManualVI** (القير العادي والكراج والعداد) و **Czft**
(تركيب سياراتك الخاصة في اللعبة). المود ما يعتمد على اسم اللانشر: يتعرف عليه من طريقة شغله.

- **المود** `CarsVIMod.dll`: ينحط في مجلد `mods` حق اللانشر. فيه القير العادي بست سرعات، وتعديلات القيادة، وخيارات الكراج،
  وعداد القير، وهو اللي يحمّل سياراتك المركّبة. كل خياراته في منيو واحد داخل اللعبة.
- **البرنامج** `CarsVIMod.exe`: المود كله داخله ويثبّته، وفيه إعدادات العداد، و**الورشة**: محرر واحد للتلبيسات وملصقات الزجاج وتركيب السيارات.

اللي عنده ManualVI أو Czft من قبل: التثبيت يشيل `manual6.dll` و `carloader.dll` القديمين وينقل سياراتك المركّبة لمكانها
الجديد (`mods\CarsVIMod\cars`)، وإعداداتك وتلبيساتك وملصقاتك تبقى.

### المطلوب

- ويندوز 10 أو 11.
- لانشر للعبة يحمّل المودات من مجلد `mods`.
- لتركيب السيارات وللتلبيسات: **ملفات اللعبة** (المجلد اللي فيه `levels.rpf`). البرنامج يقرا منها وما ينشر منها شي.

### التثبيت

1. سكّر اللعبة.
2. نزّل **`CarsVIMod.exe`** من صفحة الإصدارات (Releases) وشغّله واضغط "ثبّت المود". يدوّر على مجلد اللانشر بنفسه (أو اختره من
   "تغيير المجلد": المجلد اللي فيه برنامج اللانشر أو فيه `bin` ومجلد `mods`). المود كله داخل البرنامج، ما ينزّل شي.
3. للإزالة: زر الحذف في البرنامج (سياراتك المركّبة تبقى).

### تنبيه الحماية أو "فيروس"

حماية مايكروسوفت تعتبر البرنامج والمود فيروس، وهو نظيف: يشتغل داخل اللعبة ويعدّل عليها، فتشتبه فيه بالتخمين. والكود كله موجود
هنا لمن يبي يتأكد.

**فحص ملفات الإصدار 1.9.0** في VirusTotal (30 ديسمبر 2026)، وأرقامها عشان تتأكد إن ملفك هو الأصلي:

| الملف | النتيجة | sha256 |
|---|---|---|
| `CarsVIMod.exe` | [**1 / 68**](https://www.virustotal.com/gui/file/b301aa2bb5374653684288572b74a533d744cc0343259925e666b598b9a62005) | `b301aa2bb5374653684288572b74a533d744cc0343259925e666b598b9a62005` |
| `CarsVIMod.dll` | [**1 / 68**](https://www.virustotal.com/gui/file/43c90adcae6f4aef44528425abc1d2eafb8811adeee47434010d4da70bafb853) | `43c90adcae6f4aef44528425abc1d2eafb8811adeee47434010d4da70bafb853` |
| `CarsVIMod-Gauge.exe` | [**2 / 70**](https://www.virustotal.com/gui/file/9a70ecf19fb4fe4896192bdba2034cfd4e815480b285567a9aaef6e0641f2941) | `9a70ecf19fb4fe4896192bdba2034cfd4e815480b285567a9aaef6e0641f2941` |
| `CarsVIMod-v1.9.0.zip` | ما انفحص لحاله، وفيه `CarsVIMod.dll` و `CarsVIMod-Gauge.exe` نفسهم | `bfff94091c6ae8a72e34a077b797108fdf1bbaac4e39a547c8754af43a4bcbcf` |

الاشتباه من مايكروسوفت، وفي العداد من SecureAge معها. النتيجة ممكن تتغير مع الوقت.

- **نافذة زرقاء "Windows protected your PC"**: معناها إن ويندوز ما يعرف الملف لأنه جديد ومو موقّع بشهادة مدفوعة، مو إنه لقى
  فيه فيروس. إذا نزّلته من هنا اضغط **More info** وبعدها **Run anyway**.
- **برنامج الحماية حذف الملف أو سمّاه فيروس**: ممكن يكون إنذار غلط، لأن المود ينحط داخل اللعبة ويقرا اليد، وبعض برامج
  الحماية تشك في أي ملف يسوي كذا. **لا تطفّي الحماية**: تأكد إن ملفك هو الأصلي (تحت)، وإذا هو الأصلي أرسل لنا اسم برنامج الحماية واسم
  التنبيه في [Issues](https://github.com/Lqpv/CarsVIMod/issues).
- **التحميل من هنا بس**: صفحة الإصدارات في هذا المستودع هي المكان الوحيد الرسمي. أي نسخة من موقع أو قناة ثانية لا تشغّلها.
- **كيف تتأكد من ملفك**: في صفحة الإصدار جنب كل ملف رقم `sha256`. افتح PowerShell في مجلد التنزيل واكتب
  `Get-FileHash .\CarsVIMod.exe` وقارن الرقمين: إذا نفس الشي فملفك هو الأصلي، وإذا اختلفوا احذفه ونزّله من جديد.
- **وش يشتغل في جهازك**: `CarsVIMod.exe` لما تفتحه أنت، و `CarsVIMod.dll` داخل اللعبة، و `CarsVIMod-Gauge.exe` يرسم العداد
  والمنيو فوق اللعبة ويقفل معها. ما فيه شي يشتغل مع ويندوز. والكود كله موجود هنا وتقدر تقراه.

### البرنامج

- **الرئيسية**: تثبيت المود وحذفه، ومجلد اللانشر، و**سوّ تقرير**: ملف نصي صغير فيه السجلات وحال سياراتك، بدون اسمك، ترسله أنت لمن يساعدك. البرنامج ما يرسل شي لحاله.
- **المميزات**: معاينة لمنيو المود مثل ما يطلع في اللعبة. حرّك الماوس على الصفوف واقرا شرح كل خيار، واضغط عليه تجربه. معاينة بس، ما تغيّر شي في لعبتك.
- **العداد**: شكل عداد القير (عدادين، دائري، رقمي، رياضي، بسيط) ولونه (6 ألوان) وحجمه ووضوحه، وتسحبه لأي مكان في الشاشة.
  التغيير ينحفظ على طول، وإذا اللعبة شغالة يتغير فيها خلال ثانية.
- **الورشة**: محرر واحد فيه ست أقسام من فوق:
  - **تلبيسة**: تلبيسة (livery) كاملة لسيارتك على مجسمها 3D، سواء من سيارات اللعبة أو من اللي ركّبتها أنت. اختر السيارة من
    الخانة فوق، لفّها بالماوس، وأضف صورك ونصوصك وأشكال جاهزة من عمود الأدوات، ورتّبها من لوحة الطبقات. فيه رجوع وتقديم
    (Ctrl+Z و Ctrl+Y) والتصميم ينحفظ بعناصره. في اللعبة: الكراج ← Pro Builds ← My Creations ← My Livery.
  - **ملصقات**: ملصق للزجاج الأمامي ولين 6 للخلفي، صورة أو نص (عربي أو إنجليزي). والسيارة مفتوحة يطلع الملصق على زجاجها
    في المعاينة بقياسه في اللعبة. في اللعبة: الكراج ← Cosmetics ← Decals ← Front Window Custom أو Rear Window Custom.
  - **تركيب**: تحوّل ملف موتر إلى سيارة في اللعبة بثلاث خطوات (تحت).
  - **سياراتي**: السيارات اللي ركّبتها، تعدّلها أو تحذفها، وزر يعيد تركيب القديمة كلها مرة وحدة.
  - **جنوطي**: جنوط سياراتك المركّبة، وأي جنط تضيفه لحاله من ملف (glb أو gltf أو obj أو yft أو ydr). تغيّر اسمه أو تحذفه.
  - **المعرض**: سيارات مجرّبة بصورها وملاحظاتها من [معرض CarsVIMod](https://github.com/Lqpv/CarsVIMod-Showroom). تختار السيارة،
    ينزل موديلها هي بس، وينفتح في قسم التركيب بإعداداته. المعرض فيه الموديل وإعداداته فقط، والبرنامج يبني السيارة على لعبتك.
- **التحديثات**: رسالة النسخة الأخيرة.
- **الإعدادات**: مجلد اللانشر، ومجلد ملفات اللعبة، وخيار التركيب المتقدم.
- **دليل المصمم**: شرح لمصممين السيارات في Blender وغيره: الأسماء والمقاسات والأنوار والأبواب والداخلية، ملفات PDF تتحمّل من [معرض CarsVIMod](https://github.com/Lqpv/CarsVIMod-Showroom/tree/main/guide).

التلبيسات والملصقات تبان في اللعبة بعد ما تشغّلها من جديد.

### تركيب سيارة

**الصيغ:** glb أو gltf أو obj (اللي يطلع من بلندر أو أي برنامج ثلاثي الأبعاد)، أو سيارة بصيغ GTA V: ملف `yft` (والأحسن
`اسم_hi.yft`) ومعه ملف `ytd` جنبه (منه تنتقل صور الموتر)، أو ملف `dlc.rpf` مفتوح (مو مشفّر). **ما يحتاج بلندر ولا أي
برنامج ثاني.** استخدم ملف يحق لك تستخدمه.

1. **الموتر**: اسحب الملف على النافذة أو اضغط على المربع وتختاره.
2. **سيارة اللعبة**: اختر السيارة اللي موترك ياخذ منها المكينة والعجلات والصوت. الأنسب لمقاس موترك فوق، وعليها علامة:
   أخضر تناسب، أصفر عليها ملاحظة، أحمر ما تناسب.
3. **ركّب**: اضغط «حوّل وركّب». مع خيار **«سيارة جديدة»** موترك ينضاف للعبة كسيارة مستقلة باسمها وسيارة اللعبة تبقى مثل
   ما هي، وبدونه ياخذ مكان سيارة اللعبة.

الباقي اختياري تحت **«تعديلات إضافية»**: المقاس والاتجاه، مكان لوحة الأرقام، التصادم، قطع سيارة اللعبة، أجزاء الموتر،
الأنوار، والفحص.

**في اللعبة:** افتح منيو المود (R1 + → أو Home، وتغيّرها من صفحة المميزات) وأول صف فيه **«سياراتي المركّبة»**: اختر السيارة وتطلع وأنت راكبها.

**وش يسوي من نفسه:** يركّب جنوط الموتر نفسها مع كفرات اللعبة، يعرف وحدة القياس والاتجاه، يخلي الموتر على مقاسه
الحقيقي وينقل عجلات سيارة اللعبة لمكانها فيه، يوزع القطع (صبغ يتلون من الكراج، بلاستيك، زجاج، أنوار، داخلية)، يخلي
الأبواب والكبوت والشنطة تتحرك على مفاصلها، ويربط البدي بقفص الصدمة عشان ينعفس مثل سيارات اللعبة.

**الحدود:**
- القيادة والصوت ومقاس الكفر تبقى حقت سيارة اللعبة اللي اخترتها، فاختر سيارة قريبة من حجم موترك.
- صور الموتر تنتقل من سيارات GTA V بس (ملفات glb و gltf و obj تطلع بألوانها). وصور كل سيارة مركّبة تاخذ مكان صورة تلبيسة
  وحدة من تلبيسات اللعبة (فيه 24 مكان).
- الأنوار، ونزول زجاج الأبواب، وتعديلات الكراج على السيارات المركّبة لسا تتحسن وما تضبط على كل موتر.
- الدراجات مو من ضمنها.
- للمتقدمين: فيه خيار في صفحة «الإعدادات» يكتب السيارة داخل ملف اللعبة نفسه مع حفظ نسخة لترجيعه. فيه احتمال يخرب
  ملف اللعبة، فخل عندك نسخة من ملفات اللعبة قبل ما تستخدمه.
- ملفات الشغل والإعدادات في مجلد `data` جنب البرنامج. إذا صار خطأ، التفاصيل في `data\last-run.log`.

### الأزرار

| إكس بوكس | بلايستيشن | الوظيفة |
|---|---|---|
| B + X مع بعض | دائرة + مربع مع بعض | تشغيل وإطفاء القير العادي |
| B | دائرة | قير لفوق |
| X | مربع | قير لتحت |
| LB | L1 | الكلتش |
| RB + → | R1 + → | المنيو داخل اللعبة (أو Home في الكيبورد)، وتختار غيرها من صفحة المميزات في البرنامج |

يشتغل مع يد إكس بوكس، ومع يد DualSense و DualShock 4 (سلك أو بلوتوث)، ومع أي يد يقراها اللانشر عن طريق SDL.

### المنيو داخل اللعبة

R1 + → أو Home، وتختار أزرار ثانية من صفحة المميزات في البرنامج. كل خيارات المود فيه:

- **السيارات**: سياراتي المركّبة.
- **القيادة**: نوع الدفع، القير العادي، التبديل السريع، **الوزنية** (ومعها مساعد التفحيط للخلف).
- **الكراج**: قائمة تعديل الكراج (تفتح الكراج وين ما كنت)، وتحتها **خيارات الكراج**: كل تعديلات الكراج، تعديلات الكراج
  مجانية، أي سيارة تدخل الكراج، ارتفاع السيارة، مكان الكفرات، حجم التاير.
- **الإعدادات**: العداد ولوحة الأداء، إعدادات المنيو، اللغة.

لون المنيو من لون العداد، والأبيض هو الأساسي.

### المميزات

- **عداد القير**: عداد فوق اللعبة وأنت سايق، فيه القير والسرعة (الحقيقية من فيزياء اللعبة) والـ rpm والبنزين ونوع الدفع، ويشتغل
  مع ملء الشاشة. شكله ولونه وحجمه ووضوحه ومكانه ووحدة السرعة تغيّرها من صفحة العداد في المنيو أو في البرنامج. يطلع وأنت راكب سيارة ويختفي لما تنزل أو توقف اللعبة (للحين
  ممكن يرمش أحياناً أو يتأخر في الاختفاء).
- **المنيو داخل اللعبة** (R1 + → أو Home): كل خيار له أيقونة وتحت الخيارات سطر يشرح الخيار اللي أنت عليه. فيه نوع الدفع، وتشغيل
  القير العادي وإطفاؤه، وزر "العداد ولوحة الأداء" يفتح صفحة العداد ومعها إعدادات لوحة الأداء، وزر "إعدادات المنيو" فيه
  مكان المنيو (يسار، بالنص، يمين) وحجمه، واللغة (عربي أو إنجليزي) آخر خيار في الصفحة الرئيسية (✕ أو Enter يدخل، ○ أو Esc يرجع). وهو مفتوح، أزراره ما توصل للعبة (ما يطلع الجوال).
- **التبديل السريع** (من المنيو، مع القير العادي): القير يدخل أول ما تضغط زر التبديل، بدون كلتش وبدون قطع بنزين،
  وتقدر تنزّل لأي قير على أي سرعة، حتى من الرابع للأول وأنت مسرع (المكينة توقف عند حدها والتواير اللي تدفع تنسحب
  لتحت). وهو طافي، التبديل على طريقة اللعبة، والتنزيل اللي يطلّع اللفات فوق الحد ينرفض.
- **قائمة تعديل الكراج (تجريبي)** (من المنيو): تفتح قائمة تعديل السيارة حقت اللعبة نفسها وأنت في أي مكان، بدون ما تروح
  الكراج، ومن أول ما تشغّل اللعبة بدون ما تزور أي كراج قبل. وأنت في مقعد السواق اضغط الزر وتطلع قائمة كراج
  CarsVIMod والكاميرا عند سيارتك خلال ثواني، وين ما كنت وأي كراج دخلته قبل. تضغط الزر مرة
  ثانية والقائمة مفتوحة يقفلها. وإذا الكراج ما يقبل السيارة الزر يكتب لك وما يعلّق. تشتغل على نسخة اللعبة 1.0.2.1 بس.
- **كل خيارات الكراجات**: اللعبة تعرض لسيارتك خيارات نوع الكراج اللي أنت فيه بس (شارع، سباق، عضلات، لورايدر،
  أوف رود وغيرها). مع المود أي كراج، ومعه القائمة اللي تفتحها من المنيو، يعرض لسيارتك خيارات كل الأنواع اللي
  تركب عليها. تشتغل على نسخة اللعبة 1.0.2.1 بس.
- **تعديلات الكراج مجانية** (من المنيو، طافي من الأصل): كل تعديل في الكراج ينكتب عليه «مجاني» وتشتريه بدون ما ينخصم
  من فلوسك شي. يشتغل في الكراج الحقيقي وفي قائمة الكراج اللي تفتحها من المنيو.
- **أي سيارة تدخل الكراج** (من المنيو، شغّال من الأصل): الكراج يقبل السيارات اللي اللعبة ترفضها، مثل سيارات الشرطة
  والجيش، وتعدّلها مثل أي سيارة. اللي ينعرض لكل سيارة هو اللي اللعبة مجهّزته لها.
- **كل تعديلات الكراج: مفتوحة أو مقفلة** (من المنيو): خيار واحد يفتح كل خيارات الكراجات ووزنية الدرفت لكل السيارات
  (اللي تحت) أو يقفلها ويرجّع القوائم مثل اللعبة الأصلية. يمشي من فتحة الكراج الجاية، وخانة ارتفاع السيارة تبقى في
  الحالتين.
- **وزنية الدرفت لكل السيارات**: وزنية الدرفت (Drift Setup) في خانة Wheel Kit كانت تطلع لـ13 سيارة بس، وفي كراجات
  الشارع بس. الحين تطلع لكل سيارة عندها وزنية الشارع (Street Racing Setup) في هالخانة، وفي أي كراج. السيارات
  اللي ما فيها خانة Wheel Kit أصلاً، والدراجات، ما تتغير.
- **ارتفاع السيارة من قائمة الكراج**: في تبويب WHEELS داخل الكراج تطلع خانة جديدة بعد خانات اللعبة اسمها
  Suspensions. تدخلها مثل أي خانة ثانية وتلقى ثلاث اختيارات: الأمامي (Front) والخلفي (Rear) والاثنين مع بعض
  (Front & Rear)، وكل واحد مربع فيه الارتفاع بالسنتيمتر. يمين ويسار تنقلك بينها، وفوق وتحت (الأسهم أو أسهم
  اليد) ترفع وتنزل. الحد من 25 سم تحت إلى 25 سم فوق. الرفع والتنزيل معاينة بس: تشوفه على السيارة على طول
  والرقم يصير أصفر، وما يثبت إلا لما تضغط X في اليد (أو Enter أو زر الشراء في الكيبورد). لو طلعت بدون ما
  تضغط ترجع السيارة مثل ما كانت. الاختيار اللي ما له ارتفاع مثبّت مكتوب تحته Not owned، واللي مثبّت مكتوب تحته
  Applied. التثبيت مجاني وما يخصم فلوس، وما يغيّر كفرات السيارة ولا شكلها، والارتفاع ينزاد فوق أي ترتيب كفرات
  جاهز تركّبه، وينحفظ لكل موديل سيارة ويرجع لحاله كل ما ركبتها، حتى بعد ما تقفل اللعبة. تشتغل على نسخة اللعبة
  1.0.2.1 بس، وللسيارات اللي فيها خانة Wheel Kits.
- **مكان الكفرات من قائمة الكراج**: تحت Suspensions خانة ثانية اسمها Wheel Position، فيها اختيارين: الأمامي (Front)
  والخلفي (Rear). فوق تقدّم الكفرات (المحور كله) لقدام سنتيمتر كل ضغطة، وتحت ترجعها لورا، لين 50 سم لكل جهة. مفيدة
  لو بدّلت شكل السيارة بموديل ثاني وطلعت الكفرات مو في مكانها تحت الرفارف. مثل الارتفاع: معاينة لين تضغط X (أو
  Enter)، وتنحفظ لكل موديل سيارة وترجع لحالها كل ما ركبتها. الكفرات تنتقل في الشكل وفي الفيزياء مع بعض (المسافة بين
  المحورين تتغير فعلاً)، وكل سيارات نفس الموديل في الشارع تاخذ نفس المكان.
- **ميلان الكفرات (Camber) من قائمة الكراج**: خانة Camber تحت Wheel Position، فيها الأمامي (Front) والخلفي (Rear).
  تحت يميّل راس الكفرات لداخل (كامبر سالب) نص درجة كل ضغطة، وفوق يميّلها لبرا، لين 15 درجة لكل جهة. معاينة لين تضغط
  X (أو Enter)، ومجاني، وينحفظ لكل موديل سيارة وينزاد فوق كامبر أي ترتيب كفرات جاهز. يغيّر سيارتك بس، مو باقي
  سيارات نفس الموديل.
- **تباعد الكفرات (Wheel Spacing) من قائمة الكراج**: خانة Wheel Spacing تحتها، الأمامي والخلفي. فوق يطلّع الكفرات
  لبرا سنتيمتر كل ضغطة (مثل السبيسر)، وتحت يدخّلها، لين 30 سم لكل جهة. الكفرات تنتقل في الشكل وفي الفيزياء مع بعض
  (عرض السيارة على الأرض يتغير فعلاً)، وينحفظ لكل موديل سيارة.
- **جنوطي (My Rims) في الكراج**: قسم في كفرات ← نمط الجنط، فيه جنط كل سيارة ركّبتها وأي جنط أضفته من البرنامج، كل واحد بصورته
  واسمه، ويتركب على كل السيارات. لين 38 جنط. الجنط لازم يكون مجسّم في الموديل: اللي مرسوم صورة على قرص ما ينضاف.
- **حجم التاير (Tire Size) من قائمة الكراج**: خانة في تبويب WHEELS تحت Tire Style، الأمامي والخلفي. فوق يكبّر التاير
  سنتيمتر من نصف قطره كل ضغطة وتحت يصغّره، من 10 سم أصغر لين 20 سم أكبر، والجنط يبقى على مقاسه. السيارة ترتفع
  وتنزل معه، وينحفظ لكل موديل سيارة. لو كفرات السيارة متآكلة يبقى مكتوب Not owned لين تسوي لها استعادة، والمقاس
  شغّال ومحفوظ.
- **تشغيل وإطفاء الارتفاع ومكان الكفرات وحجم التاير** (من المنيو، قسم الكراج): خيار "ارتفاع السيارة" وخيار "مكان
  الكفرات" وخيار "حجم التاير". لو طفيت واحد تختفي خانته من الكراج والسيارات ترجع لوضعها الأصلي، واللي ثبّته ما ينمسح: يرجع لما
  تشغّله. الثلاثة شغّالين من البداية. خيار "مكان الكفرات" يشغّل ويطفّي معه خانتي Camber و Wheel Spacing.
- **الأداء** (من المنيو): لوحة جنب العداد فيها وقت 0-100 كم/س (أو 0-60 ميل/س) من الوقوف مع أفضل وقت، وأعلى
  سرعة، وقوة G الحين وأعلى قيمة. تشغّلها وتطفيها وتصفّر أرقامها من صفحة العداد ولوحة الأداء في المنيو.
- **الحصان والعزم** (من صفحة العداد ولوحة الأداء في المنيو): خانة جنب العداد فيها حصان المكينة وعزمها (نيوتن متر) الحين وأعلى
  قيمة، محسوبة من عزم مكينة اللعبة ولفاتها. تشتغل لحالها أو مع لوحة الأداء.
- **تبديل نوع الدفع** (من المنيو): دفع رباعي (AWD) أو خلفي (RWD) أو أمامي (FWD) للسيارة اللي أنت فيها. نوع الدفع
  يطلع في العداد تحت الـ rpm: رمادي إذا هو الأصلي، وأزرق إذا أنت غيّرته. يرجع للأصلي إذا اخترت الأصلي أو ركبت
  سيارة ثانية. وأنت مغيّره، ممكن السيارات اللي من نفس موديلك في الشارع تمشي بنفس الدفع.
- **الوزنية** (من المنيو): توزن سيارتك على سواقتك وأنت راكبها، والتعديل يمشي على طول. كل سيارة تبدأ بوزنية اللعبة الأصلية
  لين تعدّلها أنت.
  - **الوزن**: ارتفاعه، وقدام أو ورا، ويمين أو يسار. **الكفرات**: مسكة القدامية والخلفية ومسكة الميلان. **الدفرنش**: قفل
    القدامي والخلفي والوسط. **المساعدات والنوابض**: النوابض، والمساعدات في النزول والرجعة، وعمود التوازن، القدام لحاله
    والورا لحاله.
  - **وزنية الدرفت من اللعبة**: تتركّب وتنشال من المنيو بدون ما تروح الكراج، وكفراتك تبقى مثل ما هي. للسيارات بس.
  - **أنظمة اللعبة**: مساعد التفحيط للخلف، ومساعدة اللعبة بالقلب (اللي تلف السيارة مع الدركسون إذا طارت أو انقلبت)، ومسكة
    الدركسون وأنت رافع على كفرين.
  - **احفظها باسم**: تحفظ لكل سيارة أكثر من وزنية بأسماء من عندك (باليد أو الكيبورد)، ومعها نوع الدفع ووزنية الدرفت
    وأنظمة اللعبة، وتبدّل بينها من أول خانة. ومن "تعديل المحفوظة" تحفظ التعديل عليها أو تغيّر اسمها أو تحذفها.
- **بدون فرامل إجبارية**: إذا السيارة تنزلق لورا وأنت دايس بنزين، ما تفرمل لحالها ولا تولّع لمبات الفرامل.
- **العزم بعد لفة السيارة**: يظل عزم دوران المحرك متاحاً حتى بعد حدوث دوران غير منضبط للعجلات (انزلاق)؛ إذ ينزلق القابض (الكلاتش) بدلاً من أن تقطع اللعبة نقل الحركة، ولا ينخفض ​​دوران المحرك إلى مستوى الخمول (Idle)، بل يبقى عند المستوى الذي يحدده وضع دواسة الوقود إلى حين استعادة العجلات لتماسكها. وهكذا، فإن عزم الدوران الذي كانت اللعبة تهدره في السابق، يصل الآن إلى العجلات..
- **فك الكلتش والسيارة راجعة لورا**: إذا فكيت الكلتش أو الجلنط والسيارة لسا راجعة لورا وأنت دايس بنزين، الكلتش يعض مثل الحقيقي: المكينة تعطي التواير عزمها ومعه دفعة الكلتش، وبعدها كل سيارة على قوة مكينتها والقير اللي هي فيه، يا تفحط التواير يا يطيح العزم.
- **مساعد التفحيط للخلف: شغّال أو طافي** (من المنيو، صفحة الوزنية، وينحفظ معها): خيار واحد يطفّي كل اللي يخص تراجع السيارة عكس اتجاهها: بدون
  الفرامل الإجبارية، وبقاء عزم المكينة بعد اللفة، وعضّة الكلتش والسيارة راجعة لورا. وهو طافي ترجع طريقة اللعبة
  الأصلية: السيارة تفرمل لحالها لين توقف.
- **التبديل وقت التفحيط**: التبديل ما عاد يعلق وقت ما الكلتش ينزلق (كان ياخذ من ثانية إلى ثلاث ثواني).
- **ملصقات الزجاج حقتك** (من البرنامج): خانتين جدد في الكراج تحت Decals، الزجاج الأمامي والخلفي، فيها صورك ونصوصك
  اللي حطيتها في الورشة (ملصقات). تركّبها مثل أي ملصق في الكراج.
- **تلبيستك الخاصة** (من البرنامج): خيار "Mystery Paint Job" في الكراج تحت My Creations (خانة Willie's Creations الأصلية، صارت في تبويب PRO BUILDS وباسم «إبداعاتي») يصير "My Livery"
  للسيارة اللي سويت لها تلبيسة في الورشة (تلبيسة)، وينرسم بتصميمك على السيارة: فوق صبغ اللعبة إذا خيار "اللون
  من صبغ اللعبة" شغال، أو على السيارة كلها إذا طافي. تشتريه وتركّبه مثل أي تلبيسة ويبقى على السيارة. السيارات اللي
  ما سويت لها تلبيسة تبقى مثل ما هي، إلا إن كل تلبيسة على صبغ اللعبة تستعير صورة "Mystery Paint Job" حقت سيارة
  وحدة ما لها تلبيسة عندك (من آخر القائمة)، فخيار ذيك السيارة ممكن يطلع غلط.
- **الكراج بالعربي** (من المنيو، صفحة إعدادات المنيو): خانات CarsVIMod في الكراج (ارتفاع السيارة، مكان الكفرات،
  ملصقاتي) وأسماء ملصقاتك بالعربي. يحتاج مود التعريب، ويمشي من فتحة الكراج الجاية.

### ملاحظات

- `MANUAL6=0` يطفي جزء القير والكراج، و `CARSVIMOD_CARS=0` يطفي جزء السيارات المركّبة، و `MANUAL6_OVERLAY=0` يطفي العداد والمنيو.
- `MANUAL6_MENU_KEY` يغيّر زر المنيو بدل Home (رقم الزر، مثلاً `0x76` لزر F7).
- السجلات جنب مجلد `mods`: `logs\manual6.log` و `logs\carsvimod-cars.log`.

### شكر

ملاحظات صيغة ملفات اللعبة من مشروع vicerpf (رخصة MIT، Ethan Aldrich).

### الرخصة

كل الحقوق محفوظة © 2026 Lqpv (شوف ملف `LICENSE`). مسموح تنزّل الإصدارات الرسمية من هنا وتستخدمها مجاناً لنفسك، والملفات
اللي تطلعها بالبرنامج من مودلاتك لك. ممنوع تعيد نشره أو ترفعه في مكان ثاني أو تنشر نسخة معدّلة منه
أو تاخذ من كوده بدون إذن مكتوب.

**ممنوع البيع والاستخدام التجاري بأي طريقة كانت، حتى على اللي معه إذن بنسخ الكود أو المصادر.** الاستثناء الوحيد خطاب إذن رسمي
بصيغة PDF صادر من مطور المود نفسه (Lqpv) وموقّع منه، ومكتوب فيه الاستخدام التجاري المسموح. أي خطاب من غيره ما له قيمة، والرسائل والمحادثات ما تكفي.

GTA VI وأسماؤها لأصحابها، والمود مو تابع لهم.

خط البرنامج هو IBM Plex Sans Arabic (حقوقه لشركة IBM)، وهو برخصة SIL Open Font License 1.1: شوف
`app/fonts/OFL.txt`.

</div>

---

## English

One mod and one app for cars in the game (GTA VI, Xbox build **1.0.2.1**) on **every runner** of larp's family (larp and
everything built on it, whatever it is called). It joins what used to be two mods: **ManualVI** (manual gearbox, garage,
gauge) and **Czft** (your own cars in the game). The mod never goes by the runner's name: it tells it by how it works.

- **The mod** `CarsVIMod.dll` goes in the runner's `mods` folder: the six-speed manual gearbox, the driving changes, the
  garage options, the gear gauge, and the loader of your installed cars. All its options are in one in-game menu.
- **The app** `CarsVIMod.exe` has the whole mod inside it and installs it, holds the gauge settings, and the **workshop**: one editor
  for liveries, window stickers and installing cars.

Coming from ManualVI or Czft: the install removes the old `manual6.dll` and `carloader.dll` and moves your installed cars
to their new place (`mods\CarsVIMod\cars`); your settings, liveries and stickers stay.

### Requirements

- Windows 10 or 11.
- A runner of the game that loads mods from a `mods` folder.
- For installing cars and for liveries: **the game files** (the folder with `levels.rpf`). The app reads from them;
  nothing of the game is shipped.

### Install

1. Close the game.
2. Download **`CarsVIMod.exe`** from the Releases page, run it and press "Install the mod". It finds the runner's folder
   itself (or pick it with "Change folder": the folder with the runner's program, or with `bin` and a `mods` folder). The
   whole mod is inside the app; nothing is downloaded.
3. To remove it: the app's remove button (your installed cars stay).

### A protection or "virus" warning

Microsoft's protection takes the app and the mod for a virus, and they are clean: they work inside the game and change it, so
it suspects them by guessing. All the code is here for anyone to check.

**The files of version 1.9.0, scanned** on VirusTotal (30 December 2026), and their numbers, to check that yours is the original:

| File | Result | sha256 |
|---|---|---|
| `CarsVIMod.exe` | [**1 / 68**](https://www.virustotal.com/gui/file/b301aa2bb5374653684288572b74a533d744cc0343259925e666b598b9a62005) | `b301aa2bb5374653684288572b74a533d744cc0343259925e666b598b9a62005` |
| `CarsVIMod.dll` | [**1 / 68**](https://www.virustotal.com/gui/file/43c90adcae6f4aef44528425abc1d2eafb8811adeee47434010d4da70bafb853) | `43c90adcae6f4aef44528425abc1d2eafb8811adeee47434010d4da70bafb853` |
| `CarsVIMod-Gauge.exe` | [**2 / 70**](https://www.virustotal.com/gui/file/9a70ecf19fb4fe4896192bdba2034cfd4e815480b285567a9aaef6e0641f2941) | `9a70ecf19fb4fe4896192bdba2034cfd4e815480b285567a9aaef6e0641f2941` |
| `CarsVIMod-v1.9.0.zip` | not scanned by itself; it holds the same `CarsVIMod.dll` and `CarsVIMod-Gauge.exe` | `bfff94091c6ae8a72e34a077b797108fdf1bbaac4e39a547c8754af43a4bcbcf` |

The suspicion is Microsoft's, and SecureAge's too for the gauge. Results can change with time.

- **The blue "Windows protected your PC" window** means Windows does not know the file, because it is new and not signed
  with a paid certificate; it does not mean a virus was found. If you downloaded it from here, press **More info** then
  **Run anyway**.
- **Your antivirus removed the file or called it a virus:** it may be a false alarm: the mod is loaded into the game and
  reads the pad, and some antivirus programs suspect any file that does so. **Do not turn your protection off.** Check that
  your file is the original (below); if it is, tell us the antivirus' name and the warning's name in
  [Issues](https://github.com/Lqpv/CarsVIMod/issues).
- **Download from here only:** this repository's Releases page is the only official place. Do not run a copy from any
  other site or channel.
- **Checking your file:** the release page shows a `sha256` number beside each file. Open PowerShell in your downloads
  folder, type `Get-FileHash .\CarsVIMod.exe` and compare the two: the same number means it is the original; if they
  differ, delete the file and download it again.
- **What runs on your computer:** `CarsVIMod.exe` when you open it, `CarsVIMod.dll` inside the game, and
  `CarsVIMod-Gauge.exe`, which draws the gauge and the menu over the game and closes with it. Nothing starts with Windows.
  All the source is here to read.

### The app

- **Home**: install and remove the mod; the runner's folder; and **Report**: one small text file with the logs and the state of your cars, without your name, for you to send to whoever helps. The app sends nothing by itself.
- **Features**: a preview of the mod's menu as it shows in the game. Move the mouse over the rows to read each option's
  note and click one to try it. A preview only: nothing changes in your game.
- **Gauge**: the gear gauge's style (dual, round, digital, sport, minimal), colour (6), size and opacity, dragged to any
  place on the screen. Saved at once; a running game follows within a second.
- **Workshop**: one editor with five workspaces at the top:
  - **Livery**: a whole livery on the car's 3D model, for the game's cars and for the ones you installed. Pick the car in
    the field at the top, turn it with the mouse, add pictures, text and ready shapes from the tool column, and order
    them in the layers panel. Undo and redo (Ctrl+Z, Ctrl+Y); the design is saved with its items. In the game: garage,
    Pro Builds, My Creations, My Livery.
  - **Stickers**: one sticker for the windscreen and up to 6 for the rear window, a picture or text (Arabic or English).
    With a car open the sticker shows on its glass in the preview at the size it has in the game. In the game: garage,
    Cosmetics, Decals, Front Window Custom or Rear Window Custom.
  - **Install**: turns a car model file into a car in the game in three steps (below).
  - **My cars**: the cars you installed, to edit or remove, and a button that installs all the older ones again.
  - **My rims**: the rims of your installed cars, and any rim you add from a file of its own (glb, gltf, obj, yft or ydr);
    rename or remove them.
  - **Gallery**: tried cars with their pictures and notes, from the [CarsVIMod showroom](https://github.com/Lqpv/CarsVIMod-Showroom).
    Pick a car: only its model is downloaded, and it opens in Install with its settings. The showroom holds the model and
    its settings only; the program builds the car on your own game.
- **Updates**: a word on the last version.
- **Settings**: the runner's folder, the game's files, and the advanced way of installing.
- **Designers**: guides for people who draw cars in Blender and other 3D programs (names, sizes, lamps, doors, cabin), PDF files downloaded from the [CarsVIMod showroom](https://github.com/Lqpv/CarsVIMod-Showroom/tree/main/guide).

Liveries and stickers show in the game after it is started again.

### Installing a car

**Formats:** glb, gltf or obj (what Blender or any 3D program exports), or a car in GTA V formats: a `yft` file (best the
`name_hi.yft`) with its `ytd` beside it (the car's pictures come from it), or an open (not encrypted) `dlc.rpf`.
**No Blender, nothing else to install.** Use a model you have the right to use.

1. **The model**: drop the file on the window, or click the box and pick it.
2. **The game car**: pick the car your model takes its engine, wheels and sound from. The best fits for your model's size
   come first, each with a mark: green fits, yellow has a note, red does not fit.
3. **Install**: press "Convert and install". With **"New car"** on, your model is added to the game as a car of its own
   under its own name and the game car stays as it is; with it off it takes the game car's place.

The rest is optional under **"More adjustments"**: size and direction, the number plate's place, collision, the game
car's parts, the model's parts, lights, and the check.

**In the game:** open the mod's menu (R1 + Right, or Home; change them on the app's Features page); its first row is **"My installed cars"**: pick one and it
appears with you in the driver's seat.

**What it does by itself:** fits the model's own rims with the game's tyres, works out the unit and
the direction, keeps the model at its real size and moves the game car's wheels to their place on it, sorts the parts
(paint the garage can recolour, trim, glass, lights, interior), keeps doors, bonnet and boot opening on their hinges, and
ties the body to the crash cage so it dents as the game's cars do.

**Limits:**
- Handling, sound and tyre size stay those of the game car you picked, so pick one near your model's size.
- A model's pictures are carried over from GTA V cars only (glb, gltf and obj files come out in their colours). Each
  installed car's pictures take the place of one livery picture of the game's (there are 24 places).
- Lights, door windows winding down and garage tuning on installed cars are still being improved and do not come out
  right on every model.
- No bikes.
- For advanced users: an option on the Settings page writes the car inside the game's own file,
  with a backup to restore it. It can break the game file, so keep a copy of the game files before using it.
- Working files and settings are in the `data` folder beside the app. When something fails, the details are in
  `data\last-run.log`.

### Controls

| Xbox | PlayStation | |
|---|---|---|
| B + X | Circle + Square | Manual on / off |
| B | Circle | Gear up |
| X | Square | Gear down |
| LB | L1 | Clutch |
| RB + → | R1 + → | The in-game menu (or Home on the keyboard); pick others on the app's Features page |

Works with XInput pads, with DualSense / DualShock 4 pads the runner reads itself (USB or Bluetooth), and with any pad the runner reads through SDL.

- **Gear gauge**: drawn over the game (full screen too) while you drive: gear, speed (the real one, from the game's physics), rpm, throttle
  and drive layout. Style, colours, size, opacity, place and speed unit are set on the menu's gauge page or the app's. It shows in a car and hides on foot or while the game is paused (it may
  still flicker now and then or hide late). `MANUAL6_OVERLAY=0` turns it off.
- **In-game menu** (R1 + → or Home): every row has an icon, and a line under the rows says what the selected one
  does. Drive layout, manual gearbox on / off, "Gauge and performance", which opens the gauge's page with the
  performance panel's settings, "Menu settings": the menu's place (left, centre, right) and size, and the language
  (Arabic or English) as the last row of the main page (A / ✕ or Enter opens, B / ○ or Escape goes back). While it is open its buttons do not reach the game
  (no phone).
- **Balance** (in the menu): sets the car up for the way you drive while you sit in it, and each change acts at once.
  Every car starts as the game has it until you change it.
  - **Weight**: its height, front or rear, right or left. **Tyres**: front and rear grip, and grip while leaning.
    **Differentials**: front, rear and centre locks. **Springs and dampers**: springs, dampers going down and coming
    back, and anti-roll bars, front and rear apart.
  - **Game's Drift Setup**: goes on and comes off from the menu without a garage, and your tyres stay as they are. For
    cars only.
  - **Game systems**: the reverse slide assist, the game's roll help (which turns a car with the steering when it flies
    or lies over), and the steering catch on two wheels.
  - **Save with a name**: several balances for each car, named by you (pad or keyboard), with the drive layout, the Drift
    Setup and the game systems in them; the first row goes through them. "Edit the saved one" saves changes to it,
    renames it or deletes it.
- **Quick shift** (in the menu, with the manual gearbox): the gear is in the moment the shift button is pressed, with no
  clutch work and no throttle cut, and any gear goes in at any speed, even first from fourth at full speed (the
  engine stops at its limiter and drags the driven wheels down). While it is off the game shifts its own way, and a
  downshift that would take the revs past the top is refused.
- **Garage tuning menu (beta)** (in the menu): opens the game's own car tuning menu wherever you are, without
  driving to the garage, and from the start of the game with no garage visited first. In the driver's seat,
  press it: the menu of CarsVIMod opens with the camera at your car in a few seconds, wherever you are
  and whichever garage you were in before. Pressing the row again while the menu is open closes it, and when
  the garage does not take the vehicle the row says so instead of hanging. Game build 1.0.2.1 only.
- **Every garage's options**: the game lists for your car only the options of the style of the garage you are in
  (street, race, muscle, lowrider, off-road and so on). With the mod any garage, and the menu opened from the
  in-game menu, lists the options of every style that fits your car. Game build 1.0.2.1 only.
- **Free garage** (in the menu, off by default): every garage item reads "FREE" and is bought with nothing taken
  from your money. Works in a real garage and in the garage menu opened from the mod's menu.
- **Any vehicle in garages** (in the menu, on by default): garages take the vehicles the game turns away, such as
  police and army ones, and tune them like any car. What each vehicle is offered is what the game has for it.
- **All garage options: unlocked or locked** (in the menu): one switch opens every garage's options and the Drift
  Setup on all cars (below), or locks them, and the lists are as the game has them. From the next time a garage
  opens; the ride height's row stays either way.
- **Drift Setup on all cars**: the Drift Setup in the Wheel Kit slot used to be offered on 13 cars only, and only in
  street garages. It is now offered on every car that has the Street Racing Setup in that slot, in any garage.
  Cars with no Wheel Kit slot at all, and motorbikes, are unchanged.
- **Ride height from the garage's own list**: the garage's WHEELS tab has a new row after the game's own,
  Suspensions. Open it like any other row and there are three choices: Front, Rear, and Front & Rear, each a
  square with the height in centimetres. Left and right move between them, up and down (arrow keys or the D-pad)
  raise and lower. The range is from 25 cm down to 25 cm up. Raising and lowering is a preview: the car moves at
  once and the number turns amber, and it is only set when you press X on the pad (or Enter, or the keyboard's
  buy key). Leave without pressing it and the car goes back as it was. A choice with no height set reads
  Not owned, a set one reads Applied. Setting is free and takes no money, and changes neither the wheels nor the
  look of the car; the height adds to whatever wheel kit is fitted, is kept per car model and is set again
  whenever you drive it, also after the game is closed. Game version 1.0.2.1 only, on cars that have a Wheel Kits
  slot.
- **Wheel position from the garage's own list**: under Suspensions there is a second row, Wheel Position, with two
  choices: Front and Rear. Up moves that axle (both its wheels) forward a centimetre a press, down moves it back, up
  to 50 cm either way. Made for a car whose body was swapped for another model and whose wheels no longer sit
  under the arches. As with the height: a preview until you press X (or Enter), kept per car model and set again
  whenever you drive it. The wheels move in the look and in the physics alike (the distance between the axles
  really changes), and every car of the same model on the road gets the same position.
- **Camber from the garage's own list**: a Camber row under Wheel Position, with Front and Rear. Down leans the
  tops of those wheels in (negative camber) half a degree a press, up leans them out, up to 15 degrees either way.
  A preview until you press X (or Enter), free, kept per car model, and added to the camber of whatever wheel kit
  is fitted. It changes your car only, not the other cars of the model.
- **Wheel spacing from the garage's own list**: a Wheel Spacing row under it, Front and Rear. Up moves those wheels
  out a centimetre a press (as spacers do), down moves them in, up to 30 cm either way. The wheels move in the look
  and in the physics alike (the car's track really changes), and it is kept per car model.
- **My Rims in the garage**: a section under Wheels, Rim Style, with the rim of every car you installed and any rim you
  added in the app, each with its picture and name, for every car. Up to 38 rims. The rim has to be modelled: one that
  is only a picture on a flat disc is not added.
- **Tyre size from the garage's own list**: a Tire Size row in the WHEELS tab under Tire Style, Front and Rear. Up
  makes the tyre bigger, a centimetre of its radius a press, down makes it smaller, from 10 cm less to 20 cm more; the
  rim keeps its size. The car rises and sinks with it, and it is kept per car model. On a car with worn wheels the
  row reads Not owned until the wheels are restored; the size is set and kept all the same.
- **Ride height, wheel position and tyre size on / off** (in the menu, Garage section): the "Ride height", "Wheel
  position" and "Tire size" switches. Turn one off and its row is gone from the garage and cars are back as they
  were; what you set is not lost and comes back when you turn it on. All are on to begin with. The "Wheel
  position" switch turns the Camber and Wheel Spacing rows on and off with it.
- **Performance** (in the menu): a panel by the gauge with the time from a standstill to 100 km/h (or 60 mph) and
  the best, the top speed, and the G force now and its peak. Turned on / off and reset on the menu's "Gauge and performance" page.
- **Power and torque** (on the menu's "Gauge and performance" page): a row by the gauge with the engine's horsepower and torque
  (Nm) now and their peaks, worked out from the game engine's torque and revs. On its own or with the panel.
- **Drive layout** (in the menu): all-wheel, rear-wheel or front-wheel drive for the car you drive, shown under the
  rpm (grey: the car's own, blue: switched). Back to the car's own with stock or when you drive another car.
  Cars of the same model nearby may drive the same way while it is switched. `MANUAL6_MENU_KEY` sets another menu
  key than Home (a virtual-key code, e.g. `0x76` for F7).
- `MANUAL6=0` turns the whole mod off. Log: `logs\manual6.log` beside the `mods` folder the mod is in.
- **Your own window stickers** (from the app): two new garage rows under Decals, windscreen and rear window, with
  the pictures and texts you put in the app's workshop (Stickers). Fitted like any garage sticker.
- **Your own livery** (from the app): the "Mystery Paint Job" item of the garage's My Creations row (the game's Willie's Creations, moved to the PRO BUILDS tab) becomes
  "My Livery" for a car you made a livery for on the app's "Liveries" page, and is drawn with your design on the car:
  over the game's paint when "Paint from the game" is ticked, over the whole car when it is not. Bought and fitted
  like any livery, and it stays on the car. Cars without a livery of yours are as they were, except that each livery
  over the game's paint borrows the "Mystery Paint Job" picture of one car you have no livery for (from the end of
  the list), so that car's item may look wrong.
- **Garage in Arabic** (in the menu, on the menu settings page): CarsVIMod's garage rows (ride height, wheel
  position, stickers) and your stickers' names in Arabic. Needs an Arabic translation mod; from the next time a
  garage opens.

### Driving changes

- No forced brake (and no brake lights) when the car slides backwards with the throttle held.
- Drive layout switch: the wheels' drive weights (`[wheel + 0x1188] + 4`), from which the drivetrain makes
  each wheel's share every frame.
- Engine torque kept after a spin: the clutch slips instead of the game cutting the drive, and the engine is
  not dragged to idle: it stays where the throttle holds it until the wheels catch up. The torque the game threw
  away now reaches the wheels.
- A clutch let out while the car still slides backwards (after a spin, the clutch or the handbrake let go, throttle held)
  bites as a real one does: the wheels get the engine's torque and what the engine gives up coming down, and from
  there each car spins its tyres or bogs by its own engine and gear.
- "Reverse slide assist" on the menu's Balance page (and saved with the balance) turns the three above off together (no forced brake, torque kept after a
  spin, the clutch biting while the car slides backwards): off, the game drives its own way and brakes the car to a
  stop first.
- A gear change no longer hangs while the clutch slips (it used to take one to three seconds in a drift).

### How it works

- The game image is found with `LdrRegisterDllNotification` (the runner maps it with `LoadLibraryExW`); the gearbox
  hooks go in before game code runs.
- Pad input: the runner's imports are redirected, whatever the runner is: `XInputGetState` for XInput pads,
  `CreateFileW` / `ReadFile` / `GetOverlappedResultEx` for the Sony HID reports (edited before the runner parses
  them), and `GetProcAddress` so that a runner reading pads through SDL3 gets the mod's `SDL_GetGamepadButton` /
  `SDL_GetGamepadAxis` (`src/sdl.rs`). `MANUAL6_SDL=0` leaves SDL alone.
- A runner is told by what its program holds (the mods switch `<NAME>_NO_MODS`), never by its name
  (`app/Runners.cs`).
- Installed cars: files in `mods\CarsVIMod\cars` are given to the game in place of its own files of the same name, and
  new cars are added to the game's car records at start-up (`src/cars/`). `CARSVIMOD_CARS=0` turns this part off.

### Notes

- `MANUAL6=0` turns the gearbox and garage part off, `CARSVIMOD_CARS=0` the installed cars, `MANUAL6_OVERLAY=0` the gauge
  and the menu.
- `MANUAL6_MENU_KEY` changes the menu's key from Home (a key number, for example `0x76` for F7).
- Logs beside the `mods` folder: `logs\manual6.log` and `logs\carsvimod-cars.log`.

### Build

```powershell
cargo build --release
copy target\release\CarsVIMod.dll package\
gauge\build.cmd
app\build.cmd
```

`gauge\build.cmd` builds the in-game display (`package\CarsVIMod\CarsVIMod-Gauge.exe`) and `app\build.cmd` builds
`CarsVIMod.exe`, both with the C# compiler that comes with Windows. `tools\measure.py <game files folder>`
remakes `app\cars.json`.

### Thanks

Game file format notes from vicerpf (MIT, Ethan Aldrich).

### License

All rights reserved, © 2026 Lqpv (see `LICENSE`). Free to download from here and use for yourself; the files you make
with the app from your own models are yours. No redistributing, re-uploading, publishing modified versions or
copying the code without written permission.

**No selling and no commercial use in any way, even for those permitted to copy the code or other source material.** The
only exception is an official letter of permission: a PDF issued and signed by the mod's developer, Lqpv, in person, that
states the commercial use allowed. A letter from anyone else is not valid. Messages and chats are not enough.

GTA VI and its names belong to their owners; CarsVIMod is not affiliated with or endorsed by them.

The app's typeface is IBM Plex Sans Arabic (© IBM Corp.), under the SIL Open Font License 1.1: see
`app/fonts/OFL.txt`.
