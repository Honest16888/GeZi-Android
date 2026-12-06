#!/bin/bash
# 百度网盘接入 E2E（headless 服务 + 真实百度接口）
echo START
netstat -ano | grep -E ':4961[0-9]' | grep LISTENING | awk '{print $NF}' | sort -u | while read pid; do cmd //c "taskkill /F /PID $pid" >/dev/null 2>&1; done
cd GeZiMobile/src/GeZi.Headless/bin/Release/net8.0 || { echo CD_FAIL; exit 1; }
rm -rf /tmp/bd_data /tmp/bd_out
export GEZI_DATA=/tmp/bd_data GEZI_OUT=/tmp/bd_out GEZI_PORT=49613
dotnet GeZi.Headless.dll > /tmp/bd_srv.log 2>&1 &
SRV=$!
B=http://127.0.0.1:49613
J='Content-Type: application/json'
for i in 1 2 3 4 5 6 7 8 9 10; do
  if curl -s --max-time 2 "$B/api/state" > /dev/null 2>&1; then break; fi
  sleep 1
done

echo "== state"
curl -s --max-time 8 "$B/api/state" > /tmp/bd_state.json
python -c "
import json
d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/bd_state.json',encoding='utf-8'))
print('ver',d.get('version'),'platform',d.get('platform'),'accounts',[(a['kind'],a['name'],a['loggedIn']) for a in d['accounts']])
"

echo "== import fake cookie kind=4"
curl -s --max-time 30 -X POST "$B/api/account" -H "$J" -d '{"kind":4,"cookie":"BDUSS=fake1234567890abc; STOKEN=x"}'; echo
curl -s --max-time 8 "$B/api/state" > /tmp/bd_state.json
python -c "
import json
d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/bd_state.json',encoding='utf-8'))
print('after import:',[(a['kind'],a['name'],a['loggedIn']) for a in d['accounts'] if a['kind']==4])
"
sleep 1

echo "== parse fixture2 (dir share)"
curl -s --max-time 40 -X POST "$B/api/parse" -H "$J" -d '{"url":"https://pan.baidu.com/s/16qzfxGDRoxcqaZsz-ewc4w?pwd=1234"}' > /tmp/pt2.json
python -c "
import json
d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/pt2.json',encoding='utf-8'))
print('status',d.get('status'),'reason',d.get('reason',''),'entries',[(e['fid'][:40],e['name'][:24],e['isDir']) for e in d.get('entries',[])])
"
sleep 1

echo "== list subdir"
curl -s --max-time 40 -X POST "$B/api/list" -H "$J" -d '{"kind":4,"shareId":"6qzfxGDRoxcqaZsz-ewc4w","passcode":"1234","parentFid":"/21.ai绘画工具合集"}' > /tmp/ls2.json
python -c "
import json
d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/ls2.json',encoding='utf-8'))
es=d.get('entries',[])
print('subdir entries',len(es),[(e['fid'][:36],e['name'][:20],e['isDir']) for e in es[:3]])
"
sleep 1

echo "== parse WRONG passcode"
curl -s --max-time 40 -X POST "$B/api/parse" -H "$J" -d '{"url":"https://pan.baidu.com/s/17HpXPCAmJ2EdbEehWCRb-A?pwd=wrongpwd"}' > /tmp/bad.json
python -c "
import json
d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/bad.json',encoding='utf-8'))
print('status',d.get('status'),'reason',d.get('reason',''),'err',str(d.get('error',''))[:80])
"
sleep 1

echo "== parse fixture1 (file share)"
curl -s --max-time 40 -X POST "$B/api/parse" -H "$J" -d '{"url":"https://pan.baidu.com/s/17HpXPCAmJ2EdbEehWCRb-A?pwd=km5q"}' > /tmp/pt1.json
python -c "
import json
d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/pt1.json',encoding='utf-8'))
es=[e for e in d.get('entries',[]) if not e['isDir']]
print('status',d.get('status'),'files',[(e['fid'],e['name'][:30],e['size']) for e in es])
open(r'C:/Users/THINKP~1/AppData/Local/Temp/fid.txt','w').write(es[0]['fid'] if es else '')
"
sleep 1

echo "== download attempt (fake cookie → expect graceful baidu errno error)"
python -c "
import json
fid=open(r'C:/Users/THINKP~1/AppData/Local/Temp/fid.txt').read().strip()
d={'kind':4,'shareId':'7HpXPCAmJ2EdbEehWCRb-A','passcode':'km5q','rawUrl':'https://pan.baidu.com/s/17HpXPCAmJ2EdbEehWCRb-A?pwd=km5q','relDir':'','parentFid':'','files':[{'fid':fid,'name':'15.zip','size':84026841,'md5':'3adb49a0avf30b5455621da7f75e5026','sha1':'','sha256':'','token':'/github/15.zip'}]}
open('dl_e2e.json','w').write(json.dumps(d))
"
curl -s --max-time 60 -X POST "$B/api/download" -H "$J" --data-binary @dl_e2e.json > /tmp/dlres.json
python -c "
import json
try:
    d=json.load(open(r'C:/Users/THINKP~1/AppData/Local/Temp/dlres.json',encoding='utf-8'))
    print('download result:',{k:str(v)[:120] for k,v in d.items()})
except Exception as e:
    print('raw:',open(r'C:/Users/THINKP~1/AppData/Local/Temp/dlres.json',encoding='utf-8',errors='ignore').read()[:300])
"
sleep 1

echo "== speedtest kind4"
curl -s --max-time 20 -X POST "$B/api/speedtest" -H "$J" -d '{"kind":4}'; echo

kill $SRV 2>/dev/null
sleep 1
echo "== server log tail"
tail -8 /tmp/bd_srv.log
echo DONE
