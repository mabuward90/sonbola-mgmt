# -*- coding: utf-8 -*-
"""مولّد عروض أسعار سنبلة (.docx) بالهوية البصرية للشركة.

    python price-quote/build-quote.py "<مسار ملف الإخراج>.docx" [--data <ملف العرض>.json]

مع --data تُقرأ بيانات العرض (العميل، الرقم، التاريخ، الصلاحية، الإجمالي، التجديد،
البنود) من ملف JSON بدل القيم المكتوبة أدناه - هكذا يبني «مركز إدارة سنبلة» العروض.

يبني العرض فوق `template.docx` المجاور: منه يأخذ خط Cairo المضمّن وأنماط
المستند والشعار والتذييل، ويكتب محتوى العرض وتصميمه من الصفر. كل ما يُعدَّل
لعرض جديد مجمَّع في قسم «المحتوى» أدناه — انظر README.md.
"""
import re, os, shutil, zipfile, sys, tempfile, atexit, json

# الوسائط: مسار الإخراج، و --data اختياري (بيانات العرض من مركز الإدارة)
_args = [a for a in sys.argv[1:]]
_DATA = {}
if '--data' in _args:
    _i = _args.index('--data')
    if _i + 1 >= len(_args):
        sys.exit('--data يحتاج مسار ملف JSON')
    with open(_args[_i + 1], encoding='utf-8-sig') as _f:
        _DATA = json.load(_f)
    del _args[_i:_i + 2]

from sonbola_doc import *   # الهوية والأدوات والتجميع (مشتركة مع build-contract.py)

# =====================================================================
# المحتوى — هنا يُعدَّل كل شيء لعرض جديد (انظر README.md)
# =====================================================================

CLIENT   = 'شركة تايتن لتجارة المواد الاستهلاكية'
QNO      = 'SON-2026-114'
QDATE    = '13 / 11 / 2026'
QVALID   = '31 / 12 / 2026'
TOTAL    = '790'
RENEW    = '790'

# بيانات العرض من --data (مركز الإدارة) تحل محل القيم أعلاه
CLIENT = _DATA.get('client', CLIENT)
QNO    = _DATA.get('number', QNO)
QDATE  = _DATA.get('date', QDATE)
QVALID = _DATA.get('valid_until', QVALID)
TOTAL  = _DATA.get('total', TOTAL)
RENEW  = _DATA.get('renew', RENEW)

# البنود: key يحدد نوع البند (وبه تُكتب فقرات العرض)، selected = في العرض، included = بدون مقابل
ITEMS = [
    {'key': 'desktop', 'name': 'ترخيص سنبلة ديسكتوب — الإصدار الشامل',
     'description': 'إدارة المبيعات والمشتريات والمخزون والحسابات والتقارير · نسخة لكل جهاز',
     'count': 2, 'quantity': '2 نسخة', 'unit_price': '220', 'total': '440'},
    {'key': 'web', 'name': 'سنبلة ويب — نسخة مرتبطة',
     'description': 'تعمل على قاعدة البيانات نفسها · متابعة المبيعات والمخزون والتقارير من أي متصفح',
     'count': 1, 'quantity': '1 نسخة', 'included': True},
    {'key': 'vps', 'name': 'تجهيز واستضافة خادم افتراضي خاص (VPS)',
     'description': 'اشتراك سنة كاملة · تنصيب وتهيئة قاعدة البيانات وسنبلة ويب ومجلد المرفقات',
     'count': 1, 'quantity': '1 خادم', 'unit_price': '230', 'total': '230'},
    {'key': 'services', 'name': 'اشتراك خدمات سنبلة — سنة كاملة',
     'description': 'سنبلة AI · سنبلة أندرويد · سنبلة كونيكت',
     'count': 1, 'quantity': '1 اشتراك', 'unit_price': '120', 'total': '120'},
    {'key': 'support', 'name': 'الدعم الفني والمتابعة',
     'description': 'دعم عن بُعد وتحديثات الإصدارات طوال مدة الاشتراك',
     'count': 12, 'quantity': '12 شهراً', 'included': True},
    {'key': 'reports', 'name': 'إعداد وربط التقارير الخاصة',
     'description': 'تصميم تقارير مفصّلة على نشاط المنشأة وربطها داخل مركز التقارير',
     'count': 0, 'quantity': 'حسب الحاجة', 'included': True},
    {'key': 'consulting', 'name': 'الاستشارات المحاسبية والمرافقة المهنية',
     'description': 'مختص محاسبي للمساعدة في إعداد دليل الحسابات وضبط التقارير المالية',
     'count': 0, 'quantity': 'طوال السنة', 'included': True},
]
if 'items' in _DATA:
    ITEMS = list(_DATA['items'])

# البنود التي في العرض فقط (المالك 2026-11-22: العرض يتبع التحديد، فعرض الديسكتوب وحده لا يذكر الويب)
ITEMS = [dict(i, key=key_of(i)) for i in ITEMS if i.get('selected', True)]
if not ITEMS:
    sys.exit('لا يوجد في العرض أي بند محدد')
HAS  = set(i['key'] for i in ITEMS if i['key'])
FREE = set(i['key'] for i in ITEMS if i['key'] and i.get('included', False))
OWN  = [i for i in ITEMS if not i['key']]   # بنود كتبها المستخدم بنفسه

# عدد نسخ الديسكتوب: من بند الديسكتوب، لتطابق المقدّمة وخطة التنفيذ الجدول
COPIES = 0
for _it in ITEMS:
    if _it['key'] == 'desktop':
        try:
            COPIES = int(_it.get('count', 0))
        except (TypeError, ValueError):
            COPIES = 0
if COPIES == 1:
    COPIES_TEXT, COPIES_THE = 'نسخة واحدة من سنبلة ديسكتوب', 'النسخة'
    LINK_TEXT = 'ربط نسخة سنبلة ديسكتوب بالخادم لتعمل على قاعدة بيانات واحدة لحظياً.'
elif COPIES == 2:
    COPIES_TEXT, COPIES_THE = 'نسختان من سنبلة ديسكتوب', 'النسختين'
    LINK_TEXT = 'ربط نسختَي سنبلة ديسكتوب بالخادم لتعملا على قاعدة بيانات واحدة لحظياً.'
else:
    COPIES_TEXT = ('%d نسخ من سنبلة ديسكتوب' % COPIES if 3 <= COPIES <= 10 else
                   '%d نسخة من سنبلة ديسكتوب' % COPIES if COPIES > 10 else 'نسخ سنبلة ديسكتوب')
    COPIES_THE, LINK_TEXT = 'النسخ', 'ربط نسخ سنبلة ديسكتوب بالخادم لتعمل كلها على قاعدة بيانات واحدة لحظياً.'

# ما يشمله العرض، بكلمات تُكرَّر في كتلة الإجمالي وملاحظة التجديد
COVERS = joined([
    'التراخيص' if HAS & {'desktop', 'web'} else '',
    'الاستضافة' if 'vps' in HAS else '',
    'الاشتراكات' if 'services' in HAS else '',
    'الدعم' if 'support' in HAS else '',
    'الخدمات المهنية' if HAS & {'reports', 'consulting'} else '',
]) or 'جميع بنود العرض'

PRO = [p for p in [
    'إعداد دليل الحسابات' if 'consulting' in HAS else '',
    'بناء التقارير الخاصة بنشاطكم' if 'reports' in HAS else '',
    'المرافقة المحاسبية' if 'consulting' in HAS else '',
    'الدعم الفني على مدار سنة كاملة' if 'support' in HAS else '',
] if p]

_sec = [0]
def nsec(title):
    """عنوان قسم مرقّم بالترتيب: الأقسام تظهر حسب البنود، فلا يُقفز رقم"""
    _sec[0] += 1
    return section(title, '%02d' % _sec[0])

def card_grid(cards, make, h, gap_h, mar):
    """بطاقات في صفّين متجاورين؛ إن بقيت بطاقة وحدها أخذت عرض الصف كله"""
    w2 = [CW // 2 - 60, CW // 2 - 60]
    rows_ = []
    for k in range(0, len(cards), 2):
        pair = cards[k:k + 2]
        if len(pair) == 2:
            cs = [make(pair[0], w2[0], k), make(pair[1], w2[1], k + 1)]
        else:
            cs = [make(pair[0], w2[0] + w2[1], k, span=2)]
        rows_.append(row(cs, h=h))
        if k + 2 < len(cards):
            rows_.append(row([
                cell('', w=w2[0], borders={'top': None, 'left': None, 'bottom': None, 'right': None}),
                cell('', w=w2[1], borders={'top': None, 'left': None, 'bottom': None, 'right': None}),
            ], h=gap_h))
    return table(rows_, w2, no_borders=True, cell_mar=mar)

X = []
A = X.append

# ---------- الترويسة ----------
A(para(logo(), align='right', before=0, after=300, line=240, line_auto=True))

A(table([row([cell(
    para(run('عرض سعر', sz=40, color='FFFFFF', b=True), align='right', after=20, line=480) +
    para(run('حلول سنبلة المتكاملة لإدارة المبيعات والمخزون والحسابات', sz=19, color=PALE),
         align='right', after=0, line=260),
    w=CW, shd=GREEN, borders={'top': None, 'left': None, 'bottom': None, 'right': None})], h=1150)],
    [CW], no_borders=True, cell_mar=(170, 300, 170, 300)))
A(spacer(90))

# شريط بيانات العرض
w4 = [CW // 4] * 3 + [CW - 3 * (CW // 4)]
def meta_cell(label, value, w, last=False, is_ltr=False):
    val = ltr(value, sz=19, color=GREEN, b=True) if is_ltr else run(value, sz=19, color=GREEN, b=True)
    return cell(
        para(run(label, sz=16, color=GOLD, b=True, spacing=12), align='right', after=30, line=200) +
        para(val, align='right', after=0, line=250),
        w=w, shd=BG1,
        borders={'top': (4, LINE), 'bottom': (4, LINE),
                 'left': (4, LINE) if last else None, 'right': (4, LINE)})

A(table([row([
    meta_cell('مقدّم إلى', CLIENT, w4[0]),
    meta_cell('رقم العرض', QNO, w4[1], is_ltr=True),
    meta_cell('تاريخ الإصدار', QDATE, w4[2], is_ltr=True),
    meta_cell('صالح حتى', QVALID, w4[3], last=True, is_ltr=True),
], h=680)], w4, no_borders=True, cell_mar=(90, 150, 90, 150)))

A(spacer(340))

intro = (run('يسرّنا في ', sz=20, color=GREY) +
         run('شركة سنبلة للحلول الرقمية', sz=20, color=GREEN, b=True) +
         run(' أن نضع بين أيديكم هذا العرض لتشغيل نظام سنبلة لدى منشأتكم.', sz=20, color=GREY))
if PRO:
    intro += run(' ولا يقتصر العرض على ' + ('التراخيص وبيئة التشغيل' if 'vps' in HAS else 'التراخيص') +
                 '، بل يمتد إلى ' + joined(PRO) + ' — لتبدأوا التشغيل الفعلي بثقة ومن دون انقطاع.', sz=20, color=GREY)
A(para(intro, align='both', after=0, line=330))

A(spacer(480))

# ---------- نطاق العرض ----------
A(nsec('نطاق العرض'))
A(body('يشمل العرض ما يلي، وتفصيله في الصفحات التالية:', after=150))

scope = []
if HAS & {'desktop', 'web'}:
    scope.append(('التراخيص والبرمجيات', joined([
        COPIES_TEXT + ' — الإصدار الشامل' if 'desktop' in HAS else '',
        'نسخة سنبلة ويب مرتبطة بقاعدة البيانات نفسها' if 'web' in HAS else '']) + '.'))
if 'vps' in HAS:
    scope.append(('بيئة التشغيل والاستضافة',
                  'خادم افتراضي خاص (VPS) مُجهّز بالكامل لاستضافة قاعدة البيانات والمرفقات' +
                  (' وسنبلة ويب.' if 'web' in HAS else '.')))
if 'services' in HAS:
    scope.append(('الاشتراكات والخدمات', 'سنبلة AI، وسنبلة أندرويد، وسنبلة كونيكت — اشتراك سنوي كامل.'))
if HAS & {'support', 'reports', 'consulting'}:
    scope.append(('الدعم والخدمات المهنية', joined([
        'دعم فني ومتابعة 12 شهراً' if 'support' in HAS else '',
        'إعداد دليل الحسابات' if 'consulting' in HAS else '',
        'بناء التقارير الخاصة' if 'reports' in HAS else '',
        'استشارات محاسبية' if 'consulting' in HAS else '']) + '.'))
if OWN:
    scope.append(('بنود أخرى' if scope else 'بنود العرض', joined([str(i.get('name', '')) for i in OWN]) + '.'))

def scope_card(sc, w, k, span=None):
    t, d = sc
    return cell(
        para(ltr('%02d' % (k + 1), sz=22, color=GOLD, b=True), align='right', after=20, line=270) +
        para(run(t, sz=21, color=GREEN, b=True), align='right', after=40, line=280) +
        para(run(d, sz=18, color=GREY), align='both', after=0, line=280),
        w=w, shd=BG1, span=span,
        borders={'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)})
A(card_grid(scope, scope_card, 1540, 150, (130, 190, 130, 190)))

A(spacer(980 if len(scope) > 2 else 600))

# شريط ملخص الاستثمار
sm = [CW // 3, CW // 3, CW - 2 * (CW // 3)]
def sum_cell(label, value, note, w, first=False, kind='money'):
    if kind == 'money':
        v = money(value, sz=32, color=GOLD)
    elif kind == 'ltr':
        v = ltr(value, sz=24, color=GOLD, b=True)
    else:
        v = run(value, sz=28, color=GOLD, b=True)
    return cell(
        para(run(label, sz=16, color=PALE, b=True, spacing=12), align='center', after=40, line=210) +
        para(v, align='center', after=30, line=430) +
        para(run(note, sz=16, color=PALE), align='center', after=0, line=220),
        w=w, shd=GREEN,
        borders={'top': None, 'bottom': None,
                 'left': None if first else (6, '35594A'), 'right': None})

A(table([row([
    sum_cell('إجمالي قيمة العرض', TOTAL, 'دفعة واحدة شاملة', sm[0], first=True),
    sum_cell('التجديد السنوي', RENEW, 'بالقيمة نفسها دون زيادة', sm[1]),
    sum_cell('مدة التجهيز', 'يوم عمل', 'للتجهيز والتسليم', sm[2], kind='text'),
], h=1560)], sm, no_borders=True, cell_mar=(140, 140, 140, 140)))

# ================= صفحة 2 : الأسعار =================
A(page_break())
A(nsec('تفصيل الأسعار'))
A(para(
    run('عملة العرض   ', sz=18, color=GOLD, b=True) +
    run('الدولار الأمريكي ', sz=19, color=GREEN, b=True) + ltr('($)', sz=19, color=GREEN, b=True) +
    run('      ·      ', sz=18, color=LINE) +
    run('الأسعار غير شاملة ضريبة القيمة المضافة إن وُجدت', sz=18, color=GREY),
    align='right', after=150, line=280))

pw = [4772, 1200, 1840, 1940]
assert sum(pw) == CW, sum(pw)

def th(text, w, align='right'):
    return cell(para(run(text, sz=19, color='FFFFFF', b=True), align=align, after=0, line=280),
                w=w, shd=GREEN,
                borders={'top': (4, GREEN), 'bottom': (4, GREEN), 'left': (4, GREEN), 'right': (4, GREEN)})

price_rows = [row([
    th('البند', pw[0]), th('الكمية', pw[1], 'center'),
    th('سعر الوحدة', pw[2], 'center'), th('الإجمالي', pw[3], 'center'),
], h=480, header=True)]

for idx, it in enumerate(ITEMS):
    name, desc, qty = str(it.get('name', '')), str(it.get('description', '')), str(it.get('quantity', ''))
    unit, total, inc = str(it.get('unit_price', '')), str(it.get('total', '')), bool(it.get('included', False))
    bgc = 'FFFFFF' if idx % 2 == 0 else BG1
    bd = {'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)}
    cells = [
        cell(para(run(name, sz=20, color=GREEN, b=True), align='right', after=30 if desc else 0, line=270) +
             (para(run(desc, sz=17, color=GREY), align='right', after=0, line=250) if desc else ''),
             w=pw[0], shd=bgc, borders=bd),
        cell(para(run(qty, sz=19, color=SOFT), align='center', after=0, line=270),
             w=pw[1], shd=bgc, borders=bd),
    ]
    if inc:
        cells.append(cell(para(run('—', sz=19, color=LINE), align='center', after=0, line=270),
                          w=pw[2], shd=bgc, borders=bd))
        cells.append(cell(para(run('مشمول', sz=18, color=GOLD, b=True), align='center', after=0, line=270),
                          w=pw[3], shd=bgc, borders=bd))
    else:
        cells.append(cell(para(money(unit, sz=19, color=SOFT, b=False) if unit else run('—', sz=19, color=LINE),
                               align='center', after=0, line=270), w=pw[2], shd=bgc, borders=bd))
        cells.append(cell(para(money(total, sz=20) if total else run('—', sz=19, color=LINE),
                               align='center', after=0, line=270), w=pw[3], shd=bgc, borders=bd))
    price_rows.append(row(cells, h=560))

sub_bd = {'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)}
# «المجموع» بجانب مبلغه: في آخر الخلية الممتدة (جهة اليسار)
price_rows.append(row([
    cell(para(run('المجموع', sz=20, color=GREEN, b=True), align='left', after=0, line=280),
         w=pw[0] + pw[1] + pw[2], span=3, shd=BG2, borders=sub_bd),
    cell(para(money(TOTAL, sz=20), align='center', after=0, line=280),
         w=pw[3], shd=BG2, borders=sub_bd),
], h=430))
if any(i.get('included', False) for i in ITEMS):
    price_rows.append(row([
        cell(para(run('البنود المشمولة في العرض', sz=20, color=GREEN, b=True), align='left', after=0, line=280),
             w=pw[0] + pw[1] + pw[2], span=3, shd=BG2, borders=sub_bd),
        cell(para(run('بدون مقابل', sz=18, color=GOLD, b=True), align='center', after=0, line=280),
             w=pw[3], shd=BG2, borders=sub_bd),
    ], h=430))

A(table(price_rows, pw, cell_mar=(90, 150, 90, 150)))
A(spacer(100))

# كتلة الإجمالي
tw = [CW - 3400, 3400]
A(table([row([
    cell(para(run('إجمالي قيمة العرض', sz=26, color='FFFFFF', b=True), align='right', after=20, line=340) +
         para(run('شاملاً ' + COVERS, sz=17, color=PALE), align='right', after=0, line=250),
         w=tw[0], shd=GREEN, borders={'top': None, 'left': None, 'bottom': None, 'right': None}),
    cell(para(money(TOTAL, sz=44, color=GOLD), align='center', after=0, line=580),
         w=tw[1], shd=GREEN, borders={'top': None, 'left': None, 'bottom': None, 'right': None}),
], h=920)], tw, no_borders=True, cell_mar=(130, 260, 130, 260)))

A(spacer(150))

A(para(
    run('التجديد السنوي   ', sz=19, color=GOLD, b=True) +
    run('يُجدَّد العرض بكامل بنوده سنوياً بالقيمة نفسها ', sz=19, color=GREY) +
    money(RENEW, sz=19) + run(' دون أي زيادة' + (' — بما فيها ' + COVERS if COVERS != 'جميع بنود العرض' else '') + '.',
                              sz=19, color=GREY),
    align='both', after=0, line=300, shd=BG1, border_left=(18, GOLD), ind_l=170, ind_r=170))

# القيمة المضافة: البنود المقدَّمة بدون مقابل فقط
VALUE = [v for k, v in [
    ('support', ('دعم ومتابعة 12 شهراً', 'فريق فني مرافق طوال السنة الأولى، بما فيها التحديثات والتدريب.')),
    ('consulting', ('إعداد دليل الحسابات', 'مختص محاسبي يبني شجرة الحسابات ويساعد في الأرصدة الافتتاحية.')),
    ('reports', ('التقارير الخاصة', 'تقارير مصمّمة على نشاط المنشأة ومربوطة داخل مركز التقارير.')),
    ('web', ('سنبلة ويب', 'نسخة ويب مرتبطة بقاعدة البيانات نفسها دون رسوم ترخيص إضافية.')),
] if k in FREE]
if VALUE:
    A(spacer(240))
    A(sub('قيمة مضافة مشمولة في العرض بدون مقابل'))
    def value_card(vc, w, k, span=None):
        t, d = vc
        return cell(
            para(run('▪  ', sz=20, color=GOLD, b=True) + run(t, sz=19, color=GREEN, b=True),
                 align='right', after=30, line=270) +
            para(run(d, sz=17, color=GREY), align='right', after=0, line=260),
            w=w, shd=BG1, span=span,
            borders={'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)})
    A(card_grid(VALUE, value_card, 740, 80, (120, 170, 120, 170)))

# ================= صفحة 3 : الخادم (إن كان في العرض) =================
if 'vps' in HAS:
    A(page_break())
    A(nsec('مواصفات الخادم وبيئة التشغيل'))
    A(body('يُجهَّز للمنشأة خادم افتراضي خاص (VPS) مخصّص لها وحدها، تُستضاف عليه قاعدة البيانات ' +
           ('وسنبلة ويب ' if 'web' in HAS else '') + 'ومجلد المرفقات والصور، بالمواصفات التالية:', after=160))

    specs = [
        ('المعالج', '2 vCPU', 'نواتان افتراضيتان'),
        ('الذاكرة', '8 GB RAM', 'ذاكرة عشوائية'),
        ('التخزين', '100 GB NVMe', 'أقراص فائقة السرعة'),
        ('النقل الشهري', '8 TB', 'عرض نطاق شهري'),
    ]
    spw = [CW // 4] * 3 + [CW - 3 * (CW // 4)]
    sc = []
    for i, (lab, val, note) in enumerate(specs):
        sc.append(cell(
            para(run(lab, sz=16, color=GOLD, b=True, spacing=12), align='center', after=40, line=210) +
            para(ltr(val, sz=24, color=GREEN, b=True), align='center', after=30, line=340) +
            para(run(note, sz=16, color=GREY), align='center', after=0, line=230),
            w=spw[i], shd=BG1,
            borders={'top': (4, LINE), 'bottom': (4, LINE),
                     'left': (4, LINE) if i == 3 else None, 'right': (4, LINE)}))
    A(table([row(sc, h=1120)], spw, no_borders=True, cell_mar=(130, 110, 130, 110)))
    A(spacer(190))

    A(sub('ما يشمله تجهيز الخادم'))
    server = [('التنصيب الكامل', 'تنصيب نظام التشغيل وقاعدة بيانات SQL Server' + (' وسنبلة ويب' if 'web' in HAS else '') +
               ' وضبط الإعدادات والمنافذ.')]
    if 'desktop' in HAS:
        server.append(('ربط ' + COPIES_THE, LINK_TEXT))
    server.append(('خادم المرفقات والصور', 'تهيئة مجلد المرفقات على الخادم ليصل إليه كل جهاز من أي فرع بالمسار نفسه.'))
    server.append(('النسخ الاحتياطي', 'جدولة نسخ احتياطي يومي تلقائي لقاعدة البيانات مع الاحتفاظ بآخر النسخ.'))
    if 'web' in HAS:
        server.append(('شهادة التشفير', 'تأمين الاتصال بسنبلة ويب عبر HTTPS بشهادة سارية ومتجدّدة.'))
    server.append(('المتابعة والصيانة', 'مراقبة أداء الخادم ومساحته طوال مدة الاشتراك، ومعالجة أي خلل فني فيه.'))
    for h, t in server:
        A(bullet(t, h))

    A(spacer(190))
    A(sub('مستوى الخدمة'))
    slw = [CW // 3, CW // 3, CW - 2 * (CW // 3)]
    SLA = [
        ('أيام الدعم', 'طوال أيام الأسبوع', 'سبعة أيام دون انقطاع'),
        ('زمن الاستجابة', 'في يومه', 'والأعطال الحرجة فوراً'),
        ('النسخ الاحتياطي', 'يومي تلقائي', 'على الخادم وخارجه'),
    ]
    slc = []
    for i, (lab, val, note) in enumerate(SLA):
        slc.append(cell(
            para(run(lab, sz=16, color=GOLD, b=True, spacing=12), align='center', after=40, line=210) +
            para(run(val, sz=20, color=GREEN, b=True), align='center', after=30, line=290) +
            para(run(note, sz=16, color=GREY), align='center', after=0, line=230),
            w=slw[i], shd=BG1,
            borders={'top': (4, LINE), 'bottom': (4, LINE),
                     'left': (4, LINE) if i == 2 else None, 'right': (4, LINE)}))
    A(table([row(slc, h=960)], slw, no_borders=True, cell_mar=(130, 130, 130, 130)))
    A(spacer(200))
elif HAS & {'support', 'reports', 'consulting'}:
    A(page_break())
else:
    A(spacer(400))   # عرض قصير (ديسكتوب وحده مثلاً): الخطة والشروط تكمل صفحة الأسعار بدل صفحة شبه فارغة

# ================= الخدمات المهنية (إن كانت في العرض) =================
if HAS & {'support', 'reports', 'consulting'}:
    A(nsec('الخدمات المهنية والدعم'))

    if 'support' in HAS:
        A(sub('الدعم الفني والمتابعة — 12 شهراً'))
        for h, t in [
            ('قنوات الدعم', 'عبر الهاتف والواتساب والاتصال عن بُعد، طوال أيام الأسبوع.'),
            ('التحديثات', 'كل إصدارات سنبلة الجديدة وتحديثاتها خلال مدة الاشتراك دون رسوم إضافية.'),
            ('التدريب', 'تدريب فريق العمل على الشاشات والدورة المستندية حتى إتقان التشغيل اليومي.'),
            ('متابعة دورية', 'مراجعة دورية لسلامة البيانات والنسخ الاحتياطي' + (' وأداء الخادم.' if 'vps' in HAS else '.')),
            ('معالجة الملاحظات', 'استقبال ملاحظات الفريق على النظام ومعالجتها ضمن خطة التطوير.'),
        ]:
            A(bullet(t, h))
        A(spacer(150))

    if 'consulting' in HAS:
        A(sub('إعداد دليل الحسابات والتقارير المالية'))
        A(body('يرافق المنشأة مختص محاسبي من فريق سنبلة يتولّى:', after=90))
        for h, t in [
            ('دليل الحسابات', 'بناء شجرة حسابات مناسبة لنشاط المنشأة وتبويبها بما يخدم التقارير المالية.'),
            ('الأرصدة الافتتاحية', 'المساعدة في ترحيل أرصدة الافتتاح للعملاء والموردين والمخزون والحسابات.'),
            ('مراكز التكلفة', 'ضبط مراكز التكلفة والمشاريع إن كان نشاط المنشأة يحتاجها.'),
            ('التقارير المالية', 'ضبط قائمة الدخل والمركز المالي وميزان المراجعة والتحقق من صحة أرقامها.'),
            ('الاستشارات', 'استشارات محاسبية خلال السنة في المعالجات والقيود والدورة المستندية.'),
        ]:
            A(bullet(t, h))
        A(spacer(150))

    if 'reports' in HAS:
        A(sub('التقارير الخاصة بنشاط المنشأة'))
        A(body('تُصمَّم تقارير مخصّصة على بيانات المنشأة وتُربَط داخل مركز التقارير في سنبلة، بحيث تظهر '
               'لمستخدميها كأي تقرير أصلي في النظام، بمعاييرها وصلاحياتها الخاصة، وتُطبع وتُصدَّر مثل باقي التقارير.',
               after=120))
        for h, t in [
            ('جرد الاحتياج', 'جلسة مع إدارة المنشأة لتحديد التقارير التي يحتاجها القرار فعلياً.'),
            ('التصميم والبناء', 'بناء كل تقرير بمعاييره وأعمدته وإجمالياته، ومراجعته مع المنشأة قبل اعتماده.'),
            ('الربط والصلاحيات', 'ربط التقرير في مركز التقارير وتحديد من يراه من المستخدمين.'),
        ]:
            A(bullet(t, h))
        A(spacer(150))
    A(spacer(50))

# ================= التنفيذ والشروط (تدفّق متّصل) =================
A(nsec('خطة التنفيذ'))

if 'vps' in HAS:
    first = ('تهيئة الخادم وتنصيب قاعدة البيانات' + (' وسنبلة ويب' if 'web' in HAS else '') +
             (' وربط ' + COPIES_THE if 'desktop' in HAS else '') + ' وتسليم النظام جاهزاً.')
elif HAS & {'desktop', 'web'}:
    first = joined(['تنصيب ' + COPIES_TEXT + ' على أجهزة المنشأة' if 'desktop' in HAS else '',
                    'تجهيز سنبلة ويب' if 'web' in HAS else '']) + ' وتسليم النظام جاهزاً.'
else:
    first = 'تجهيز بنود العرض وتسليمها جاهزة.'
phase_list = [('التجهيز والتسليم — يوم عمل واحد', first)]
if 'consulting' in HAS:
    phase_list.append(('الإعداد المحاسبي', 'بناء دليل الحسابات وإدخال البيانات الأساسية والأرصدة الافتتاحية.'))
if 'support' in HAS:
    phase_list.append(('التدريب', 'تدريب الفريق على الدورة المستندية والشاشات والتقارير.'))
phase_list.append(('التشغيل الفعلي', 'بدء استعمال النظام في العمل اليومي للمنشأة' + (' بمرافقة الفريق الفني' if 'support' in HAS else '') +
                   ('، ثم بناء التقارير الخاصة.' if 'reports' in HAS else '.')))
ORD = ['الأولى', 'الثانية', 'الثالثة', 'الرابعة', 'الخامسة', 'السادسة']
phw = [1950, CW - 1950]
ph_rows = []
for n, (title, desc) in enumerate(phase_list):
    wb = {'top': (4, 'FFFFFF'), 'bottom': (4, 'FFFFFF'), 'left': (4, 'FFFFFF'), 'right': (4, 'FFFFFF')}
    ph_rows.append(row([
        cell(para(run('المرحلة ' + ORD[n], sz=18, color='FFFFFF', b=True), align='center', after=0, line=270),
             w=phw[0], shd=GREEN, borders=wb),
        cell(para(run(title, sz=20, color=GREEN, b=True), align='right', after=30, line=270) +
             para(run(desc, sz=18, color=GREY), align='right', after=0, line=260),
             w=phw[1], shd=BG1, borders=wb),
    ], h=620))
A(table(ph_rows, phw, no_borders=True, cell_mar=(100, 160, 100, 160)))
A(spacer(70))
A(para(run('يكتمل التجهيز والتسليم (المرحلة الأولى) خلال يوم عمل واحد من اعتماد العرض واستلام بيانات الإعداد' +
           ('، وتجري المراحل التالية بالتوازي مع تشغيل المنشأة وحسب جاهزية فريقها.' if len(phase_list) > 1 else '.'),
           sz=18, color=GREY, i=True), align='right', after=0, line=280))

A(nsec('الشروط والأحكام'))
terms = [
    ('السداد', 'نصف القيمة عند اعتماد العرض، والنصف الباقي عند بدء التشغيل الفعلي.'),
    ('صلاحية العرض', 'هذا العرض صالح حتى ' + QVALID + '، وبعد هذا التاريخ يخضع للمراجعة.'),
]
if HAS & {'desktop', 'web'}:
    terms.append(('التراخيص', 'يغطي العرض عدد النسخ المذكور أعلاه، وأي نسخة إضافية تُسعَّر منفصلة.'))
terms += [
    ('التجديد', 'يُجدَّد العرض سنوياً بكامل بنوده وبالقيمة نفسها دون زيادة، ويُشعَر العميل قبل '
                'موعد التجديد بوقت كافٍ.'),
    ('البيانات', 'بيانات المنشأة ملك لها وحدها، وتُسلَّم لها نسخة كاملة منها عند الطلب في أي وقت.'),
    ('السرية', 'يلتزم فريق سنبلة بسرّية بيانات المنشأة، ولا يُطلَع عليها إلا بقدر ما يقتضيه الدعم.'),
    ('خارج النطاق', 'لا يشمل العرض أجهزة الحاسب والطابعات وأجهزة الباركود، ولا أي تطوير برمجي خاص' +
                    (' خارج نطاق التقارير المذكورة أعلاه.' if 'reports' in HAS else '.')),
]
tw2 = [2100, CW - 2100]
tr = []
for i, (k, v) in enumerate(terms):
    bgc = 'FFFFFF' if i % 2 == 0 else BG1
    bd = {'top': (4, LINE), 'bottom': (4, LINE), 'left': (4, LINE), 'right': (4, LINE)}
    tr.append(row([
        cell(para(run(k, sz=19, color=GREEN, b=True), align='right', after=0, line=270),
             w=tw2[0], shd=bgc, borders=bd),
        cell(para(run(v, sz=19, color=GREY), align='right', after=0, line=270),
             w=tw2[1], shd=bgc, borders=bd),
    ], h=420))
A(table(tr, tw2, cell_mar=(90, 150, 90, 150)))

# الخاتمة بعد الشروط مباشرة: صفحة الاعتماد وخانتا التوقيع حُذفتا (المالك 2026-11-22: «لا داعي له»)
A(spacer(420))
A(para(run('شكراً لثقتكم بسنبلة — نتطلّع إلى شراكة مثمرة ونمو مستمر لأعمالكم.',
           sz=21, color=GREEN, b=True), align='center', after=140, line=330, keep=True))
A(para(run('لأي استفسار حول بنود هذا العرض، فريق سنبلة على استعداد للتوضيح والمتابعة في أي وقت.',
           sz=18, color=GREY), align='center', after=0, line=290))

# ---------- التجميع ----------
if len(_args) < 1:
    sys.exit('الاستعمال: python build-quote.py "<مسار ملف الإخراج>.docx" [--data <ملف العرض>.json]')
save(X, _args[0], 'عرض سعر سنبلة — %s' % CLIENT, 'تم بناء العرض')
