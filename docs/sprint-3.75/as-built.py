"""Draw the actual baked centreline survey, independent of concept plates."""
from pathlib import Path
import json
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patheffects as pe
import numpy as np

root=Path(__file__).resolve().parent
data=json.loads((root/'../../Logs/current.json').read_text())
ink='#143042';blue='#2a59b1';purple='#84368d';red='#cd453a';teal='#067656';gold='#af5c04';paper='#f8f6ee'
fig=plt.figure(figsize=(16,10),facecolor=paper)
fig.text(.055,.929,'BREAKWATER    /    ENGINEERING SURVEY                                          SPRINT 3.75     •     INTEGRATION',fontsize=13,color=teal,weight='bold')
fig.text(.053,.857,'The street network in the simulation',fontsize=30,weight='bold',color=ink)
fig.text(.055,.813,'Baked alignments and lane choices    /    world 197    /    graph '+data['Fingerprint']+'    /    distances in kilometres',fontsize=13,color=ink)
ax=fig.add_axes([.044,.085,.59,.68],facecolor='#eae6d8')
def plot(a,p,c,w,z=3):
    a.plot(*np.array(p).T[:2],lw=w,color=c,zorder=z,solid_capstyle='round')
def tag(a,p,s,c=ink,fs=9):
    a.text(*p[:2],s,fontsize=fs,weight='bold',color=c,ha='center',va='center',zorder=14,path_effects=[pe.withStroke(linewidth=3,foreground=paper)])
def roads(a,m):
    for r in data['roads']:
        if 'Boundary return' in str(r['Name']): continue
        c,w={'Freeway':(ink,2.25),'Ramp':('#6f7c80',.93),'Arterial':('#816b4f',1.35)}.get(r['kind'],('#8c8679',.64))
        plot(a,r['points'],c,w*m)
    for rail in data['rail']:plot(a,rail,purple,1.18*m,4)
    for k,c in [('Freeway',blue),('Arterial',teal),('Backroads',gold)]:
        plot(a,data['routes'][k],c,2.35*m,5)
    for r in data['roads']:
        if 'Express' in str(r['Name']):plot(a,r['points'],red,2*m,8)
    for g in data['gates']:a.scatter(*g['at'][:2],s=57,c=purple,marker='X',edgecolor=paper,zorder=12)
    a.set_aspect('equal');a.grid(alpha=.22);a.tick_params(length=0,labelsize=10,colors=ink)
# The contour study and simulation use the same survey vertices.
import ast
controls=ast.parse((root/'atlas.py').read_text(encoding='utf-8-sig'))
shapes={n.targets[0].id:ast.literal_eval(n.value) for n in controls.body if isinstance(n,ast.Assign) and
        isinstance(n.targets[0],ast.Name) and n.targets[0].id in ('coast','isle','river')}
ax.fill(*np.array(shapes['coast']).T,color='#a7d9ea',zorder=1)
ax.fill(*np.array(shapes['isle']).T,color='#eae6d8',zorder=2)
plot(ax,shapes['river'],'#a7d9ea',7,2)
roads(ax,1)
ax.axis([0,12,0,10]);ax.set_xticks(range(13));ax.set_yticks(range(11))
for x,y,t in [(1.6,8.9,'Cliff Point'),(4.51,8.55,'Oaks'),(5.42,7.32,'Crown'),(2.53,5.5,'Narrows'),(1.76,1.49,'Strand'),(4.57,.54,'Airport'),(8.4,9.65,'Bowl'),(8.7,7.38,'Summit'),(10.81,5.39,'Clover'),(9.09,5.35,'Milk'),(5.71,4.77,'Stack'),(9.55,1.62,'Juniper'),(6.08,3.46,'Yard')]:tag(ax,(x,y),t)
for k in ['home','work']:
    ax.scatter(*data[k][:2],c=red,s=86,edgecolors=paper,zorder=15)
    x,y=data[k][:2]
    tag(ax,(x-.43 if k=='home' else x+.42,y-.18 if k=='home' else y+.2),k.upper(),red,8)
for gate in data['gates']:
    x,y=gate['at'][:2]
    tag(ax,(x-.26,y+.10),gate['Id'],purple,8)
express=next(r['points'] for r in data['roads'] if 'Express' in str(r['Name']))
for point,label in [(express[0],'ENTRY'),(express[-1],'REJOIN')]:
    x,y=point[:2]
    ax.scatter(x,y,c=paper,s=36,edgecolors=red,linewidths=1.8,zorder=15)
    tag(ax,(x-.57,y+.10),label,red,8)
tag(ax,(7.06,.9),'B / 11 / S',red,8)
tag(ax,(7.06,1.12),'Bypasses',red,8)
fig.text(.655,.74,'Crown  /  garage approaches',fontsize=16,color=ink,weight='bold')
inset=fig.add_axes([.656,.41,.296,.296],facecolor='#eae6d8')
roads(inset,1.35)
inset.axis([4.24,6.13,5.68,7.14])
inset.scatter(*data['work'][:2],c=red,s=80,edgecolors=paper,zorder=15)
tag(inset,(5.40,6.53),'FINCH',red,8)
for site in data['parking']:
    if site['Name'].startswith('G') and site['Capacity']>100:
        tag(inset,site['at'],site['Name'].split()[0],red,11)
for i,(name,c) in enumerate([('Freeway',blue),('Arterial',teal),('Backroads',gold),('Spine Express',red),('Rail and gates',purple)]):
    fig.text(.665,.353-.038*i,'━━   '+name,fontsize=12,weight='bold',color=c)
fig.text(.663,.077,'Routes use free-flow GPS preferences.\nShared stretches overlap. Gate markers show\nlegal road crossings, independent of service.',fontsize=11.5,color=ink,linespacing=1.45)
fig.text(.083,.026,'N ↑    /    reference survey     •     external staging tails clipped to the playable extent',fontsize=11,color=ink)
fig.savefig(root/'as-built.png',dpi=150)
