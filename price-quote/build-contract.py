# -*- coding: utf-8 -*-
"""مولّد عقود سنبلة (.docx) للشركات بالهوية البصرية نفسها لعروض الأسعار.

    python price-quote/build-contract.py "<مسار ملف الإخراج>.docx" [--data <ملف العقد>.json]

مع --data تُقرأ بيانات العقد من ملف JSON (هكذا يبنيه «مركز إدارة سنبلة»، صفحة «العقود»):
رقم العقد وتاريخه وبدايته ونهايته، الطرفان، عرض السعر الذي بُني عليه، البنود والإجمالي،
طريقة السداد، الشروط الخاصة، والمحكمة المختصة. البنود المحددة وحدها تدخل العقد، وبنود
الالتزامات تتبع أنواعها (key) كما في عرض السعر.

نص العقد صيغة تجارية عامة: يراجعه مختص قانوني قبل أول استعمال، ثم يُعدَّل هنا.
"""
import sys, json

_args = [a for a in sys.argv[1:]]
_DATA = {}
if '--data' in _args:
    _i = _args.index('--data')
    if _i + 1 >= len(_args):
        sys.exit('--data يحتاج مسار ملف JSON')
    with open(_args[_i + 1], encoding='utf-8-sig') as _f:
        _DATA = json.load(_f)
    del _args[_i:_i + 2]

from sonbola_doc import *   # الهوية والأدوات والتجميع (مشتركة مع build-quote.py)

# =====================================================================
# البيانات (قيم تجريبية تُستبدل بما في --data)
# =====================================================================
D = {
    'number': 'CON-2026-101', 'date': '22 / 11 / 2026', 'start': '01 / 12 / 2026', 'end': '30 / 11 / 2027',
    'quote_number': 'SON-2026-114', 'quote_date': '13 / 11 / 2026', 'total': '790',
    'first': {'name': 'شركة سنبلة للحلول الرقمية', 'email': 'info@sonbolasoft.com'},
    'second': {'name': 'شركة تايتن لتجارة المواد الاستهلاكية'},
    'payment': 'نصف قيمة العقد عند توقيعه، والنصف الباقي عند بدء التشغيل الفعلي.',
    'special': '', 'court': '',
    'items': [
        {'key': 'desktop', 'name': 'ترخيص سنبلة ديسكتوب — الإصدار الشامل', 'count': 2, 'quantity': '2 نسخة', 'unit_price': '220', 'total': '440'},
        {'key': 'web', 'name': 'سنبلة ويب — نسخة مرتبطة', 'quantity': '1 نسخة', 'included': True},
        {'key': 'vps', 'name': 'تجهيز واستضافة خادم افتراضي خاص (VPS)', 'quantity': '1 خادم', 'unit_price': '230', 'total': '230'},
        {'key': 'services', 'name': 'اشتراك خدمات سنبلة — سنة كاملة', 'quantity': '1 اشتراك', 'unit_price': '120', 'total': '120'},
        {'key': 'support', 'name': 'الدعم الفني والمتابعة', 'quantity': '12 شهراً', 'included': True},
    ],
}
D.update({k: v for k, v in _DATA.items() if v is not None})
FIRST, SECOND = D.get('first') or {}, D.get('second') or {}
ITEMS = [dict(i, key=key_of(i)) for i in D.get('items', []) if i.get('selected', True)]
if not ITEMS:
    sys.exit('لا يوجد في العقد أي بند محدد')
if not str(SECOND.get('name', '')).strip():
    sys.exit('اسم الطرف الثاني مطلوب')
HAS = set(i['key'] for i in ITEMS if i['key'])
TOTAL = str(D.get('total', ''))
COPIES = 0
for _it in ITEMS:
    if _it['key'] == 'desktop':
        try:
            COPIES = int(_it.get('count', 0))
        except (TypeError, ValueError):
            COPIES = 0
FIRST_NAME = str(FIRST.get('name') or 'شركة سنبلة للحلول الرقمية')
SECOND_NAME = str(SECOND.get('name'))

ORDINALS = ['الأول', 'الثاني', 'الثالث', 'الرابع', 'الخامس', 'السادس', 'السابع', 'الثامن', 'التاسع', 'العاشر',
            'الحادي عشر', 'الثاني عشر', 'الثالث عشر', 'الرابع عشر', 'الخامس عشر', 'السادس عشر', 'السابع عشر',
            'الثامن عشر', 'التاسع عشر', 'العشرون']
_art = [0]
def article(title):
    """«البند الأول: …» مرقّم بالترتيب، فالبنود التي لا تخص العقد تُحذف دون قفز في الترقيم"""
    _art[0] += 1
    return para(run('البند ' + ORDINALS[_art[0] - 1], sz=22, color=GOLD, b=True) + run('   ', sz=20) +
                run(title, sz=23, color=GREEN, b=True),
                align='right', before=220, after=100, line=340, keep=True, border_bottom=(6, PALE))

def clause(text, after=70):
    return para(run(text, sz=20, color=GREY), align='both', after=after, line=320)

def point(text):
    return para(run('▪  ', sz=20, color=GOLD, b=True) + run(text, sz=20, color=GREY),
                align='both', after=50, line=310, ind_r=170)

X = []
A = X.append

# ---------- الترويسة ----------
A(para(logo(), align='right', before=0, after=260, line=240, line_auto=True))
A(table([row([cell(
    para(run('عقد اشتراك وخدمات', sz=40, color='FFFFFF', b=True), align='right', after=20, line=480) +
    para(run('نظام سنبلة لإدارة المبيعات والمخزون والحسابات', sz=19, color=PALE), align='right', after=0, line=260),
    w=CW, shd=GREEN, borders={'top': None, 'left': None, 'bottom': None, 'right': None})], h=1150)],
    [CW], no_borders=True, cell_mar=(170, 300, 170, 300)))
A(spacer(90))

w4 = [CW // 4] * 3 + [CW - 3 * (CW // 4)]
def meta_cell(label, value, w, last=False, is_ltr=True):
    val = ltr(value, sz=19, color=GREEN, b=True) if is_ltr else run(value, sz=19, color=GREEN, b=True)
    return cell(
        para(run(label, sz=16, color=GOLD, b=True, spacing=12), align='right', after=30, line=200) +
        para(val, align='right', after=0, line=250),
        w=w, shd=BG1,
        borders={'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE) if last else None, 'right': (4, LINE)})
A(table([row([
    meta_cell('رقم العقد', str(D.get('number', '')), w4[0]),
    meta_cell('تاريخ التحرير', str(D.get('date', '')), w4[1]),
    meta_cell('يبدأ في', str(D.get('start', '')), w4[2]),
    meta_cell('ينتهي في', str(D.get('end', '')), w4[3], last=True),
], h=680)], w4, no_borders=True, cell_mar=(90, 150, 90, 150)))
A(spacer(260))

# ---------- الطرفان ----------
# داخل جملة عربية يبقى الرقم في run عربي: Word يرتّب «22 / 11 / 2026» صحيحاً فيه، ويقلبه في run لاتيني (ltr)
A(para(run('حُرِّر هذا العقد بتاريخ ', sz=20, color=GREY) + run(str(D.get('date', '')), sz=20, color=GREEN, b=True) +
       run(' بين كلٍّ من:', sz=20, color=GREY), align='right', after=140, line=320))

PARTY_FIELDS = [('name', 'الاسم'), ('reg', 'رقم السجل التجاري'), ('tax', 'الرقم الضريبي'), ('address', 'العنوان'),
                ('rep', 'يمثّلها'), ('title', 'بصفته'), ('phone', 'الهاتف'), ('email', 'البريد الإلكتروني')]
LTR_FIELDS = {'reg', 'tax', 'phone', 'email'}
pw2 = [CW // 2 - 60, CW // 2 - 60]
def party_cell(label, p, w):
    c = para(run(label, sz=20, color=GOLD, b=True), align='right', after=80, line=290)
    for k, lab in PARTY_FIELDS:
        v = str(p.get(k) or '').strip()
        if not v:
            continue
        if k in LTR_FIELDS:
            # رقم بمسافات («+970 59 123 4567») ينقلب في سطر عربي: علامة LRM حوله تجعله كتلة من اليسار إلى اليمين
            v = '‎' + v + '‎'
        val = run(v, sz=19, color=GREEN, b=(k == 'name' or k in LTR_FIELDS))
        c += para(run(lab + ':  ', sz=18, color=SOFT) + val, align='right', after=40, line=290)
    return cell(c, w=w, shd=BG1, valign='top',
                borders={'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)})
first = dict(FIRST); first['name'] = FIRST_NAME
A(table([row([party_cell('الطرف الأول (مقدّم الخدمة)', first, pw2[0]),
              party_cell('الطرف الثاني (العميل)', SECOND, pw2[1])], h=1500)],
        pw2, no_borders=True, cell_mar=(140, 190, 140, 190)))
A(spacer(140))
A(para(run('ويُشار إليهما معاً بـ«الطرفين».', sz=19, color=GREY), align='right', after=0, line=300))

# ---------- التمهيد ----------
A(section('تمهيد'))
quote_ref = ''
if str(D.get('quote_number') or '').strip():
    quote_ref = ' وفق عرض السعر رقم ' + str(D['quote_number']) + \
                (' بتاريخ ' + str(D['quote_date']) if str(D.get('quote_date') or '').strip() else '')
A(clause('لمّا كان الطرف الأول يملك نظام «سنبلة» لإدارة المبيعات والمشتريات والمخزون والحسابات ويقدّم '
         'خدماته وتراخيصه للمنشآت، ولمّا رغب الطرف الثاني في الاشتراك في النظام والحصول على الخدمات المبيّنة '
         'في هذا العقد' + quote_ref + '، فقد اتفق الطرفان، وهما بكامل أهليتهما المعتبرة شرعاً وقانوناً، على ما يلي. '
         'ويُعدّ هذا التمهيد وجدول البنود جزءاً لا يتجزأ من العقد.'))

# ---------- البنود ----------
A(article('موضوع العقد'))
A(clause('يلتزم الطرف الأول بأن يقدّم للطرف الثاني البنود المبيّنة في الجدول التالي، بالكميات والأسعار الواردة فيه:',
         after=120))

pw = [4772, 1200, 1840, 1940]
def th(text, w, align='right'):
    return cell(para(run(text, sz=19, color='FFFFFF', b=True), align=align, after=0, line=280),
                w=w, shd=GREEN, borders={'top': (4, GREEN), 'bottom': (4, GREEN), 'left': (4, GREEN), 'right': (4, GREEN)})
rows_ = [row([th('البند', pw[0]), th('الكمية', pw[1], 'center'), th('سعر الوحدة', pw[2], 'center'),
              th('الإجمالي', pw[3], 'center')], h=460, header=True)]
for idx, it in enumerate(ITEMS):
    bgc = 'FFFFFF' if idx % 2 == 0 else BG1
    bd = {'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)}
    inc, unit, tot = bool(it.get('included', False)), str(it.get('unit_price') or ''), str(it.get('total') or '')
    desc = str(it.get('description') or '')
    cs = [cell(para(run(str(it.get('name', '')), sz=19, color=GREEN, b=True), align='right', after=20 if desc else 0, line=260) +
               (para(run(desc, sz=16, color=GREY), align='right', after=0, line=240) if desc else ''),
               w=pw[0], shd=bgc, borders=bd),
          cell(para(run(str(it.get('quantity', '')), sz=18, color=SOFT), align='center', after=0, line=260),
               w=pw[1], shd=bgc, borders=bd)]
    if inc:
        cs.append(cell(para(run('—', sz=18, color=LINE), align='center', after=0, line=260), w=pw[2], shd=bgc, borders=bd))
        cs.append(cell(para(run('مشمول', sz=18, color=GOLD, b=True), align='center', after=0, line=260), w=pw[3], shd=bgc, borders=bd))
    else:
        cs.append(cell(para(money(unit, sz=18, color=SOFT, b=False) if unit else run('—', sz=18, color=LINE),
                            align='center', after=0, line=260), w=pw[2], shd=bgc, borders=bd))
        cs.append(cell(para(money(tot, sz=19) if tot else run('—', sz=18, color=LINE),
                            align='center', after=0, line=260), w=pw[3], shd=bgc, borders=bd))
    rows_.append(row(cs, h=500))
sbd = {'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)}
rows_.append(row([
    cell(para(run('قيمة العقد السنوية', sz=20, color=GREEN, b=True), align='left', after=0, line=280),
         w=pw[0] + pw[1] + pw[2], span=3, shd=BG2, borders=sbd),
    cell(para(money(TOTAL, sz=21), align='center', after=0, line=280), w=pw[3], shd=BG2, borders=sbd),
], h=440))
A(table(rows_, pw, cell_mar=(80, 140, 80, 140)))

A(article('قيمة العقد'))
A(clause('قيمة هذا العقد ' + TOTAL + ' دولار أمريكي ($) عن سنة الاشتراك كاملة، شاملةً كل البنود المبيّنة في البند الأول، '
         'وغير شاملة ضريبة القيمة المضافة إن وُجبت. والبنود الموصوفة بـ«مشمول» مقدَّمة دون مقابل إضافي طوال مدة العقد.'))

# حقل فارغ لا يظهر في العقد (المالك 2026-11-22): «طريقة السداد» فارغة = لا بند لها
payment = [l.strip() for l in str(D.get('payment') or '').splitlines() if l.strip()]
if payment:
    A(article('طريقة السداد'))
    for line_ in payment:
        A(clause(line_))

A(article('مدة العقد وتجديده'))
A(clause('مدة هذا العقد سنة واحدة تبدأ في ' + str(D.get('start', '')) + ' وتنتهي في ' + str(D.get('end', '')) + '.'))
A(clause('يتجدّد العقد تلقائياً سنة بعد سنة بكامل بنوده وبالقيمة نفسها دون زيادة، ما لم يُخطر أحد الطرفين الآخرَ '
         'كتابياً برغبته في عدم التجديد قبل ثلاثين يوماً على الأقل من انتهاء المدة الجارية.'))

A(article('التزامات الطرف الأول'))
obl = []
if 'vps' in HAS:
    obl.append('تجهيز الخادم وتنصيب قاعدة البيانات' + (' وسنبلة ويب' if 'web' in HAS else '') +
               (' وربط نسخ سنبلة ديسكتوب به' if 'desktop' in HAS else '') +
               ' وتسليم النظام جاهزاً للعمل خلال يوم عمل واحد من توقيع العقد واستلام بيانات الإعداد.')
    obl.append('إبقاء الخادم عاملاً ومراقبة أدائه ومساحته، وجدولة نسخ احتياطي يومي تلقائي لقاعدة البيانات طوال مدة العقد.')
elif HAS & {'desktop', 'web'}:
    obl.append('تنصيب ' + joined(['سنبلة ديسكتوب على أجهزة الطرف الثاني' if 'desktop' in HAS else '',
                                  'سنبلة ويب' if 'web' in HAS else '']) +
               ' وتسليم النظام جاهزاً للعمل خلال يوم عمل واحد من توقيع العقد واستلام بيانات الإعداد.')
if HAS & {'desktop', 'web'}:
    obl.append('تزويد الطرف الثاني بالتراخيص المبيّنة في البند الأول، وبكل إصدارات سنبلة وتحديثاتها الصادرة خلال مدة العقد دون رسوم إضافية.')
if 'services' in HAS:
    obl.append('تشغيل خدمات الاشتراك (سنبلة AI، وسنبلة أندرويد، وسنبلة كونيكت) للطرف الثاني طوال مدة العقد.')
if 'support' in HAS:
    obl.append('تقديم الدعم الفني عبر الهاتف والواتساب والاتصال عن بُعد طوال أيام الأسبوع، والاستجابة في اليوم نفسه، '
               'ومعالجة الأعطال الحرجة فوراً، وتدريب فريق الطرف الثاني على استعمال النظام.')
if 'consulting' in HAS:
    obl.append('تكليف مختص محاسبي بإعداد دليل الحسابات والمساعدة في الأرصدة الافتتاحية وضبط التقارير المالية، '
               'وتقديم الاستشارات المحاسبية خلال مدة العقد.')
if 'reports' in HAS:
    obl.append('تصميم التقارير الخاصة التي يحتاجها نشاط الطرف الثاني وربطها داخل مركز التقارير، بعد الاتفاق عليها.')
for it in ITEMS:
    if not it['key']:
        obl.append('تقديم بند «' + str(it.get('name', '')) + '» كما هو مبيّن في جدول البنود.')
obl.append('المحافظة على سرية بيانات الطرف الثاني، وعدم الاطلاع عليها إلا بقدر ما يقتضيه تقديم الخدمة.')
for o in obl:
    A(point(o))

A(article('التزامات الطرف الثاني'))
for o in [
    'سداد قيمة العقد في مواعيدها المبيّنة في بند «طريقة السداد».' if payment else 'سداد قيمة العقد.',
    'تزويد الطرف الأول ببيانات الإعداد اللازمة، وتعيين مسؤول من طرفه للتواصل ومتابعة التنفيذ.',
    'استعمال النظام في حدود عدد النسخ المرخّصة ولأغراض منشأته فقط، وعدم نسخه أو بيعه أو تأجيره أو إعارته '
    'للغير أو محاولة تعديله أو فك شيفرته.',
    'توفير الأجهزة والطابعات والاتصال بالإنترنت اللازمة لتشغيل النظام لديه.',
]:
    A(point(o))

if HAS & {'desktop', 'web'}:
    A(article('الترخيص والملكية الفكرية'))
    A(clause('نظام سنبلة وبرامجه وتصاميمه وكل تحديثاته ملك للطرف الأول وحده. ويمنح هذا العقد الطرفَ الثاني حقَّ '
             'استعمالٍ غيرَ حصري وغيرَ قابل للتنازل للغير طوال مدة العقد وتجديداته' +
             ((' في حدود ' + ('نسخة واحدة' if COPIES == 1 else 'نسختين' if COPIES == 2 else
                              '%d نسخ' % COPIES if COPIES <= 10 else '%d نسخة' % COPIES) +
               ' من سنبلة ديسكتوب') if COPIES > 0 else '') +
             '، وأي نسخة إضافية تُسعَّر منفصلة.'))

A(article('البيانات والسرية'))
A(clause('بيانات الطرف الثاني المدخلة في النظام ملك له وحده، ويحق له الحصول على نسخة كاملة منها في أي وقت، '
         'وعند انتهاء العقد لأي سبب. ويلتزم كل طرف بالمحافظة على سرية ما يطّلع عليه من معلومات الطرف الآخر، '
         'ويبقى هذا الالتزام قائماً بعد انتهاء العقد.'))

A(article('التأخر في السداد'))
A(clause('إذا تأخر الطرف الثاني في سداد أي دفعة مستحقة أكثر من خمسة عشر يوماً بعد إخطاره كتابياً، جاز للطرف الأول '
         'إيقاف الخدمات المرتبطة بالاشتراك حتى تمام السداد، مع بقاء بيانات الطرف الثاني محفوظة كاملة.'))

A(article('حدود المسؤولية والقوة القاهرة'))
A(clause('لا يتحمّل الطرف الأول أي أضرار غير مباشرة أو أرباح فائتة، ولا تتجاوز مسؤوليته في كل الأحوال قيمة ما دفعه '
         'الطرف الثاني عن سنة الاشتراك الجارية. ولا يُعدّ أي من الطرفين مخلاً بالتزاماته إذا تعذّر عليه تنفيذها '
         'بسبب قوة قاهرة خارجة عن إرادته، ما دام قد أخطر الطرف الآخر بها فور زوالها أو تعذّر التنفيذ.'))

A(article('إنهاء العقد'))
A(clause('يحق لأي من الطرفين إنهاء هذا العقد إذا أخلّ الطرف الآخر بالتزام جوهري فيه ولم يُصلحه خلال خمسة عشر يوماً '
         'من إخطاره كتابياً بذلك. ولا تُردّ المبالغ المدفوعة عن مدة سابقة على الإنهاء.'))

A(article('ما يخرج عن نطاق العقد'))
A(clause('لا يشمل هذا العقد أجهزة الحاسب والطابعات وأجهزة الباركود والشبكات، ولا أي تطوير برمجي خاص' +
         (' خارج نطاق التقارير الخاصة المذكورة' if 'reports' in HAS else '') +
         '، ويُتفق على أي من ذلك باتفاق مكتوب منفصل.'))

special = [l.strip() for l in str(D.get('special') or '').splitlines() if l.strip()]
if special:
    A(article('شروط خاصة'))
    for s in special:
        A(point(s))

A(article('حل النزاعات'))
court = str(D.get('court') or '').strip()
A(clause('يسعى الطرفان إلى حل أي خلاف ينشأ عن هذا العقد أو تفسيره ودياً، فإن تعذّر ذلك خلال ثلاثين يوماً '
         'يُحال النزاع إلى ' + (court if court else 'المحاكم المختصة في مقر الطرف الأول') + '.'))

A(article('نسخ العقد'))
A(clause('حُرِّر هذا العقد من نسختين أصليتين متطابقتين، بيد كل طرف نسخة للعمل بموجبها، ويسري من تاريخ توقيعه.'))

# ---------- التوقيع ----------
A(spacer(260))
sgw = [CW // 2 - 90, CW // 2 - 90]
def sign_cell(title, name, rep, rep_title, w):
    c = para(run(title, sz=20, color=GOLD, b=True), align='right', after=40, line=290)
    c += para(run(name, sz=19, color=GREEN, b=True), align='right', after=150, line=290)
    for lab, v in (('الاسم', rep), ('الصفة', rep_title), ('التوقيع', ''), ('الختم', ''), ('التاريخ', '')):
        c += para(run(lab + ':  ', sz=18, color=GREY) + (run(v, sz=18, color=GREEN, b=True) if v else ''),
                  align='right', after=0, line=320, border_bottom=(4, LINE))
        c += spacer(140)
    return cell(c, w=w, valign='top', borders={'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)})
A(table([row([
    sign_cell('الطرف الأول', FIRST_NAME, str(FIRST.get('rep') or ''), str(FIRST.get('title') or ''), sgw[0]),
    sign_cell('الطرف الثاني', SECOND_NAME, str(SECOND.get('rep') or ''), str(SECOND.get('title') or ''), sgw[1]),
], h=3300)], sgw, no_borders=True, cell_mar=(170, 240, 170, 240)))

if len(_args) < 1:
    sys.exit('الاستعمال: python build-contract.py "<مسار ملف الإخراج>.docx" [--data <ملف العقد>.json]')
save(X, _args[0], 'عقد سنبلة — %s' % SECOND_NAME, 'تم بناء العقد')
