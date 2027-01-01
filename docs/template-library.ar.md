# مكتبة القوالب: ما تقدّمه DynamicFields

قوالب الحقول في مكتبة المصمم هي طرق عرض DynamicFields. تملك DynamicFields بياناتها وصلاحياتها، ويصل إليها
المصمم وغيره من الوحدات عبر قائمة الاختيار `dynamicfields.displays` ونافذتين مسجَّلتين فقط ([English](template-library.md)).

## بيانات طريقة العرض

كلها اختيارية، وتُحفظ في المسودة وفي كل مراجعة منشورة، فتتبع المراجعات مثل الأشجار:

| الحقل | الشكل | القيود |
| --- | --- | --- |
| `description` | `{ "ar": "…", "en": "…" }` | حتى ٣٠٠ حرف لكل لغة |
| `tags` | `["مقال-طويل", "photo"]` | حتى ١٢ وسمًا؛ كلمات من حروف (أي خط) وأرقام بينها `-`؛ تُحوَّل إلى حروف صغيرة |
| `previewAssetId` | معرّف ملف من Storage (GUID) | صورة معاينة مختارة؛ بدونها ترسم المكتبة معاينة حية أو هيكلية |

`origin` لا يُخزَّن: `starter` (ثبّتتها حزمة النظام)، `mine` (أنشأها المستخدم الحالي)، `tenant` (غير ذلك).

## الصلاحية `dynamicfields.displays.draft`

تسمح بإنشاء طريقة عرض جديدة مسودةً فقط (`POST /fields/{key}/displays`)، دون تعديل طريقة موجودة أو نشرها.
`dynamicfields.displays` تشملها. تُعطى للأدوار الافتراضية التي تملك `contentdesigner.arrange` (المصمم، محرر الديسك).
لا تفحص DynamicFields أي صلاحية من Content Designer.

## النافذة `Module.DynamicFields/pick-display` (`picker:display`)

تحتاج `dynamicfields.read`. تُفتح بالعربية ومن اليمين إلى اليسار حين تكون الواجهة عربية.

```jsonc
// المعاملات: PickerParameters
{ "multiple": false, "selected": ["block.image/card"], "values": ["block.image"] } // values[0]: مفتاح الحقل (مطلوب)
// النتيجة: PickerResult
{ "ids": ["block.image/side-by-side"],
  "items": [{ "id": "block.image/side-by-side", "text": "جنبًا إلى جنب", "detail": "side-by-side" }] }
```

المعرّفات بالشكل `{field}/{display}`، وهي مفاتيح `dynamicfields.displays`. الإلغاء لا يعيد نتيجة.

## النافذة `Module.DynamicFields/save-display-draft` (`editor:display-draft`)

تحتاج `dynamicfields.displays.draft` أو `dynamicfields.displays`. يعدّل المستخدم العنوانين والوصف والوسوم، ثم
تُنشأ مسودة ولا تُنشر.

```jsonc
// المعاملات
{ "field": "block.image",
  "trees": { "default": { "kind": "stack" }, "amp": { } },   // أو "tree": { ... } تُحفظ شجرةً افتراضية
  "title": { "ar": "جنبًا إلى جنب", "en": "Side by side" },  // عنوانان مقترحان
  "description": { "ar": "…" }, "tags": ["long-read"],        // اختياريان
  "key": null,                                                 // اختياري؛ بدونه يُشتق من العنوان الإنجليزي
  "culture": "ar", "dir": "rtl" }                              // اختياريان؛ الافتراضي ثقافة الواجهة
// النتيجة
{ "field": "block.image", "key": "side-by-side", "id": "block.image/side-by-side",
  "title": { "ar": "جنبًا إلى جنب", "en": "Side by side" }, "published": false }
```

## المعاينة الهيكلية

`DynamicFields.Rendering` فيها `SkeletonRenderer` والمكوّن `<DisplaySkeleton>`: يرسمان شجرة العرض عناصرَ نائبة في
المتصفح (أشرطة للنص، ومربعات للصور بنسبتها، والحاويات بتخطيطها)، بالعربية ومن اليمين إلى اليسار افتراضيًا.
