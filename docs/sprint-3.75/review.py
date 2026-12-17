"""Build the offline atlas and reading view from the plan's small Markdown subset."""
from pathlib import Path
import re,html
root=Path(__file__).parent
pics=sorted(root.glob('[0-9][0-9]-*.png'))
assert len(pics)==15
names='Baseline Relief Districts Freeways Streets Rail Flooding Commute Downtown Profiles Access Ramps Narrows Neighborhoods Gates'.split()
doc=['''<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Breakwater | Sprint 3.75 master plan</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#faf8ef;color:#163448;font:17px/1.57 system-ui,sans-serif}
a{color:#006954;text-underline-offset:3px}header,nav{background:#163448;color:white;padding:12px 4vw}
header{display:flex;gap:1em;align-items:center;flex-wrap:wrap}header b{letter-spacing:.14em;font-size:18px}header span{color:#a5dceb;font-size:14px;margin-right:auto}
header a{color:white}nav{padding-top:0;display:flex;flex-wrap:wrap;gap:5px}button,select{color:inherit;background:#224a60;border:0;padding:8px 12px;border-radius:4px;font:600 14px system-ui;cursor:pointer}
button:hover,button[aria-pressed=true]{background:#a5dceb;color:#163448}
#plate{width:100%;height:calc(100vh - 155px);min-height:340px;object-fit:contain;display:block}
#viewer{text-align:center;font-size:14px}main{max-width:1080px;margin:auto;padding:2em 4vw 6em}
main img{display:block;width:100%;border:1px solid #d4d6c8}h1,h2,h3{line-height:1.2;letter-spacing:-.02em}h2{color:#006954;margin:2em 0 1em;border-top:2px solid;padding-top:1em}
p,li{max-width:85ch}li{margin-bottom:.7em}.table{overflow:auto}table{border-collapse:collapse;font-size:15px}th,td{vertical-align:top;text-align:left;border-bottom:1px solid #bdcabc;padding:10px}th{background:#163448;color:white}td:first-child{font-weight:600}tr:nth-child(odd){background:#efeee5}
footer{position:sticky;bottom:0;background:#163448;color:white;display:flex;gap:1em;padding:7px 4vw;align-items:center}footer a{color:white;font-size:14px}select{max-width:65vw}
@media print{header,nav,footer,#viewer{display:none}main{padding:0}tr,img,h2,h3{break-inside:avoid}h2,h3{break-after:avoid}}
</style><body><header id="top"><b>BREAKWATER</b><span>3.75 &nbsp; / &nbsp; REVISION 02 &nbsp; • &nbsp; FINAL REVIEW</span><a href="as-built.png">Built network</a><a href="#plan">Read plan</a><a href="#s11">Decisions</a></header>
<nav aria-label="Map plates">''']
for i in [12,3,13,14,1,2,4,5,6,7,8,9,10,11,0]:
    doc.append(f'<button data-src="{pics[i].name}">{i:02} {names[i]}</button>')
doc.append('''</nav><div id="viewer"><a id="full" href="12-narrows.png"><img id="plate" alt="Narrows" src="12-narrows.png"></a>Choose a plate or press ← → &nbsp; / &nbsp; Select the image for full size</div><main id="plan">''')
def inline(s):
    s=html.escape(s)
    s=re.sub(r'!\[(.*?)\]\((.*?)\)',r'<a href="\2"><img loading="lazy" alt="\1" src="\2"></a>',s)
    s=re.sub(r'\[(.*?)\]\((.*?)\)',r'<a href="\2">\1</a>',s)
    s=re.sub(r'\*\*(.*?)\*\*',r'<strong>\1</strong>',s)
    return re.sub(r'`(.*?)`',r'<code>\1</code>',s)
options=[]
kind=None
for s in (root/'README.md').read_text(encoding='utf-8-sig').splitlines()+['']:
    mode='table' if s.startswith('|') else 'ol' if re.match(r'^\d+\. ',s) else 'ul' if s.startswith('- ') else None
    if kind!=mode:
        if kind:doc.append('</table></div>' if kind=='table' else f'</{kind}>')
        if mode:doc.append('<div class="table"><table>' if mode=='table' else f'<{mode}>')
        kind=mode
        head=True
    if not s:continue
    if mode=='table':
        if s.startswith('|---'):continue
        tag='th' if head else 'td'
        doc.append('<tr>'+''.join(f'<{tag}>{inline(t.strip())}</{tag}>' for t in s.strip('|').split('|'))+'</tr>')
        head=False
    elif mode:doc.append('<li>'+inline(s.split(' ',1)[1])+'</li>')
    elif s.startswith('#'):
        h,t=s.split(' ',1)
        ident=''
        if len(h)==2:
            i=len(options)+1
            ident=f' id="s{i}"'
            options.append(f'<option value="s{i}">{inline(t)}</option>')
        doc.append(f'<h{len(h)}{ident}>{inline(t)}</h{len(h)}>')
    else:doc.append('<p>'+inline(s)+'</p>')
assert len(options)==11
doc.append('''</main><footer><a href="#top">↑ Atlas</a><select aria-label="Jump to section" onchange="if(this.value)location.hash=this.value;this.selectedIndex=0"><option value="">Jump to section</option>'''+''.join(options)+'''</select></footer>
<script>
const buttons=Array.from(document.querySelectorAll('nav button')),img=document.querySelector('#plate');
let n=0;
function show(i){
 n=(i+buttons.length)%buttons.length;
 buttons.forEach((b,j)=>b.setAttribute('aria-pressed',String(j===n)));
 img.src=buttons[n].dataset.src;img.alt=buttons[n].textContent;document.querySelector('#full').href=img.src;
}
buttons.forEach((b,i)=>b.onclick=()=>show(i));show(0);
document.addEventListener('keydown',e=>{
 if(e.target.tagName==='SELECT'||e.altKey||e.ctrlKey||img.getBoundingClientRect().bottom<0)return;
 if(e.key==='ArrowLeft'||e.key==='ArrowRight'){show(n+(e.key==='ArrowRight'?1:-1));e.preventDefault()}
});
</script></body></html>''')
out='\n'.join(doc)
for link in re.findall(r'(?:href|src)="([^"]+)"',out):
    if link.startswith('#'):assert 'id="'+link[1:]+'"' in out,link
    elif not link.startswith('https://') and link!='atlas.html':assert (root/link).is_file(),link
assert out.count('<img ')==16
(root/'atlas.html').write_text(out,encoding='utf-8')
print('15 plates, 11 sections, local links checked')

