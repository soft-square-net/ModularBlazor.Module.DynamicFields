<div dir="rtl">

# الإشارة إلى منشور (النوع Reference)

[English](reference-kind.md)

تشير قيمة **Reference** إلى منشور آخر لدى المستأجر: قراءة ذات صلة، أو مصدر يستشهد به المنشور، أو السلسلة أو الملف الذي
ينتمي إليه. يختار المؤلفون المنشور، ولا يكتبون معرّفاً أبداً.

## القيمة

```json
{ "key": "<post id>", "text": "<the post's headline when it was picked>" }
```

هي عنصر من قائمة `content.posts` في وحدة المحتوى، فتعرض القوائم العنوان دون سؤال وحدة المحتوى. القيمة المتعددة مصفوفة
منها. لا يُحفظ غير ذلك: العنوان الإلكتروني والصورة والعنوان الحالي تأتي من وحدة المحتوى عند عرض الصفحة.

## الإعداد

```json
{ "key": "related", "label": "Related", "kind": "Reference", "multiple": true,
  "reference": { "postKinds": ["post.news", "post.reportage"], "relation": "Citation" } }
```

| الإعداد | المعنى |
|---|---|
| `postKinds` | أنواع المنشورات (مفاتيح الحقول الجذرية) التي يجوز أن يكون المنشور المشار إليه منها، 20 على الأكثر، كلٌّ مرة واحدة. تُختار في المنشئ من `dynamicfields.post-kinds`. غيابها أو فراغها: أي منشور. |
| `relation` | أين يضع JSON-LD المنشور: `Mentions` ← `mentions` (الافتراضي)، `Citation` ← `citation`، `IsPartOf` ← `isPartOf`. |

ليس للإشارة `schemaProperty` (يرفضها الخادم): علاقتها هي خاصيتها في schema.org. يمكن فهرستها `keyword` (معرّف المنشور)
أو `exists`.

المخططات المترجمة:

- JSON Schema: ‏`"x-reference": "post"` و`"x-post-kinds": [...]` و`"x-relation": "citation"`.
- اللهجة (2026-12، مفردات `reference`): ‏`"refKind": "post"` و`"postKinds": [...]` و`"relation": "citation"`.

## المنشئ والمحرر

- **المنشئ** (خطوة القيم ← الإعدادات): «أنواع المنشورات» (إكمال تلقائي من `dynamicfields.post-kinds`، أكثر من نوع؛
  الفراغ يعني أي منشور) و«العلاقة». تحل ملاحظة محل قائمة خاصية schema.org.
- **المحرر**: أداة اختيار القوائم في المنصة فوق `content.posts` (المنشورات الحية، الأحدث أولاً، بمرشحاتها)، ومرشح
  `Kind` فيها مثبت على الأنواع المختارة.

## التحقق

1. **الشكل**، في المحركين (القديم والمخطط، بالمشكلات نفسها): رموز عنصر القائمة `lookup-not-item` و`lookup-key`
   و`lookup-text` و`lookup-unknown-member`.
2. **جواب وحدة المحتوى** (`content.posts`، داخل العملية أو عبر البوابة؛ طلب واحد لكل مجموعة أنواع):

| الرمز | متى |
|---|---|
| `reference-not-found` | لم يُنشر قط منشور بهذا المعرّف. |
| `reference-not-of-kind` | المنشور ليس من الأنواع المختارة (`kinds` يذكرها). |
| `reference-unavailable` | تعذّر جواب وحدة المحتوى (غير مثبتة أو لا يمكن الوصول إليها): كل إشارة مشكلة، فلا يُقبل محتوى دون تحقق. |

المنشور الذي نُشر ثم أُلغي نشره ما زال يُحلّ (تجيب وحدة المحتوى عنه بعلامة «غير منشور»)، فلا تنكسر إشارة محفوظة.

## العرض (`DynamicFields.Rendering`)

يعرض العرضُ قيمة Reference على هيئة:

- `card` (الافتراضي): ‏`<article data-df-card data-df-role="reference" data-df-relation="…">` فيها صورة المنشور (`img`،
  أو `amp-img` بـ`layout="responsive"` في AMP، ويلزمه حجم الصورة)، وعنوانه مرتبطاً بالمنشور (`[data-df-card-title]`)
  وملخصه (`[data-df-card-summary]`، مقصوصاً إلى 240 حرفاً)؛
- `link`: العنوان مرتبطاً.

يعطي المضيف المنشورات في `RenderSources.Posts` (حسب المعرّف: `RenderPost(Title, Url, Summary, Image, Type, PublishedAt,
Live)`)، و`RenderNeeds.Collect(...).Posts` يسرد المعرّفات المطلوبة. المنشور الذي لا يعرفه المضيف يُعرض بالعنوان الذي
اختير به دون رابط؛ والمنشور غير الحي (`Live: false`، بعلامة `data-df-gone`) أو الإشارة داخل رابط آخر يُعرض عنوانها دون
رابط. نسّق البطاقة بمتغيرات السمة فقط (بلا ألوان خاصة بها).

## JSON-LD

كل قيمة Reference في المنشور، في الجذر أو في أي محتوى، توضع على المنشور تحت علاقتها:

```json
"citation": { "@type": "NewsArticle", "@id": "https://…/news/budget", "url": "https://…/news/budget", "headline": "Budget passes" }
```

يقبل `POST /content/jsonld` الحقل `references` (حسب معرّف المنشور: `JsonLdReference { url?, headline?, type? }` في
`DynamicFields.Contracts`)، ويقرأ `PageJsonLd` الحقل `RenderSources.Posts` (عنوان `http(s)` مطلق فقط). دونها تكون
الإشارة `CreativeWork` بالعنوان الذي اختيرت به، بلا عنوان إلكتروني.

</div>
