# اقرا ده الأول — NexusCRM

ده ملف واحد. لو قريت اللي فيه، تبقى عارف المشروع ده بيعمل إيه، وإيه اللي فيه مش بسيط، وإيه اللي
لسه ناقص. الباقي تفاصيل تقراها وقت ما تحتاجها.

## إيه هو

API لـ CRM متعدد المستأجرين (multi-tenant): قاعدة بيانات واحدة، حسابات كتير، وكل حساب معزول عن
التاني **من جوه طبقة البيانات**، مش بـ`where` ممكن حد ينساها.

.NET 11 · ASP.NET Core Minimal APIs · EF Core 11 · PostgreSQL · Redis · xUnit

## الأربع قرارات اللي بتحمل التصميم

**١) المستأجر جوه التوكن، والفلتر في الاستعلام.**
`AppDbContext` بيحط global query filter على كل كيان `ITenantScoped` ويقارن بـ`CurrentTenantId`.
لو مفيش مستأجر، القيمة `Guid.Empty` - يعني **صفر صفوف**، مش كل الصفوف. و`SaveChanges` بيرفض يكتب
صف لمستأجر تاني أو ينقل صف بين مستأجرين. العميل ما يقدرش يختار المستأجر: مفيش header ولا query
ولا حقل في الـbody.

**٢) الـendpoint بيطلب permission، مش role.**
المصفوفة كلها في `RolePermissions` في مكان واحد. كل endpoint بيقول
`RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))`. وتيست الوحدة بيمشي على كل
(role × permission) وبيتأكد من الاتجاهين: إنه مسموح، وإنه مرفوض.

**٣) الكتابة الحرجة محتاجة `Idempotency-Key`.**
إنشاء contact، إنشاء deal، تغيير مرحلة deal. نفس المفتاح ونفس الـbody بيرجع الرد المحفوظ مع
`Idempotent-Replay: true` وما بيعملش حاجة جديدة. نفس المفتاح بجسم مختلف = 409.

**٤) الداتابيز هي مصدر الحقيقة للـqueue.**
الـjob صف في `jobs` + رسالة في Redis. الـworker بيقرا الصف، يحدد المستأجر من الصف قبل أي لمسة،
يعيد المحاولة بـbackoff، وأول ما يقوم بيعيد إدخال كل الصفوف اللي لسه queued. لو Redis ضاع، اللي
بيضيع وقت مش شغل. ولو مفيش Redis خالص، التطبيق بيشتغل بالـin-process fallback.

## إيه اللي متثبت، وبإيه

- **build نضيف** على .NET 11 (SDK 11.0.101) و`TreatWarningsAsErrors` شغال: صفر warnings.
- **٧٨ تيست وحدة** أخضر.
- **١٩ تيست تكامل** أخضر على PostgreSQL حقيقي (Neon): عزل المستأجرين، رفض الـRBAC، الـidempotency،
  الـjobs، الكاش.
- **٢٢ فحص E2E** على الموقع الشغال نفسه (`scripts/e2e.sh`): تسجيل، دخول، كتابة وإعادة كتابة،
  دورة صفقة كاملة، وتقرير، وبعدين مستأجر تاني بيحاول يوصل لأي حاجة من الأول - وكل محاولة 404.
- **منشور:** `http://nexuscrm.tryasp.net` — `/health/ready` بيقول `Healthy` والداتابيز متصلة.
  (HTTPS: الخطة المجانية على MonsterASP محتاجة تذكرة دعم لتفعيل الشهادة - التذكرة مفتوحة.)

## جرّبه في دقيقة

```bash
BASE=http://nexuscrm.tryasp.net
curl -s $BASE/health/ready
curl -s -X POST $BASE/api/v1/auth/register -H 'Content-Type: application/json' \
  -d '{"tenantName":"Demo","email":"me@demo.test","password":"DemoPass!123","fullName":"Me"}'
```

بعد كده `/scalar/v1` فيه كل الـendpoints وانت بتجربها من المتصفح. وفيه حساب ديمو جاهز لو
`Seed__Enabled` مفعّل.

## إيه اللي لسه ناقص (بصراحة)

1. **CI مكتوب بس ما اشتغلش**: دقايق GitHub Actions على الحساب خلصت لحد ١ يناير ٢٠٢٧.
2. **HTTPS على الموقع**: تذكرة دعم مفتوحة؛ لحد ما تتقفل، الموقع بيشتغل على http.
3. **مفيش lockout للحساب** ومفيش تأكيد إيميل (شوف `docs/security-review.md` - فيه ٧ نقاط مفتوحة
   مكتوبة بالاسم).
4. **Redis مش متظبط على الاستضافة**، فالتطبيق شغال بالـin-process queue وcache: صح لنسخة واحدة،
   غلط لو بقوا اتنين.

## الملفات

- `docs/architecture.md` — التصميم والقرارات والـpipeline.
- `docs/api-contract.md` — كل endpoint، الصلاحية المطلوبة، وأمثلة.
- `docs/security-review.md` — إيه اللي متطبق وإيه اللي لسه مفتوح.
- `docs/deployment.md` — المتغيرات وخطوات النشر على MonsterASP وDocker.
- `scripts/e2e.sh` — الفحص الشامل على نسخة شغالة.
