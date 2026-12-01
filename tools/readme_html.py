# Run from the repo root: python tools/readme_html.py README.md docs/README.html
# Converts the README's small Markdown subset (headings, lists, tables, code blocks, links,
# images, bold, italic, inline code) to the self-contained docs/README.html that ships in the package.
import re, sys, html

src, dst = sys.argv[1], sys.argv[2]
lines = open(src, encoding='utf-8').read().replace('\r\n', '\n').split('\n')

def slug(text):
    return re.sub(r'[^a-z0-9 -]', '', text.lower()).strip().replace(' ', '-')

def inline(t):
    t = html.escape(t, quote=False)
    codes = []
    def keep(m):
        codes.append('<code>' + m.group(1) + '</code>'); return '\0%d\0' % (len(codes) - 1)
    t = re.sub(r'`([^`]+)`', keep, t)
    t = re.sub(r'!\[([^\]]*)\]\(([^)]+)\)', r'<img src="\2" alt="\1" />', t)
    t = re.sub(r'\[([^\]]+)\]\(([^)]+)\)', r'<a href="\2">\1</a>', t)
    t = re.sub(r'\*\*([^*]+)\*\*', r'<strong>\1</strong>', t)
    t = re.sub(r'(?<![\w*])\*([^*]+)\*(?![\w*])', r'<em>\1</em>', t)
    t = re.sub(r'(?<![">])(https?://[^\s<]+)', r'<a href="\1">\1</a>', t)
    return re.sub(r'\0(\d+)\0', lambda m: codes[int(m.group(1))], t)

out, i, para = [], 0, []
def flush():
    if para: out.append('<p>' + inline(' '.join(para)) + '</p>'); para.clear()

while i < len(lines):
    line = lines[i]
    if line.startswith('```'):
        flush(); i += 1; block = []
        while not lines[i].startswith('```'):
            block.append(html.escape(lines[i])); i += 1
        out.append('<pre><code>' + '\n'.join(block) + '</code></pre>')
    elif re.match(r'#{1,6} ', line):
        flush(); n = len(line) - len(line.lstrip('#')); text = line[n:].strip()
        out.append('<h%d id="%s">%s</h%d>' % (n, slug(text), inline(text), n))
    elif line.startswith('- '):
        flush(); out.append('<ul>')
        while i < len(lines) and lines[i].startswith('- '):
            out.append('<li>' + inline(lines[i][2:]) + '</li>'); i += 1
        out.append('</ul>'); continue
    elif line.startswith('|'):
        flush(); rows = []
        while i < len(lines) and lines[i].startswith('|'):
            rows.append([c.strip() for c in lines[i].strip().strip('|').split('|')]); i += 1
        out.append('<table>')
        out.append('<tr>' + ''.join('<th>' + inline(c) + '</th>' for c in rows[0]) + '</tr>')
        for r in rows[2:]:
            out.append('<tr>' + ''.join('<td>' + inline(c) + '</td>' for c in r) + '</tr>')
        out.append('</table>'); continue
    elif line.strip() == '':
        flush()
    else:
        para.append(line.strip())
    i += 1
flush()

page = '''<!DOCTYPE html>
<html>
<head>
    <meta charset="utf-8">
    <title>Daggerfall Unity VR - README</title>
    <!-- Generated from README.md; edit that and regenerate, not this file -->
    <style>
        body { font-family: sans-serif; max-width: 900px; margin: 2em auto; padding: 0 1em; line-height: 1.5; }
        img { width: 100%; max-width: 600px; }
        table { border-collapse: collapse; margin: 1em 0; }
        th, td { border: 1px solid #999; padding: 4px 8px; text-align: left; vertical-align: top; }
        code { background: #eee; padding: 0 3px; }
        pre { background: #eee; padding: 8px; }
    </style>
</head>
<body>
''' + '\n'.join(out) + '\n</body>\n</html>\n'
open(dst, 'w', encoding='utf-8', newline='\r\n').write(page)
print('ok', len(out))
