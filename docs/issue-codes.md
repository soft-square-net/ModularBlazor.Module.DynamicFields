# Issue codes

[العربية](issue-codes.ar.md)

Every problem DynamicFields reports about content carries a stable `code` and the `args` its text needs, beside the
`message` it always had:

```json
{ "path": "/content/headline", "message": "«العنوان» من 110 حرفاً على الأكثر.",
  "code": "max-length", "args": { "label": "العنوان", "max": "110" } }
```

- `message` is written on the server in the request's language: Arabic when the request's UI culture is Arabic
  (`Accept-Language: ar`, or `?culture=ar`; the platform's default), English otherwise. A client that shows only
  `message` needs no change.
- `code` never changes meaning and is never translated: switch on it to show your own text, an icon or a link. A code is
  never renamed or reused; a new kind of problem gets a new code.
- `args` are the values the text names, as text that does not depend on the culture (numbers as `120` or `1.5`, lists
  joined with `, `). `label` is the property's label as the field gives it.

They come back from `POST /content/validate` (issues and warnings), `POST /content/validate-node` (the editor's check
while typing, E4), `POST /content/translations/validate` and JSON-LD's skipped nodes. Old producers may still send an
issue without a code (`code` is then null).

The list, made from `IssueCodes` in `WebApi.Modules.DynamicFields.Core` (a unit test keeps it in step; run the unit tests
with `DF_UPDATE_DOCS=1` to rewrite it):

<!-- codes -->
| Code | English | العربية |
| --- | --- | --- |
| `too-many-nodes` | A post has at most {max} nodes. | يتسع المنشور لـ {max} عقدة على الأكثر. |
| `too-deep` | Content nests at most {max} levels. | يتداخل المحتوى حتى {max} مستويات على الأكثر. |
| `field-not-published` | Field '{field}' version {version} is not published. | الإصدار {version} من الحقل «{field}» غير منشور. |
| `not-root` | Field '{field}' cannot be a post's root. | لا يمكن أن يكون الحقل «{field}» جذر منشور. |
| `child-not-allowed` | '{parent}' cannot contain '{field}'. | لا يمكن أن يحتوي «{parent}» على «{field}». |
| `child-version` | '{parent}' version {parentVersion} contains '{field}' version {pinned}, not {version}. | يحتوي الإصدار {parentVersion} من «{parent}» على الإصدار {pinned} من «{field}»، لا الإصدار {version}. |
| `too-few-children` | '{field}' needs at least {min} '{child}' (has {count}). | يحتاج «{field}» إلى {min} من «{child}» على الأقل (الموجود {count}). |
| `too-many-children` | '{field}' holds at most {max} '{child}' (has {count}). | يتسع «{field}» لـ {max} من «{child}» على الأكثر (الموجود {count}). |
| `child-missing` | A child node is missing. | توجد عقدة فرعية مفقودة. |
| `node-id-invalid` | A node id is 1 to {max} characters, without spaces around it. | معرّف العقدة من 1 إلى {max} حرفاً، بلا مسافات حوله. |
| `node-id-reserved` | '{id}' is the root's key in overlays, not a node id. | «{id}» هو مفتاح الجذر في الطبقات، وليس معرّف عقدة. |
| `node-id-twice` | Node id '{id}' is used twice (also at '{other}'). | معرّف العقدة «{id}» مستخدم مرتين (وأيضاً في «{other}»). |
| `node-id-twice-root` | Node id '{id}' is used twice (also at the root). | معرّف العقدة «{id}» مستخدم مرتين (وأيضاً في الجذر). |
| `content-not-object` | Content is a JSON object. | المحتوى كائن JSON. |
| `unknown-value` | '{field}' has no value '{name}'. | ليس للحقل «{field}» قيمة «{name}». |
| `required` | {label} is required. | «{label}» مطلوب. |
| `not-list` | {label} is a list. | «{label}» قائمة. |
| `list-empty` | {label} needs at least one value. | «{label}» يحتاج إلى قيمة واحدة على الأقل. |
| `too-many-values` | {label} has at most {max} values. | «{label}» يتسع لـ {max} قيم على الأكثر. |
| `not-text` | {label} is text. | «{label}» نص. |
| `min-length` | {label} has at least {min} characters. | «{label}» من {min} أحرف على الأقل. |
| `max-length` | {label} has at most {max} characters. | «{label}» من {max} حرفاً على الأكثر. |
| `not-integer` | {label} is a whole number. | «{label}» عدد صحيح. |
| `not-number` | {label} is a number. | «{label}» رقم. |
| `minimum` | {label} is at least {min}. | «{label}» لا يقل عن {min}. |
| `maximum` | {label} is at most {max}. | «{label}» لا يزيد على {max}. |
| `not-boolean` | {label} is true or false. | «{label}» صواب أو خطأ. |
| `not-date` | {label} is a date, yyyy-MM-dd. | «{label}» تاريخ بالصيغة yyyy-MM-dd. |
| `not-date-time` | {label} is a date and time with its offset (ISO 8601, e.g. 2026-11-21T09:30:00+02:00). | «{label}» تاريخ ووقت مع فرق التوقيت (ISO 8601، مثل 2026-11-21T09:30:00+02:00). |
| `not-url` | {label} is an http or https address. | «{label}» عنوان http أو https. |
| `not-option` | {label} is one of: {options}. | «{label}» واحد من: {options}. |
| `not-id` | {label} is an id of 1 to {max} characters. | «{label}» معرّف من 1 إلى {max} حرفاً. |
| `not-user-id` | {label} is a user id of 1 to {max} characters. | «{label}» معرّف مستخدم من 1 إلى {max} حرفاً. |
| `pattern` | {label} is not in the expected format. | «{label}» ليس بالصيغة المتوقعة. |
| `min-items` | {label} needs at least {min} values. | يحتاج «{label}» إلى {min} قيم على الأقل. |
| `max-items` | {label} takes at most {max} values. | يقبل «{label}» {max} قيم على الأكثر. |
| `earliest` | {label} is on or after {min}. | «{label}» في {min} أو بعده. |
| `latest` | {label} is on or before {max}. | «{label}» في {max} أو قبله. |
| `file-type` | {label} takes only {extensions}. | «{label}» يقبل ⁨{extensions}⁩ فقط. |
| `file-too-small` | {label} must be at least {min}. | يجب ألا يقل حجم «{label}» عن ⁨{min}⁩. |
| `file-too-large` | {label} must be at most {max}. | يجب ألا يزيد حجم «{label}» على ⁨{max}⁩. |
| `image-too-narrow` | {label} needs at least {min} px width. | يحتاج «{label}» إلى عرض {min} بكسل على الأقل. |
| `image-too-short` | {label} needs at least {min} px height. | يحتاج «{label}» إلى ارتفاع {min} بكسل على الأقل. |
| `after` | {label} must be after {other}. | يجب أن يكون «{label}» بعد «{other}». |
| `on-or-after` | {label} must be on or after {other}. | يجب أن يكون «{label}» في يوم «{other}» أو بعده. |
| `before` | {label} must be before {other}. | يجب أن يكون «{label}» قبل «{other}». |
| `on-or-before` | {label} must be on or before {other}. | يجب أن يكون «{label}» في يوم «{other}» أو قبله. |
| `greater-than` | {label} must be more than {other}. | يجب أن يكون «{label}» أكبر من «{other}». |
| `at-least` | {label} must be at least {other}. | يجب ألا يقل «{label}» عن «{other}». |
| `less-than` | {label} must be less than {other}. | يجب أن يكون «{label}» أصغر من «{other}». |
| `at-most` | {label} must be at most {other}. | يجب ألا يزيد «{label}» عن «{other}». |
| `same-as` | {label} must be the same as {other}. | يجب أن يطابق «{label}» قيمة «{other}». |
| `different-from` | {label} must be different from {other}. | يجب أن يختلف «{label}» عن «{other}». |
| `lookup-not-item` | {label} is an item of a list: { "key": …, "text": … }. | «{label}» عنصر من قائمة: { "key": …, "text": … }. |
| `lookup-unknown-member` | {label} has no '{name}'. | ليس لـ«{label}» «{name}». |
| `lookup-path-too-long` | {label}'s path is a list of at most {max} items above it. | مسار «{label}» قائمة من {max} عناصر على الأكثر فوقه. |
| `lookup-path-item` | {label}'s path holds items { key, text }. | مسار «{label}» يضم عناصر { key, text }. |
| `lookup-key` | {label}: the key is text of 1 to {max} characters. | «{label}»: المفتاح نص من 1 إلى {max} حرفاً. |
| `lookup-text` | {label}: the text is at most {max} characters. | «{label}»: النص من {max} حرفاً على الأكثر. |
| `lookup-unavailable` | {label}: the list could not be checked. {reason} | «{label}»: تعذّر التحقق من القائمة. {reason} |
| `lookup-not-in-list` | {label}: '{key}' is not in the list. | «{label}»: «{key}» ليس في القائمة. |
| `lookup-not-in-field-list` | {label}: '{key}' is not in the list for this field. | «{label}»: «{key}» ليس في قائمة هذا الحقل. |
| `lookup-parent-first` | {label}: choose the value of '{parent}' first. | «{label}»: اختر قيمة «{parent}» أولاً. |
| `lookup-wrong-parent` | {label}: '{text}' does not belong to the value chosen above it. | «{label}»: «{text}» لا يتبع القيمة المختارة فوقه. |
| `lookup-too-deep` | {label} goes at most {max} levels deep. | «{label}» يصل إلى {max} مستويات عمقاً على الأكثر. |
| `lookup-not-under-root` | {label}: '{text}' is not under the field's starting item. | «{label}»: «{text}» ليس تحت عنصر البداية في الحقل. |
| `lookup-not-under-parent` | {label}: '{text}' is not under the item above it. | «{label}»: «{text}» ليس تحت العنصر الذي فوقه. |
| `lookup-not-leaf` | {label}: choose a more specific item than '{text}'. | «{label}»: اختر عنصراً أدق من «{text}». |
| `terms-unavailable` | {label}: the terms could not be checked. {reason} | «{label}»: تعذّر التحقق من المصطلحات. {reason} |
| `term-not-in-vocabulary` | {label}: '{term}' is not a term of the vocabulary '{vocabulary}'. | «{label}»: «{term}» ليس من مصطلحات المخطط «{vocabulary}». |
| `users-unavailable` | {label}: the people could not be checked. {reason} | «{label}»: تعذّر التحقق من الأشخاص. {reason} |
| `user-not-member` | {label}: '{user}' is not a member of this tenant. | «{label}»: «{user}» ليس عضواً في هذا المستأجر. |
| `reference-unavailable` | {label}: the posts could not be checked. {reason} | «{label}»: تعذّر التحقق من المنشورات. {reason} |
| `reference-not-found` | {label}: '{key}' is not a published post. | «{label}»: «{key}» ليس منشوراً سبق نشره. |
| `reference-not-of-kind` | {label}: '{key}' is not a published post of the kinds it takes: {kinds}. | «{label}»: «{key}» ليس منشوراً سبق نشره من الأنواع التي تقبلها هذه القيمة: {kinds}. |
| `not-embed` | {label} is the https address of a post or a video, at most {max} characters. | «{label}» عنوان https لمنشور أو مقطع فيديو، بحد أقصى {max} حرفاً. |
| `embed-unknown` | {label}: '{url}' is not the address of a post or a video the embeds know (a tweet, a YouTube video, an Instagram post, a Facebook video). | «{label}»: «{url}» ليس عنوان منشور أو فيديو تعرفه التضمينات (تغريدة، فيديو يوتيوب، منشور إنستغرام، فيديو فيسبوك). |
| `embed-not-in-field` | {label} takes only {providers}; '{url}' is from {provider}. | «{label}» لا تقبل إلا {providers}؛ و«{url}» من {provider}. |
| `embed-not-allowed` | {label}: this site does not allow embeds from {provider}. | «{label}»: لا يسمح هذا الموقع بالتضمين من {provider}. |
| `withdrawn` | {label}: the file was withdrawn. Replace it before publishing. | «{label}»: سُحب الملف. استبدله قبل النشر. |
| `withdrawn-unknown-member` | {label} (withdrawn) has no '{name}'. | ليس لـ«{label}» (المسحوب) «{name}». |
| `withdrawn-not-object` | {label} (withdrawn): 'withdrawn' is { reason, at }. | «{label}» (المسحوب): «withdrawn» هو { reason, at }. |
| `withdrawn-reason` | {label} (withdrawn): the reason is one of: {reasons}. | «{label}» (المسحوب): السبب واحد من: {reasons}. |
| `withdrawn-at` | {label} (withdrawn): 'at' is a date and time (ISO 8601). | «{label}» (المسحوب): «at» تاريخ ووقت (ISO 8601). |
| `withdrawn-item-id` | {label} (withdrawn): 'itemId' is an id of 1 to {max} characters. | «{label}» (المسحوب): «itemId» معرّف من 1 إلى {max} حرفاً. |
| `withdrawn-media-id` | {label} (withdrawn): 'mediaId' is an id of 1 to {max} characters, or null. | «{label}» (المسحوب): «mediaId» معرّف من 1 إلى {max} حرفاً، أو null. |
| `withdrawn-size` | {label} (withdrawn): '{name}' is a whole number of pixels, 1 to {max}. | «{label}» (المسحوب): «{name}» عدد صحيح من البكسلات، من 1 إلى {max}. |
| `withdrawn-both-sizes` | {label} (withdrawn): give both 'width' and 'height', or neither. | «{label}» (المسحوب): أعطِ «width» و«height» معاً، أو لا تعطِ أياً منهما. |
| `style-not-object` | Style is a JSON object. | التنسيق كائن JSON. |
| `unknown-style` | '{field}' has no style '{name}'. | ليس للحقل «{field}» تنسيق «{name}». |
| `breakpoints` | Breakpoints are {breakpoints}. | نقاط التحول هي {breakpoints}. |
| `style-token` | {label} is one of: {values}. | «{label}» واحد من: {values}. |
| `style-token-responsive` | {label} is one of: {values}, or one per breakpoint. | «{label}» واحد من: {values}، أو واحد لكل نقطة تحول. |
| `translation-language` | The language is a BCP 47 tag such as ar, en or en-GB. | اللغة وسم BCP 47 مثل ar أو en أو en-GB. |
| `translation-no-node` | The content has no node '{id}'. | ليس في المحتوى عقدة «{id}». |
| `not-translated` | {label} is not translated. | «{label}» لا يُترجم. |
| `translation-missing` | The translation of {label} is missing: leave the key out instead. | ترجمة «{label}» مفقودة: احذف المفتاح بدلاً من ذلك. |
| `translation-hash` | The translation of {label} needs the hash of its source value. | ترجمة «{label}» تحتاج إلى بصمة قيمتها الأصلية. |
| `translation-not-list` | {label} is a list of texts. | «{label}» قائمة نصوص. |
| `translation-empty` | The translation of {label} is empty: leave it out instead. | ترجمة «{label}» فارغة: احذفها بدلاً من ذلك. |
| `migration-from-version` | The migration is written from version {from}, but it must start from version {expected}. | الترحيل مكتوب من الإصدار {from}، لكن يجب أن يبدأ من الإصدار {expected}. |
| `migration-first-version` | A field's first version has nothing to migrate from: remove the migration. | لا يوجد ما يُرحَّل منه في الإصدار الأول للحقل: احذف الترحيل. |
| `migration-op-unknown` | '{op}' is not an operation; use one of: {ops}. | «{op}» ليست عملية؛ استخدم إحدى: {ops}. |
| `migration-needs` | {op} needs {member}. | تحتاج {op} إلى {member}. |
| `migration-path-invalid` | '{path}' is not a value path: keys joined by '/'. | «{path}» ليس مسار قيمة: مفاتيح يفصل بينها '/'. |
| `migration-scope-invalid` | The scope is content or style, not '{scope}'. | النطاق هو content أو style، وليس «{scope}». |
| `migration-no-value` | There is no value '{key}' at this step: version {version} has none, or an earlier operation moved it. | لا توجد قيمة «{key}» في هذه الخطوة: ليست في الإصدار {version}، أو نقلتها عملية سابقة. |
| `migration-not-in-new` | The new version has no value '{key}'. | لا يحتوي الإصدار الجديد على القيمة «{key}». |
| `migration-same-path` | '{path}' is moved onto itself. | «{path}» منقولة إلى نفسها. |
| `migration-rename-parent` | A rename keeps the value where it is, so '{from}' and '{to}' need the same parent; use move. | إعادة التسمية تُبقي القيمة في مكانها، لذا يجب أن يكون لـ«{from}» و«{to}» الأصل نفسه؛ استخدم النقل. |
| `migration-target-twice` | '{path}' is written twice (also by operation {other}). | «{path}» مكتوبة مرتين (أيضاً بالعملية {other}). |
| `migration-target-kept` | '{key}' still holds its own value: drop or move it before writing to it. | ما زالت «{key}» تحمل قيمتها: احذفها أو انقلها قبل الكتابة فيها. |
| `migration-kind-unknown` | convert takes one of: {kinds}; not '{kind}'. | يقبل التحويل أحد: {kinds}؛ وليس «{kind}». |
| `migration-default-kind` | The default of {label} is not a {kind} value. | القيمة الافتراضية لـ«{label}» ليست من نوع {kind}. |
| `migration-needs-default` | {label} is required in the new version and nothing fills it: add a setDefault. | «{label}» مطلوبة في الإصدار الجديد ولا شيء يملؤها: أضف قيمة افتراضية (setDefault). |
| `migration-may-be-missing` | {label} is required, but '{key}' it comes from is optional: add a setDefault after it. | «{label}» مطلوبة، لكن «{key}» التي تأتي منها اختيارية: أضف بعدها قيمة افتراضية (setDefault). |
| `migration-left-over` | '{key}' is not in the new version: drop it or move it. | «{key}» ليست في الإصدار الجديد: احذفها أو انقلها. |
| `migration-child-old` | Version {version} cannot contain '{field}'. | لا يمكن أن يحتوي الإصدار {version} على «{field}». |
| `migration-child-new` | The new version cannot contain '{field}'. | لا يمكن أن يحتوي الإصدار الجديد على «{field}». |
| `migration-target-taken` | '{path}' already holds a value, so '{from}' was left where it is. | «{path}» تحمل قيمة بالفعل، لذا تُركت «{from}» في مكانها. |
| `migration-not-object` | '{path}' is not an object, so nothing can be put under it. | «{path}» ليست كائناً، لذا لا يمكن وضع شيء تحتها. |
| `migration-not-splittable` | '{path}' cannot be split this way, so it was left as it is. | لا يمكن تقسيم «{path}» بهذه الطريقة، لذا تُركت كما هي. |
| `migration-split-extra` | '{path}' had {count} parts for {targets} targets; the rest was dropped. | كان في «{path}» {count} أجزاء لـ{targets} أهداف؛ حُذف الباقي. |
| `migration-not-convertible` | '{path}' could not be converted to {kind}, so it was left as it is. | تعذّر تحويل «{path}» إلى {kind}، لذا تُركت كما هي. |
| `migration-list-cut` | '{path}' held {count} values; only the first was kept. | كانت «{path}» تحمل {count} قيم؛ أُبقي الأول فقط. |
<!-- /codes -->
