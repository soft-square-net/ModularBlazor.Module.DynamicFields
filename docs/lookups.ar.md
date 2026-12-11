# قوائم الاختيار (Lookups)

تعلن الوحدة ثلاث قوائم اختيار من قوائم المنصة في `Web/Lookups/DynamicFieldsLookups.cs` (من نوع `ILookupModule`). بها
تختار الوحدات الأخرى مفاتيح الحقول وطرق العرض بأدوات الاختيار في MudTail، بدل أن تكتبها بيدها. تقدّمها المنصة على
`/api/dynamicfields/lookups/{name}`، ومعها `/keys` و`POST /query`.

| القائمة | ما تعرضه | المفتاح / النص | المرشِّحات | الأعمدة |
| --- | --- | --- | --- | --- |
| `dynamicfields.post-kinds` | الحقول المنشورة التي يكون أحدث إصدار منها جذرًا، أي أنواع المنشورات | مفتاح الحقل (`post.news`) / العنوان | `SchemaType` | `UrlPrefix`، `SchemaType` |
| `dynamicfields.fields` | كل حقل منشور، الجذور والكتل | مفتاح الحقل / العنوان | `Root` (صحيح: أنواع المنشورات، خطأ: الكتل)، `SchemaType` | `LatestVersion`، `SchemaType` |
| `dynamicfields.displays` | طرق العرض المنشورة للحقول المنشورة، ومسودات المستخدم نفسه التي لم تُنشر قط؛ `ParentField` هو مفتاح الحقل (من `post-kinds` أو `fields`) | `{field}/{display}` (`post.news/card`) / العنوان: العربي، وإلا الإنجليزي، وإلا مفتاح طريقة العرض (`Text("en")` يفضّل الإنجليزي) | `?parent=`، `Field`، `Tags`، `Views`، `AmpReady`، `Origin`، `Published` | `Key`، `Field`، `Tags`، `Views`، `AmpReady`، `Origin`، `PreviewUrl` (مخفي)، `Published` |
| `dynamicfields.display-tags` | وسوم طرق العرض التي تسردها `dynamicfields.displays` | الوسم / الوسم | — | — |

- تحتاج القوائم الثلاث إلى الصلاحية `dynamicfields.read`، ولا تُظهر إلا بيانات المستأجر نفسه.
- في قائمتَي الحقول يجري البحث في العنوان والمفتاح، والترتيب بالعنوان. وفي طرق العرض يجري البحث في العنوانين والمفتاح،
  والترتيب بالمفتاح.
- لا يظهر حقل ولا طريقة عرض لم يُنشرا قط.
- يرشّح قائمة المنشورات في Module.Content نوعَ المنشور بـ `valueLookup: "dynamicfields.post-kinds"`، فلا تغيّر هذا الاسم.
- تقرأ قائمتا الحقول أعمدة موجودة في جدول `fields` (`Title` و`SchemaType` و`PublishedUrlPrefix` و`LatestVersion`)
  عبر `Source(...)` (الصف `FieldLookupRow`). لا يُقرأ JSON، ولا يُحمَّل شيء في الذاكرة، ولم تلزم أي ترحيلة (migration).
- تقرأ `dynamicfields.displays` العمودين `displays.PublishedTitleAr` و`PublishedTitleEn`. يملؤهما نشرُ طريقة العرض من
  عنوان مراجعتها (`ar`، وإلا أول `ar-*`؛ وكذلك `en`). تضيفهما الترحيلة `AddDisplayTitles`، وتملؤهما لطرق العرض الموجودة
  من نصَّي `ar` و`en` في أحدث مراجعة. يستعملها منتقي طريقة العرض في مواضع ContentDesigner، والصيغ المسموحة في Readers.
- `Root` هو حال أحدث إصدار منشور: يكون `PublishedUrlPrefix` موجودًا متى كان ذلك الإصدار جذرًا، وفقط حينها.
- العنوان ونوع schema.org يؤخذان من أعمدة المسودة. هما نفسهما في أحدث إصدار، إلا إذا كانت هناك مسودة تغيّرهما ولم
  تُنشر بعد.
- لعنوان الحقل لغة واحدة، فلا يوجد نص عربي منفصل (`Text("ar", ...)`). أضِفه إذا صارت للحقول عناوين مترجمة.
- **المفاتيح القديمة.** لا يُحذف حقل منشور أبدًا، ولا تزول إصداراته. لذلك يبقى كل مفتاح عرضته `dynamicfields.fields`
  قابلًا للحل عبر `/keys` بعنوانه. لا يُحذف إلا حقل لم يُنشر قط، ولم يظهر في القائمة أصلًا.
- طريقة العرض المحذوفة لا تُحل بعد ذلك في `dynamicfields.displays`.
- النوع الذي لم يعد أحدث إصدار منه جذرًا يخرج من `post-kinds`. محرك المنصة يطبّق المرشِّح الثابت على `/keys` أيضًا،
  فلا يُحل هناك كذلك. لكنه يبقى قابلًا للحل في `dynamicfields.fields`.

## مكتبة القوالب

- يُكتب العمودان `Tags` و`Views` بالشكل `|a|b|`، فالبحث عن وسم بعينه هو `Tags contains "|long-read|"`.
- `Origin` مشتق لكل مستخدم: `starter` (ثبّتتها حزمة النظام)، أو `mine` (أنشأها المستخدم نفسه)، أو `tenant`.
- `PreviewUrl` هو `/api/storage/public/{tenant}/{fileId}/preview`، ولا تظهر الصورة إلا إذا كان الملف عامًا.
- البحث في `displays` يطوي الحروف العربية (`FoldArabic()`): أ/إ/آ←ا، ة←ه، ى←ي، ؤ←و، ئ←ي، بلا تشكيل ولا تطويل. المرشّحات لا تُطوى. انظر [template-library.ar.md](template-library.ar.md).
