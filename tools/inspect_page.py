import re
h = open(r'C:/Users/THINKP~1/AppData/Local/Temp/page.html', encoding='utf-8', errors='replace').read()

def grab(key, mx=400):
    k = '"' + key + '"'
    i = h.find(k)
    if i < 0:
        return '(absent)'
    j = h.find(':', i + len(k))
    if j < 0:
        return '(no colon)'
    j += 1
    while j < len(h) and h[j] in ' "':
        j += 1
    e = j
    while e < len(h) and e - j < mx and h[e] not in ',}':
        e += 1
    return h[j:e][:mx]

for k in ('Clink_info', 'Elink_info', 'csrf', 'bdstoken', 'timestamp', 'sign'):
    print(k, '=', repr(grab(k))[:400])
print('sign count', h.count('sign'), 'timestamp count', h.count('timestamp'))
for m in re.finditer(r'.{40}timestamp.{60}', h):
    print('TSCTX:', m.group(0)[:120])
    break
for m in re.finditer(r'.{30}sign.{60}', h):
    print('SIGNCTX:', m.group(0)[:110])
    break
