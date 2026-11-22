# -*- coding: utf-8 -*-
"""أدوات مستندات سنبلة (.docx) المشتركة: الهوية البصرية، الفقرات والجداول بالعربية، والتجميع فوق template.docx.

يستعملها build-quote.py (عرض السعر) و build-contract.py (العقد)، فيبقى للتصميم مصدر واحد.
"""
import re, os, shutil, zipfile, sys, tempfile, atexit, json

# طرفية Windows تفتح على cp1252، فأي مسار عربي يُطبَع يُسقط السكربت بعد نجاح البناء
for _stream in (sys.stdout, sys.stderr):
    try:
        _stream.reconfigure(encoding='utf-8', errors='replace')
    except Exception:
        pass

BASE     = os.path.dirname(os.path.abspath(__file__))
TEMPLATE = os.path.join(BASE, 'template.docx')
_tmp     = tempfile.mkdtemp(prefix='sonbola-quote-')
atexit.register(lambda: shutil.rmtree(_tmp, ignore_errors=True))
SRC = os.path.join(_tmp, 'template')
OUT = os.path.join(_tmp, 'out')

if not os.path.isfile(TEMPLATE):
    sys.exit('القالب غير موجود: ' + TEMPLATE)
with zipfile.ZipFile(TEMPLATE) as _z:
    _z.extractall(SRC)

# ---------- الهوية البصرية ----------
GREEN = '1C4536'   # الأخضر الأساسي (الشعار)
GOLD  = 'D3A03C'   # الذهبي (الشعار)
SOFT  = '46695B'   # نص ثانوي
BG1   = 'F2F7F4'   # خلفية فاتحة جداً
BG2   = 'E2EDE6'   # خلفية فاتحة
LINE  = 'D5E2DA'   # حدود
GREY  = '5C6B64'
PALE  = 'CFE0D6'
FONT  = 'Cairo'

CW = 9752  # عرض منطقة الكتابة بالـ twips

def esc(t):
    return (t.replace('&', '&amp;').replace('<', '&lt;').replace('>', '&gt;'))

def rpr(sz=20, color=SOFT, b=False, i=False, spacing=None, rtl=True):
    s = '<w:rPr><w:rFonts w:ascii="%s" w:hAnsi="%s" w:cs="%s"/>' % (FONT, FONT, FONT)
    if b: s += '<w:b/><w:bCs/>'
    if i: s += '<w:i/><w:iCs/>'
    if spacing is not None: s += '<w:spacing w:val="%d"/>' % spacing
    s += '<w:color w:val="%s"/><w:sz w:val="%d"/><w:szCs w:val="%d"/>' % (color, sz, sz)
    s += '<w:rtl/>' if rtl else '<w:rtl w:val="0"/>'
    s += '</w:rPr>'
    return s

def run(text, **kw):
    if text == '':
        return ''
    return '<w:r>%s<w:t xml:space="preserve">%s</w:t></w:r>' % (rpr(**kw), esc(text))

def ltr(text, **kw):
    """نص لاتيني/رقمي يُعرض بترتيبه الصحيح داخل فقرة عربية"""
    kw['rtl'] = False
    return run(text, **kw)

def para(runs, align='both', before=0, after=120, line=300, shd=None,
         ind_l=0, ind_r=0, border_bottom=None, border_top=None, keep=False,
         border_left=None, line_auto=False):
    p = '<w:p><w:pPr><w:bidi/>'
    if keep: p += '<w:keepNext/><w:keepLines/>'
    if shd: p += '<w:shd w:val="clear" w:color="auto" w:fill="%s"/>' % shd
    bd = ''
    if border_top: bd += '<w:top w:val="single" w:sz="%d" w:space="2" w:color="%s"/>' % border_top
    if border_bottom: bd += '<w:bottom w:val="single" w:sz="%d" w:space="4" w:color="%s"/>' % border_bottom
    if border_left: bd += '<w:right w:val="single" w:sz="%d" w:space="6" w:color="%s"/>' % border_left
    if bd: p += '<w:pBdr>%s</w:pBdr>' % bd
    rule = 'auto' if line_auto else 'exact'
    p += '<w:spacing w:before="%d" w:after="%d" w:line="%d" w:lineRule="%s"/>' % (before, after, line, rule)
    if ind_l or ind_r:
        p += '<w:ind w:left="%d" w:right="%d"/>' % (ind_l, ind_r)
    # كل فقرة هنا bidi، وWord يقرأ jc فيها منطقياً: left = بداية السطر (اليمين) و right = نهايته (اليسار).
    # align في هذا الملف بصري (right = يمين الصفحة)، فيُقلب هنا. قبل 2026-11-22 كُتب كما هو فظهر كل عنوان
    # ونص «محاذى لليمين» في جهة اليسار (ملاحظة المالك: «المحاذاة والتنسيق انجليزي من الشمال لليمين»).
    jc = {'right': 'left', 'left': 'right'}.get(align, align)
    p += '<w:jc w:val="%s"/></w:pPr>' % jc
    p += runs if isinstance(runs, str) else ''.join(runs)
    p += '</w:p>'
    return p

def spacer(h=120):
    return '<w:p><w:pPr><w:bidi/><w:spacing w:before="0" w:after="0" w:line="%d" w:lineRule="exact"/></w:pPr></w:p>' % h

def page_break():
    return ('<w:p><w:pPr><w:bidi/><w:spacing w:after="0" w:line="20" w:lineRule="exact"/></w:pPr>'
            '<w:r><w:br w:type="page"/></w:r></w:p>')

# ---------- الجداول ----------
def cell(content, w, shd=None, span=None, valign='center', borders=None):
    c = '<w:tc><w:tcPr><w:tcW w:w="%d" w:type="dxa"/>' % w
    if span: c += '<w:gridSpan w:val="%d"/>' % span
    if borders is not None:
        bd = '<w:tcBorders>'
        for side, v in borders.items():
            if v is None:
                bd += '<w:%s w:val="nil"/>' % side
            else:
                bd += '<w:%s w:val="single" w:sz="%d" w:space="0" w:color="%s"/>' % (side, v[0], v[1])
        bd += '</w:tcBorders>'
        c += bd
    if shd: c += '<w:shd w:val="clear" w:color="auto" w:fill="%s"/>' % shd
    c += '<w:vAlign w:val="%s"/></w:tcPr>' % valign
    c += content if content else spacer(10)
    c += '</w:tc>'
    return c

def row(cells, h=0, header=False):
    r = '<w:tr><w:trPr>'
    if header: r += '<w:tblHeader/>'
    r += '<w:cantSplit/>'
    if h: r += '<w:trHeight w:val="%d" w:hRule="atLeast"/>' % h
    r += '</w:trPr>' + ''.join(cells) + '</w:tr>'
    return r

def table(rows, widths, borders_color=LINE, borders_sz=4, inside=True,
          cell_mar=(70, 130, 70, 130), no_borders=False):
    t = '<w:tbl><w:tblPr><w:bidiVisual/><w:tblW w:w="%d" w:type="dxa"/><w:jc w:val="center"/>' % sum(widths)
    if no_borders:
        t += ('<w:tblBorders><w:top w:val="nil"/><w:left w:val="nil"/><w:bottom w:val="nil"/>'
              '<w:right w:val="nil"/><w:insideH w:val="nil"/><w:insideV w:val="nil"/></w:tblBorders>')
    else:
        b = '<w:tblBorders>'
        for s in ('top', 'left', 'bottom', 'right'):
            b += '<w:%s w:val="single" w:sz="%d" w:space="0" w:color="%s"/>' % (s, borders_sz, borders_color)
        for s in ('insideH', 'insideV'):
            if inside:
                b += '<w:%s w:val="single" w:sz="%d" w:space="0" w:color="%s"/>' % (s, borders_sz, borders_color)
            else:
                b += '<w:%s w:val="nil"/>' % s
        b += '</w:tblBorders>'
        t += b
    t += '<w:tblLayout w:type="fixed"/>'
    t += ('<w:tblCellMar><w:top w:w="%d" w:type="dxa"/><w:left w:w="%d" w:type="dxa"/>'
          '<w:bottom w:w="%d" w:type="dxa"/><w:right w:w="%d" w:type="dxa"/></w:tblCellMar>' % cell_mar)
    t += ('<w:tblLook w:val="04A0" w:firstRow="1" w:lastRow="0" w:firstColumn="0" '
          'w:lastColumn="0" w:noHBand="0" w:noVBand="1"/>')
    t += '</w:tblPr><w:tblGrid>'
    for w in widths:
        t += '<w:gridCol w:w="%d"/>' % w
    t += '</w:tblGrid>' + ''.join(rows) + '</w:tbl>'
    return t

# ---------- مكوّنات التصميم ----------
def logo(cx=2400000, cy=769500):
    return ('<w:r><w:rPr><w:noProof/></w:rPr><w:drawing><wp:inline distT="0" distB="0" distL="0" distR="0">'
            '<wp:extent cx="%d" cy="%d"/><wp:effectExtent l="0" t="0" r="0" b="0"/>'
            '<wp:docPr id="900" name="logo" descr="سنبلة"/><wp:cNvGraphicFramePr>'
            '<a:graphicFrameLocks xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" noChangeAspect="1"/>'
            '</wp:cNvGraphicFramePr><a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">'
            '<a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">'
            '<pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture"><pic:nvPicPr>'
            '<pic:cNvPr id="0" name="logo.png"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill>'
            '<a:blip r:embed="rId8"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill><pic:spPr>'
            '<a:xfrm><a:off x="0" y="0"/><a:ext cx="%d" cy="%d"/></a:xfrm>'
            '<a:prstGeom prst="rect"><a:avLst/></a:prstGeom></pic:spPr></pic:pic>'
            '</a:graphicData></a:graphic></wp:inline></w:drawing></w:r>') % (cx, cy, cx, cy)

def section(title, num=None):
    """عنوان قسم: الرقم الذهبي ثم العنوان، وتحته خط ذهبي"""
    # الرقم أولاً في الترتيب المنطقي: في فقرة من اليمين إلى اليسار يظهر على يمين العنوان («04  خطة التنفيذ»)
    runs = (ltr(num, sz=20, color=GOLD, b=True) + run('   ', sz=20)) if num else ''
    runs += run(title, sz=26, color=GREEN, b=True)
    return para(runs, align='right', before=240, after=140, line=360, keep=True,
                border_bottom=(8, GOLD))

def sub(title):
    return para(run(title, sz=21, color=GREEN, b=True), align='right',
                before=170, after=90, line=300, keep=True)

def body(text, after=110, align='both'):
    return para(run(text, sz=20, color=GREY), align=align, after=after, line=320)

def bullet(text, bold_head=None, tail=None):
    runs = run('▪  ', sz=20, color=GOLD, b=True)
    if bold_head:
        runs += run(bold_head, sz=20, color=GREEN, b=True) + run('  ', sz=20)
    runs += run(text, sz=20, color=GREY)
    if tail:
        runs += tail
    return para(runs, align='both', after=60, line=300, ind_r=170)

def money(v, sz=20, color=GREEN, b=True):
    """مبلغ بالدولار بترتيب صحيح"""
    return ltr(v + ' $', sz=sz, color=color, b=b)

# ---------- البنود ----------
# نوع البند من اسمه لعرض حُفظ قبل أن تُكتب الأنواع (2026-11-22)
KEY_NAMES = [('desktop', 'ترخيص سنبلة ديسكتوب'), ('web', 'سنبلة ويب'), ('vps', 'تجهيز واستضافة خادم'),
              ('services', 'اشتراك خدمات سنبلة'), ('support', 'الدعم الفني'),
              ('reports', 'إعداد وربط التقارير الخاصة'), ('consulting', 'الاستشارات المحاسبية')]
def key_of(it):
    k = str(it.get('key') or '')
    if k:
        return k
    n = str(it.get('name', ''))
    for key, prefix in KEY_NAMES:
        if n.startswith(prefix):
            return key
    return ''

def joined(parts):
    """أ، ب، وج"""
    parts = [p for p in parts if p]
    if len(parts) <= 1:
        return ''.join(parts)
    return '، '.join(parts[:-1]) + '، و' + parts[-1]

# ---------- التجميع ----------
def save(X, dest, title, done='تم البناء'):
    """يجمع المحتوى فوق القالب ويكتب ملف .docx"""
    old = open(os.path.join(SRC, 'word', 'document.xml'), encoding='utf-8').read()
    head = old[:old.find('<w:body>') + len('<w:body>')]
    sect = re.search(r'<w:sectPr.*?</w:sectPr>', old, re.S).group(0)
    # اتجاه القسم من اليمين إلى اليسار (ترتيبه في المخطط: بعد w:cols وقبل w:docGrid)
    if '<w:bidi/>' not in sect:
        assert '<w:docGrid' in sect
        sect = sect.replace('<w:docGrid', '<w:bidi/><w:docGrid', 1)
    doc = head + ''.join(X) + sect + '</w:body></w:document>'

    if os.path.isdir(OUT):
        shutil.rmtree(OUT)
    shutil.copytree(SRC, OUT)
    open(os.path.join(OUT, 'word', 'document.xml'), 'w', encoding='utf-8').write(doc)

    # النمط الافتراضي للمستند عربي: أي فقرة جديدة يكتبها المستخدم تبدأ من اليمين
    stl = os.path.join(OUT, 'word', 'styles.xml')
    st = open(stl, encoding='utf-8').read()
    assert '<w:pPrDefault><w:pPr>' in st
    if '<w:pPrDefault><w:pPr><w:bidi/>' not in st:
        st = st.replace('<w:pPrDefault><w:pPr>', '<w:pPrDefault><w:pPr><w:bidi/>', 1)
    # نمط Normal: ‎pPr‎ يسبق ‎rPr‎ في المخطط
    nrm = re.search(r'<w:style w:type="paragraph" w:default="1" w:styleId="Normal">.*?</w:style>', st, re.S)
    assert nrm, 'نمط Normal غير موجود في القالب'
    if '<w:bidi/>' not in nrm.group(0):
        st = st.replace(nrm.group(0),
                        nrm.group(0).replace('<w:rPr>', '<w:pPr><w:bidi/></w:pPr><w:rPr>', 1), 1)
    open(stl, 'w', encoding='utf-8').write(st)
    assert st.count('<w:bidi/>') >= 2, st.count('<w:bidi/>')

    # التذييل سطر من اليسار إلى اليمين (أيقونة البريد ثم البريد، أيقونة الموقع ثم الموقع، ثم الاسم والشعار): الفقرات
    # صارت من اليمين إلى اليسار افتراضياً أعلاه، فبعثرت ترتيبه وأبعدت البريد عن أيقونته - تُثبَّت فقرته صراحة
    for f in os.listdir(os.path.join(OUT, 'word')):
        if re.match(r'footer\d*\.xml$', f):
            fp = os.path.join(OUT, 'word', f)
            x = open(fp, encoding='utf-8').read()
            x2 = re.sub(r'(<w:pPr>(?:(?!</w:pPr>).)*?)(<w:spacing |<w:jc )',
                        lambda m: m.group(1) + '<w:bidi w:val="0"/>' + m.group(2)
                        if '<w:bidi' not in m.group(1) else m.group(0), x, flags=re.S)
            open(fp, 'w', encoding='utf-8').write(x2)

    core = os.path.join(OUT, 'docProps', 'core.xml')
    c = open(core, encoding='utf-8').read()
    title_tag = '<dc:title>%s</dc:title>' % esc(title)
    if '<dc:title>' in c:
        c = re.sub(r'<dc:title>.*?</dc:title>', title_tag, c, flags=re.S)
    else:
        c = c.replace('</cp:coreProperties>', title_tag + '</cp:coreProperties>')
    open(core, 'w', encoding='utf-8').write(c)

    dest = os.path.abspath(dest)
    if os.path.exists(dest):
        os.remove(dest)
    zf = zipfile.ZipFile(dest, 'w', zipfile.ZIP_DEFLATED)
    zf.write(os.path.join(OUT, '[Content_Types].xml'), '[Content_Types].xml')
    for root, dirs, files in os.walk(OUT):
        for f in files:
            full = os.path.join(root, f)
            rel = os.path.relpath(full, OUT).replace('\\', '/')
            if rel == '[Content_Types].xml':
                continue
            zf.write(full, rel)
    zf.close()
    print('%s: %s  (%.1f ميجابايت)' % (done, dest, os.path.getsize(dest) / 1048576.0))
