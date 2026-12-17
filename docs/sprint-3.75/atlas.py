import matplotlib as mpl
mpl.use('Agg')
import matplotlib.pyplot as plt
from matplotlib import patheffects as pe,patches as P
from matplotlib.colors import LinearSegmentedColormap
import numpy as np,json,csv
from pathlib import Path
import textwrap
ink='#163448';teal='#007864';red='#bd4233';gold='#bd710c';blue='#2559aa';purple='#803d87';sea='#a5dceb';paper='#faf8ef'
mpl.rcParams.update({'font.family':'DejaVu Sans','text.color':ink,'axes.edgecolor':ink,'xtick.color':ink,'ytick.color':ink,'axes.labelcolor':ink})
def page(num,title,sub,notes,b=(0,12,0,10),tick=1):
 global f,a
 f=plt.figure(figsize=(16,10),facecolor=paper)
 f.text(.052,.93,'BREAKWATER    /    GEOGRAPHY MATTERS                                       MUNICIPAL PLANNING     •     3.75     /     '+num,fontsize=12,weight='bold',color=teal)
 f.text(.05,.865,title,fontsize=28,weight='bold')
 f.text(.052,.83,sub,fontsize=12)
 a=f.add_axes([.045,.09,.6,.70],facecolor='#eeeade')
 a.set_aspect('equal');a.set_xticks(np.arange(b[0],b[1]+.001,tick));a.set_yticks(np.arange(b[2],b[3]+.001,tick))
 a.axis(b);a.tick_params(length=0,pad=7,labelsize=10)
 f.text(.08,.031,'N ↑     /     kilometres east and north                                      CONCEPT     •     NOT FOR CONSTRUCTION',fontsize=10)
 y=.763
 for col,h,desc in notes:
  f.text(.66,y,h,color=col,fontsize=14,weight='bold')
  body=textwrap.fill(desc,46)
  f.text(.66,y-.017,body,va='top',fontsize=11.5,linespacing=1.38)
  y-=.064+.022*(body.count('\n')+1)
 if y<-.03: print('check notes',num,y)
def save(name):
 a.grid(alpha=.15,color=ink)
 f.savefig(name+'.png',dpi=155);plt.close(f)
def line(p,c=ink,w=2,z=4,ls='-',edge=0):
 l,=a.plot(*np.array(p).T[:2],color=c,lw=w,zorder=z,ls=ls,solid_capstyle='round',solid_joinstyle='round')
 if edge:l.set_path_effects([pe.Stroke(linewidth=w+edge,foreground=paper),pe.Normal()])
def label(x,y,s,c=ink,n=10):
 a.text(x,y,s,ha='center',va='center',color=c,fontsize=n,weight='bold',zorder=18,path_effects=[pe.withStroke(linewidth=3,foreground=paper)])
def dot(x,y,c=ink,m='o',s=50):
 a.scatter(x,y,s=s,c=c,marker=m,zorder=13,edgecolors='white',linewidths=1)
def pin(x,y,s,c=ink,dx=0,dy=.24):
 dot(x,y,c);label(x+dx,y+dy,s,c)
def poly(p,c,z=1,alpha=1):
 a.add_patch(P.Polygon(p,facecolor=c,alpha=alpha,zorder=z))
coast=[(0,0),(1.05,0),(.94,1.2),(1.08,2.65),(.9,3.52),(.83,4.36),(1.06,4.65),(1.15,4.28),(1.22,3.72),(1.67,3.56),(2.16,3.84),(2.76,3.83),(3.1,4.42),(2.79,4.89),(3.08,5.4),(2.8,5.87),(2.18,5.76),(2,5.3),(1.64,5.6),(1.6,6.25),(1.1,6.65),(.95,5.83),(1.2,5.15),(.96,5.02),(.7,5.73),(.62,6.7),(.98,7.14),(.79,7.9),(1,8.45),(.69,9.35),(.9,10),(0,10)]
isle=[(1.44,4.66),(1.67,4.18),(2.2,4.35),(2.42,4.86),(2.09,5.1),(1.85,4.84)]
river=[(2.85,4.48),(3.65,4.62),(4.32,4.51),(5.15,4.76),(6.36,4.62),(7.5,4.74),(8.55,4.56),(9.58,4.78),(10.55,4.6),(11.35,4.82),(12,4.71)]
creek=[(8.55,4.56),(8.22,5.21),(8.09,6.22),(8.32,6.83),(8.13,7.5),(8.48,8.27),(8.54,10)]
x,y=np.meshgrid(np.linspace(0,12,481),np.linspace(0,10,401))
def hill(i,j,u,v):return np.exp(-((x-i)/u)**2-((y-j)/v)**2)
r=y-np.interp(x,*np.array(river).T)
h=(9+5*x/12+36*hill(9.6,2,2.3,1.5)+73*hill(5.9,6.95,2.8,2.1)+179*hill(10.95,7.7,1.1,1.53)+114*hill(9.94,8.9,1.16,1.25)+92*hill(1.8,8.98,1.38,1.75)+119*hill(11.8,1.5,1.45,2.5)+19*hill(7.8,8.8,2,2))*(1-.69*np.exp(-(r/.72)**2))*np.clip((x-.88)/2.3,.08,1)
# Fit broad relief to indicative bank, saddle and shelf controls, not engineered road levels.
from scipy.interpolate import RBFInterpolator
from scipy.ndimage import binary_propagation
controls=[(i,j,1+(i-3)*.26) for i,j in river]+[(3.45,4.13,9),(5.07,4.13,8),(6.5,4.13,7),(7.45,4.13,9),(8.8,4.13,11),(10.25,4.13,12),(12,4.13,17),(5.07,3.9,8),(5.07,3.55,13),(7.45,3.55,13),(8.8,3.55,13),(7.45,3,27),(8.8,4.85,11),(8.55,5.35,17),(8.22,5.21,8),(8.09,6.22,14),(7.45,5.2,18),(6.5,4.83,13),(6.5,6.03,75),(6.5,6.45,79),(5.45,6.45,72),(4.48,6,61),(4.48,7.1,71),(7.45,6.45,66),(9.45,6.95,39),(9.46,9.54,51),(9.4,8,124),(10.25,7.15,65),(8.28,9.16,51),(10.96,7.72,201),(4.8,.8,14),(3.92,4.56,4),(3.92,4.31,4),(3.18,5.41,6),(9.65,2.6,43),(10.25,3,33),(3.5,3,16),(4.86,2.69,19),(3.87,3.9,9),(8.8,6.45,37),(8.95,5.88,27)]
adj=RBFInterpolator(np.array(controls)[:,:2],np.array([z-h[round(j*40),round(i*40)] for i,j,z in controls]),kernel='gaussian',epsilon=1.5,smoothing=.002)
h=np.maximum(.45,h+adj(np.c_[x.ravel(),y.ravel()]).reshape(h.shape))
def base(strong=False):
 a.imshow(h,origin='lower',extent=[0,12,0,10],cmap=LinearSegmentedColormap.from_list('land',['#e7e3c8','#bacead','#93b79d','#e0ca91','#c48d6c','#896257']),alpha=1 if strong else .43,vmin=0,vmax=195)
 if strong:
  ct=a.contour(x,y,h,[5,10,20,40,60,80,100,120,140,160,180],colors=ink,linewidths=.55,alpha=.55)
  a.clabel(ct,fontsize=8,inline=True)
 poly(coast,sea,2);poly(isle,'#f0dfb0',3)
 line(river,sea,9,3);line(creek,sea,3,3)
 label(.39,2.45,'PACIFIC',blue,8)
page('01','Two shelves and a drowned river mouth','Natural relief study   /   contours in metres above mean sea level   /   spot targets precede local cuts and grading',[
(teal,'01   /   The long way round','Salt Hook curls north. Across the inlet, the lighthouse is visible from a beach just 400 m away. Keep the navigation gap open.'),
(blue,'02   /   Tern River  ←','A broad wash drains west into the lagoon. Preserve both banks for overflow and a trail. The north tributary splits the farm terraces.'),
(ink,'03   /   The shelves','Concentrate jobs above the north bluff and housing on the southeast bench. Leave the flat south apron for aviation and industry.'),
(red,'04   /   Switchback Range','Fold two ridges around a saddle. Pass traffic can climb over it or bore through it. Reserve the high forest and eastern gullies.'),
(gold,'05   /   Western cliffs','A second, isolated headland frames the beach. Keep the crest quiet and the south face steep.')])
base(True)
for i,j,s in [(1.56,8.55,'Cliff Point'),(1.99,4.6,'Kite'),(1.27,3.22,'Salt Hook'),(2.38,5.36,'Lagoon'),(5.86,6.82,'Crown Mesa'),(9.5,2.42,'South Bench'),(5,1.29,'South apron'),(6,4.33,'←  TERN WASH'),(8.83,6.02,'Milk Flats'),(10.95,7.72,'Radio Peak'),(10.02,9.28,'North Spur'),(11.1,1.46,'Dry Hills'),(3.8,8.65,'Oak reserve')]:label(i,j,s)
save('01-relief')
home=(9.65,2.6);work=(5.45,6.45)
districts=[(1.63,8.5,1.18,2.15,'Cliff Point'),(1.68,2.32,1.16,2.31,'Strand'),(2.53,6.42,1.42,.87,'Marina'),(1.91,4.6,.68,.49,'Kite'),(4.48,8.13,1.55,1.35,'Oaks'),(5.2,6.44,1.99,1.62,'Crown'),(7.17,7.47,1.34,.89,'Mercy'),(8.28,9.16,1.55,1.08,'Bowl'),(9.42,6.95,1.38,1.13,'Summit'),(8.87,5.6,1.29,1.17,'Dairy'),(10.89,8.06,1.27,1.49,'Radio'),(9.53,2.43,1.87,1.64,'Juniper'),(7.55,2.6,1.76,1.14,'Cartwheel'),(5.89,3.26,2.11,.76,'Foundry'),(4.82,.88,2.58,1.18,'Airfield'),(3.82,2.47,1.69,.82,'Layover'),(10.96,1.3,1.36,1.71,'Dry Creek')]
page('02','Where the trips begin and end','Land reservations   /   schematic catchments, not parcel boundaries   /   white space is intentional',[
(red,'Jobs   /   two morning peaks','Crown has the fin tower, arena, market and civic offices. Summit faces the opposite way, with offices under the radio towers.'),
(teal,'Homes   /   two scales','Juniper apartments empty into Cartwheel retail traffic. Oaks has deep driveways and school runs. Cliff Point gets hillside villas.'),
(purple,'Visitors   /   different clocks','Strand skatepark and boardwalk, island resort, yacht basin, golf, hospital, stadium and airport hotels sustain off-peak journeys.'),
(gold,'Production   /   keep turning room','Foundry handles transfers. Dairy feeds city markets. Dry Creek ranches send trucks past the subdivisions. Reserve a runway extension west.'),
(ink,'H → W   /   opening commute','Water tower to fin tower. The river lies between them. A second job at Summit reverses the preferred approach.')])
base()
for i,(u,v,w,d,s) in enumerate(districts):
 c=[teal,purple,purple,purple,teal,red,purple,purple,red,gold,ink,teal,gold,gold,purple,purple,gold][i]
 a.add_patch(P.Ellipse((u,v),w,d,color=c,alpha=.29,zorder=4));label(u,v,s,c,11)
for u,v,s in [(3,7.36,'Golf'),(4.53,5.96,'Arena'),(7.45,1.12,'Sports park'),(2.5,3.3,'Beach lots'),(3.2,9.35,'Cemetery'),(6.18,1.44,'Cargo')]:pin(u,v,s,ink,0,-.21)
pin(*home,'H',teal,.29,.23);pin(*work,'W',red,.2,.3)
save('02-districts')

from scipy.interpolate import CubicSpline
def sweep(points,start=None,end=None):
 d=np.r_[0,np.cumsum(np.linalg.norm(np.diff(points,axis=0),axis=1))]
 return CubicSpline(d,points,bc_type=tuple('natural' if v is None else (1,v) for v in [start,end]))(np.unique(np.r_[d,np.arange(0,d[-1],.018)]))
T=(3.54,4.65);Y=(3.63,7.43);E5=(3.06,8.42)
shared=sweep([T,(3.49,5.04),(3.35,5.61),(3.39,6.02),(3.62,6.83),Y],(-.08,1),(-.05,1))
coastway=sweep([Y,(3.52,7.77),E5,(2.86,8.95),(2.95,9.52),(2.92,10)],(-.05,1))
north=sweep([Y,(3.93,7.91),(4.7,8.39),(5.45,8.35),(6.04,8.23),(6.5,8.35),(7.31,8.57),(8.28,8.35),(9.12,8.19),(9.87,7.72),(10.25,7.15)],(-.05,1),(-.05,-1))
east=sweep([(10.25,7.15),(10.17,6.54),(10.04,5.79),(10.18,4.83),(10.25,4.13),(10.25,3)],(-.05,-1),(0,-1))
south=sweep([(10.25,3),(10,2.07),(9.18,1.57),(8.29,1.59),(7.45,1.85),(6.5,1.85),(5.69,1.72),(4.86,1.85),(4.08,2.11),(3.45,3),(3.38,3.76),T],(0,-1),(-.08,1))
ring=np.vstack([shared,north[1:],east[1:],south[1:]])
val=sweep([T,(3.76,4.25),(4.15,4.14),(4.62,4.09),(5.07,4.13),(5.78,4.21),(6.5,4.13),(7.12,4.08),(7.45,4.13),(8.14,4.22),(8.8,4.13),(9.44,4.03),(10.25,4.13),(11.16,4.29),(12,4.13)],(.08,-1))
sp=sweep([(6.14,0),(6.27,.68),(6.5,1.85),(6.5,3),(6.42,3.65),(6.5,4.13),(6.66,4.78),(6.64,5.18),(6.5,6.45),(6.36,7.47),(6.5,8.35),(6.89,9.21),(6.83,10)])
def segment(p,i,j):
 return p[np.argmin(np.linalg.norm(p-i,axis=1)):np.argmin(np.linalg.norm(p-j,axis=1))+1]
def free(c=ink,w=4):
 for p in (ring,val,sp,coastway):line(p,c,w,6,edge=2)
def length(path):return np.linalg.norm(np.diff(path,axis=0),axis=1).sum()
assert np.allclose(ring[0],ring[-1]) and np.allclose(val[0],T) and np.allclose(coastway[0],Y)
print('ring / common / coast / Wash / Spine / total',*[round(length(z),3) for z in [ring,shared,coastway,val,sp]],sum(map(length,[ring,coastway,val,sp])))
print('3-7 via east',length(segment(ring,(8.28,8.35),(4.86,1.85))))
h1=[home,(9.65,3),(10.25,3)]
h2=[(9.65,3),(8.8,3),(7.45,3),(6.5,3),(4.08,2.52),(3.45,3),(2.1,3),(1.52,2.35)]
top=[(2.43,6.45),(3.45,6.45),work,(6.5,6.45),(7.45,6.45),(8.8,6.45),(9.45,6.95),(10.25,7.15)]
high=[(7.45,1.15),(7.45,3),(7.45,6.45),(7.45,7.5),(8.28,8.35),(8.28,9.16)]
farm=[(8.8,3),(8.8,4.8),(8.64,5.32),(8.95,5.88),(8.8,6.45)]
beach=[(1.08,9.95),(1.6,8.6),(1.33,7.54),(1.52,6.23),(1.04,5.44),(1.04,5.2)]
coastal=[(1,4.27),(1.06,3.62),(1.52,2.35),(1.38,1.1),(1.62,0)]
island=[(1.06,3.62),(1.91,4.6),(2.7,4.91),(3.45,5.3)]
passrd=[(9.45,6.95),(10.35,6.54),(11.06,6.99),(11.54,7.75),(11.35,8.37),(10.93,8.54),(11.14,8.91),(10.52,9.39),(9.46,9.54),(8.28,9.16)]
cut=[(9.45,6.95),(9.3,7.69),(9.52,8.23),(9.46,9.54)]
oak=[(1.52,6.23),(2.43,6.45),(3,7.36),(4.48,8.13),(5.45,8.35),(6.5,8.95),(8.28,9.16)]
west=[(5.45,8.35),work,(5.45,5.7),(5.07,4.6),(5.07,3.13),(4.86,2.69),(4.86,1.85),(4.86,1.29)]
shore=[(2.43,6.45),(2.61,5.82),(3.45,5.3),(3.92,4.6),(3.87,3.9),(3.45,3)]
minor=[[(4.48,7.5),(5.45,7.5)],[(4.48,8.13),(4.48,6.45)],[(7.45,7.5),(6.5,7.5),(5.45,7.5)],[(9.65,2.6),(8.8,2.36),(7.45,2.36)],[(8.1,2.36),(8.1,3)],[(9.8,2.31),(10.43,2.06),(10.96,1.3),(12,1)],[(4.86,1.29),(5.95,1.29),(6.5,1.29),(7.45,1.15)],[(3.87,3.9),(5.07,3.9),(6.15,3.82),(7.45,3.82),(8.8,3.82)],[(7.45,5.35),(6.5,5.35),(5.45,5.7)],[(8.28,9.16),(7.62,8.8),(7.45,7.5)],[(4.86,1.29),(3.91,1.41),(3.56,2.89)]]
# Connecting streets and protected rail boxes
minor += [[(4.08,2.52),(4.25,2.06),(4.86,2.06)],[(4.86,2.69),(5.07,2.96)],[(2.43,6.45),(2.83,7.12),E5,(3.57,8.85),(4.48,8.13)],
 [(1.52,2.35),(2.15,2.02),(3.24,2.02),(4.08,2.52)],
 [(3.45,3),(4.12,3.18),(4.12,3.9)],
 [(7.98,3),(7.98,3.82)],[(7.45,3.62),(7.67,3.72),(7.89,3.82)],
 [(4.08,2.52),(4.33,2.96),(5.07,2.96),(5.07,3.13)],
 [(8.8,6.45),(9.16,6.24),(10.27,6.24),(10.35,6.54)],
 [(4.48,7.98),(5.45,7.98)]]
def at_north(path,n):
 return (float(np.interp(n,*np.array(path).T[::-1])),n)
# Local centreline studies. Shared edges on existing collectors are counted separately.
jun=[[(8.8,3),(8.8,2.36),(8.98,2.09),(9.41,2.06),(9.8,2.31),(9.97,2.69),(9.97,3)],
 [(9.02,3),(9.02,2.77),(9.18,2.61),(9.42,2.605)],
 [(8.8,2.77),(9.02,2.77),(9.44,2.82),(9.65,2.82),(9.97,2.69)],
 [(9.18,2.61),(9.11,2.448),(9.11,2.081)],
 [(9.44,2.82),(9.42,2.605),(9.42,2.535),(9.41,2.06)],
 [(9.42,2.535),(9.61,2.1882)],
 [(9.8,2.31),(9.79,2.55),(9.65,2.72)],
 [(9.79,2.55),(9.97,2.69)],
 [(9.11,2.26),(9.28,2.26),(9.414,2.26)],
 [(8.8,2.36),(8.81,2.15),(8.98,2.09)],
 [(9.02,2.77),(9,2.555),(8.8,2.55)],
 [(9.65,2.82),(9.81,2.8),(9.85,2.89)]]
oaks=[[(4.48,8.13),(4.24,7.95),(3.99,7.81),(3.96,7.45),(4.14,7.19),(4.48,7.19),(5.45,7.19)],
 [(4.48,7.5),(4.25,7.52),(3.96,7.45)],
 [(4.24,7.95),(4.25,7.52),(4.14,7.19)],
 [(3.99,7.81),(4.246,7.69),(4.48,7.69),(4.67,7.75),(5,7.75)],
 [(4.48,8.13),(4.75,8.19),(5.05,8.16),(5.45,8.16)],
 [(4.75,8.19),(4.75,7.98),(4.67,7.75),(4.67,7.5),(4.78,7.19)],
 [(5.05,8.16),(5,7.98),(5,7.5),(4.97,7.19)],
 [(4.48,7.34),(4.727,7.34),(4.985,7.34)],
 [(4.25,7.52),(4.13,7.59),(4.1,7.69)],
 [(4.48,7.01),(4.79,7.01),(4.97,7.19)]]
cart=[[(7.69,2.36),(7.69,2.83),(8.1,2.83)],
 [(7.69,2.55),(8.1,2.55),(8.41,2.6),(8.8,2.55)],
 [(7.69,2.36),(7.87,2.11),(8.27,2.11),(8.58,2.36)],
 [(8.1,2.36),(8.1,2.11)],
 [(8.41,2.36),(8.41,2.6),(8.42,2.81),(8.8,2.77)],
 [(8.58,2.36),(8.6,2.575)],
 [(8.27,2.11),(8.3,1.97),(8.55,2.04),(8.58,2.36)]]
def streets(faint=False,zoom=False):
 for group in [jun,oaks,cart]:
  for k,p in enumerate(group):
   line(p,'#99988b' if faint else ink,(2.7 if k==0 else 1.45) if zoom else .65,6,edge=1 if zoom else 0)
print('local km',*[round(sum(map(length,g)),2) for g in (jun,oaks,cart)])
def surface(faint=False):
 for col,w,paths in [(gold,1.9,[farm,passrd,cut,coastal,beach,island,*minor]),(teal,3,[west,oak,shore,h1,h2]),(red,4,[top,high])]:
  for p in paths:line(p,'#978e7f' if faint else col,1.3 if faint else w,5,edge=1)
nodes=[(6.5,4.13,'S'),(10.25,4.13,'C'),(*T,'T'),(*Y,'Y'),(6.5,8.35,'N'),(6.5,1.85,'B'),(10.25,3,'1'),(10.25,7.15,'2'),(8.28,8.35,'3'),(5.45,8.35,'4'),(*E5,'5'),(3.45,3,'6'),(4.86,1.85,'7'),(7.45,1.85,'8'),(6.5,6.45,'9'),(5.07,4.13,'10'),(6.5,3,'11')]
page('03','One crossing, two freeways',f'{length(ring):.1f} km loop   /   through lanes per direction   /   T–Y shared alignment enlarged on plate 12',[
(ink,'Two through   /   both directions','Black sections carry two each way. Follow the shelf inland of the lagoon. Gate 5 moves onto Coast beyond the fork.'),
(blue,'Three through   /   both directions','Blue follows Wash, south Spine and the busiest ring sections. Northbound lane three leaves at Crown.'),
(red,'S   /   four-level stack','East approach to north ramp feeds the uphill merge. Stay right for Crown. Keep the parallel surface bridge over the wash in view.'),
(gold,'C   /   full cloverleaf','Collect loops on separate distributor roads. Split off Juniper traffic before the loop weave. Carry slow freight east or south.'),
(teal,'T–Y   /   the Narrows','Wash and the southern arc converge. Five lanes step down to three, then open out to Coast and the Oaks arc. Reverse at dusk.')])
base();surface(True);free()
for p in [val,segment(sp,sp[0],(6.5,6.45)),east,segment(south,(6.5,1.85),(4.86,1.85)),segment(north,Y,(5.45,8.35))]:line(p,blue,5,7)
line(shared,teal,9,8,edge=2)
label(2.71,9.68,'Coast gate');label(2.39,5.84,'NARROWS',teal)
for u,v,s in nodes:
 c=red if s=='S' else gold if s=='C' else ink if s.isalpha() else teal
 dot(u,v,c,'o',275);a.text(u,v,s,ha='center',va='center',fontsize=10,color='white',zorder=16,weight='bold')
 if s in ['N','B','S']:
  line([(u-.36,v),(u,v+.36),(u+.36,v),(u,v-.36),(u-.36,v)],c,1.6,9,':')
 if s=='C':
  for j in [-1,1]:
   for k in [-1,1]:a.add_patch(P.Circle((u+.16*j,v+.16*k),.16,ec=c,fc='none',lw=2,zorder=10))
for u,v,s in [(6.78,9.63,'North gate'),(6.16,.33,'South gate'),(11.42,4.48,'East gate'),(8.32,3.88,'WASH'),(6.06,5.63,'3 → 2'),(7.01,7.99,'SPINE'),(8.7,7.84,'PERIMETER'),(8.28,9.15,'Bowl'),(4.85,1.18,'Airport'),(9.43,6.92,'Offices')]:label(u,v,s)
pin(*home,'H');pin(*work,'W')
save('03-freeways')
page('04','The streets that make the shortcuts work','Surface network   /   grey motorways cross above or below   /   feeder streets shown selectively',[
(red,'Six lanes   /   Crown + High','Priority boulevards with protected major turns. High clears freight, motorway and river on one elevated crossing.'),
(teal,'Four lanes   /   collectors and trunk','West crosses at Foundry and feeds the airport. Shore is the low estuary bypass. Narrow to two total at Marina and Oaks.'),
(gold,'Two lanes   /   local and country','Milk Road takes the dairy bridge. Saddle bore or longer radio pass to the Bowl. Preserve opposing sight distance at passing bays.'),
(blue,'Water gaps   /   three decisions','Salt Hook reaches Marina via Kite or Shore. Lighthouse Lane ends at a public overlook. No road through the inlet.'),
(ink,'Circles   /   yield at entry','Small single-lane at Oaks. Two circulating lanes with signed exits at Layover. Stop exit at Cartwheel, protected crossroad north.')])
base();free('#939797',2);surface();streets()
for u,v,s in [(7.93,4.99,'High'),(8.99,5.69,'Milk'),(4.77,5.15,'West'),(3.46,4.91,'Shore'),(10.96,8.1,'Radio pass'),(9.04,8.02,'Saddle'),(1.86,4.95,'Kite'),(2,3.29,'Hook'),(5.66,6.79,'Crown'),(8.1,2.78,'Stop exit'),(4.87,.97,'Terminal'),(1.38,5.51,'Light'),(5.84,3.58,'Yard')]:label(u,v,s)
for u,v in [(4.48,8.13),(4.08,2.52)]:dot(u,v,ink,'o',138);dot(u,v,paper,'o',26)
pin(*home,'Home',teal,.12,-.36);pin(*work,'Work',red,0,-.28)
save('04-streets')

freight=[(2.85,0),(2.85,2.63),(3.22,3.31),(3.86,3.55),(12,3.55)]
metro=[(4.66,1.31),(4.66,3.42),(4.42,4.51),(4.48,5.94),(5.19,6.45),(5.94,6.45),(6.8,5.95),(7.07,5.14),(7.22,4.4),(7.7,4.13),(9.44,4.13),(9.76,4.51),(9.69,5.63),(9.45,6.95)]
median=segment(val,(7.7,4.2),(9.44,4.03))
metro=metro[:9]+median.tolist()+metro[11:]
branch=[(5.19,6.45),(5.18,7.67),(5.45,8.35),(6.81,8.97),(8.28,9.16)]
gates=dict(F1=(2.85,2.02),F2=(4.12,3.55),F3=(5.07,3.55),F4=(7.98,3.55),F5=(8.8,3.55),L1=(4.66,2.96),L2=at_north(branch,7.5),L3=at_north(branch,7.98),L4=at_north(metro[-2:],6.24))
page('05','The train behind the train','Double track   /   dots are platforms   /   crosses show five freight and four metro gates   /   keys on plate 14',[
(red,'Iron Line   /   through freight','South portal to east portal via Foundry. Five double-track gates link beach, hotels, yards and farms. High and the ring stay clear.'),
(blue,'Blue   /   Airport to Summit','From the terminal via the arena and Crown to Wash median and Summit. Two separated tracks down the middle of the freeway.'),
(teal,'Green   /   Airport to Bowl','Shares the airport trunk. Grade-separated split beyond Crown. Surface stops at Oaks and Bowl. Protect the local crossings.'),
(purple,'Dashed   /   concealed track','Crown subway, airport underpass and east portal. Pocket tracks behind portals allow a real departure under block protection.'),
(ink,'M   /   Walk above traffic','Median island platform with lift and stairs at Milk bridge. Separate the platform from the adjacent vehicle lanes and bridge piers.')])
base();surface(True);free('#b6b3aa',3);streets(True)
for p,c in [(freight,red),(metro,blue),(branch,teal)]:
 line(p,c,5,8,edge=2);line(p,paper,1,9)
for p in [[(4.45,5.45)]+metro[3:8],[metro[0],(4.66,2.24)],metro[-3:-1],[branch[0],(5.18,7.31)]]:
 line(p,purple,3,10,'--')
line([(5.24,3.55),(5.46,3.38),(6.1,3.38),(6.28,3.55)],red,2,8)
for u,v,s,dx,dy in [(4.66,1.31,'Airport',0,-.29),(4.66,2.61,'Hotels',-.62,0),(4.48,5.94,'Arena',-.54,0),(5.19,6.45,'Crown',0,.28),(5.94,6.45,'East',.21,-.29),(8.8,4.13,'M',0,.29),(9.45,6.95,'Summit',0,.28),(5.45,8.35,'Oaks',0,.3),(8.28,9.16,'Bowl',0,.3)]:pin(u,v,s,ink,dx,dy)
for k,(u,v) in gates.items():dot(u,v,red if k[0]=='F' else purple,'X',124)
label(5.83,3.06,'Sidings',red);label(7.45,3.81,'Over',ink);label(10.93,3.19,'East freight',red);label(2.73,.36,'South freight',red)
save('05-rail')
def distance_to(path,pt):
 start=np.asarray(path[:-1]); vectors=np.diff(path,axis=0)
 ratio=np.clip(((pt-start)*vectors).sum(axis=1)/(vectors*vectors).sum(axis=1),0,1)
 return np.linalg.norm(start+ratio[:,None]*vectors-pt,axis=1).min()
for key,pt in gates.items():
 assert min(distance_to(road,pt) for road in [farm,west,*minor])<.0001,key
 assert min(distance_to(rail,pt) for rail in [freight,metro,branch])<.0001,key
print('nine rail-road plan intersections verified')
assert abs(length(shared)-2.84)<.01 and abs(length(ring)-24.64)<.01
for leg,beg,end in [(north,Y,(10.25,7.15)),(east,(10.25,7.15),(10.25,3)),(south,(10.25,3),T),(shared,T,Y)]:
 assert np.allclose(leg[0],beg) and np.allclose(leg[-1],end)
for u,v,k in nodes:
 assert min(distance_to(path,(u,v)) for path in (ring,val,sp,coastway)) < .001,k
print('ring seams, shared distance and access nodes verified')
art=[home,(9.65,3),(7.45,3),(7.45,6.45),work]
rural=[home,(9.65,3)]+farm+[(7.45,6.45),work]
fast=h1+segment(east,(10.25,4.13),(10.25,3))[::-1].tolist()+segment(val,(6.5,4.13),(10.25,4.13))[::-1].tolist()+segment(sp,(6.5,4.13),(6.5,6.45)).tolist()+[work]
page('06','When the wash fills','Connected terrain screen at 25 m   /   river stages in metres above sea datum   /   separate coastal surge excluded',[
(blue,'+5   /   lower bank','Backwater reaches the marina outfall and Shore dip. The estuary trail closes first. A sealed rail bore stays isolated.'),
(purple,'+9   /   central bowl','Lateral flow reaches the Wash sag at the stack and Foundry underpass. West deck stays high, its south approach does not.'),
(red,'+13   /   tributary backs up','Milk approach and low sidings cut off. East Perimeter remains on a viaduct. Keep the downtown garage thresholds above the bluff.'),
(teal,'Lifeline   /   H → W','Juniper, High, Crown, work aisle. Lowest design surface 21 m. Keep both carriageways, turns and return connections above the test level.'),
(ink,'Test, not prediction','Coloured bands reserve connected low land. Survey sill and portal heights per link before enabling any weather. No global height kill.')])
base();surface(True);free('#807d7c',2)
for c,t in [(red,13),(purple,9),(blue,5)]:
 mask=(h<=t)&(x>=3)&(y>=3.2)&(y<=6.65)
 wet=binary_propagation((abs(r)<.05)&mask,mask=mask)
 a.contourf(x,y,wet.astype(float),levels=[.5,1.1],colors=[c],alpha=.72,zorder=7)
 print('connected 25 m cells',t,wet.sum())
line(art,teal,5,11,edge=3)
for u,v,s,c in [(3.92,4.31,'4 Shore',blue),(5.07,3.86,'8 West',purple),(6.5,4.13,'7 Wash',purple),(8.8,4.85,'11 Milk',red),(10.15,4.62,'19 Ring',teal),(7.45,4.23,'21 High',teal)]:pin(u,v,s,c)
pin(*work,'Work');pin(*home,'Home')
save('06-water')
page('07','Three bets before breakfast','Opening commute   /   numbers are conflict sites   /   circles show morning trip origins and job sinks',[
(blue,'A   /   Freeway','Go east for speed. 1 clover weave, 2 trucks entering the climb, 3 lane drop. Stay west to West if the climb queue is visible.'),
(teal,'B   /   Arterial','4 carts turning left, then High sails past the trains. 5 hospital traffic joins at Crown. Two protected lefts can erase the advantage.'),
(gold,'C   /   Backroads','6 long opposing trains, 7 cows at the dairy, 8 school crossing. Turn west before the gate or take the ridge if the farm backs up.'),
(red,'All three   /   final approach','9 pedestrian wave, garage queue and a reversing driver. Use the next block to reach a second work entrance.'),
(ink,'Other shifts   /   grey arrows','Airport and Wash traffic compete for the Narrows to Oaks. Summit draws apartments north. Cargo heads east.')])
base();surface(True);free('#9d9991',2);line(shared,teal,6,8,edge=2);label(2.39,5.85,'Narrows',teal)
for p,c in [(fast,blue),(art,teal),(rural,gold)]:
 line(p,c,4,8,edge=2)
for p,c in [([(7.45,6.45),work],teal),([home,(9.65,3),(8.8,3)],teal)]:
 line(p,c,2.4,10,'--')
for u,v,i,j in [(7.34,3.31,3.06,8.42),(9.68,2.27,9.47,6.9),(4.44,8,4.83,1.36),(5.8,3.24,11.8,3.24),(2,4.65,5.45,6.45),(9.65,2.6,5.45,6.45)]:
 dot(u,v,ink,'o',180);dot(i,j,red,'o',210)
 a.annotate('',(i,j),(u,v),arrowprops=dict(arrowstyle='-|>',lw=2,color='#575457',alpha=.65,connectionstyle='arc3,rad=.16',mutation_scale=22),zorder=7)
for k,(u,v) in enumerate([(10.25,4.13),(6.66,4.93),(6.5,6.14),(8.1,3),(7.45,6.45),(8.8,3.55),(8.75,5.46),(8.8,6.45),(5.75,6.45)]):label(u,v,str(k+1),ink,14)
pin(*home,'H',ink,.42,-.22);pin(*work,'W',red,-.32,.15)
for s,p in [('A',fast),('B',art),('C',rural)]:print(s,length(p))
save('07-demand')

page('08','Crown   /   keep the block moving','Local detail   /   distances in km   /   arrows show legal direction   /   two-way streets have no arrows',[
(red,'Crown Avenue   /   6 through','Signals at Gate, Finch and East. No midblock curb parking. Second chance at Finch via Market if you miss the work turn.'),
(teal,'Single file   /   1 lane','Alternate north and south. Finch southbound passes the work driveway. Diagonal stalls back across one lane on Market.'),
(blue,'Collectors   /   2 one-way','Gate north and East south carry most garage traffic. Yellow bars show queue courts inside the five garage parcels.'),
(purple,'Foot access   /   before ignition','Stairs and lifts to the square. Arena pickup loop on the south block, away from garage doors. Service alleys interrupt the street wall.'),
(ink,'Work   /   finish in a bay','Access from Finch and Market. Retain the surface finish beside the fin tower even when the nearby office deck fills.')],(4.2,6.2,5.6,7.3),.2)
for u in np.arange(4.2,6.2,.2):
 for v,w in [(5.6,.2),(5.8,.2),(6,.2),(6.2,.25),(6.45,.25),(6.7,.2),(6.9,.2),(7.1,.2)]:
  a.add_patch(P.Rectangle((u+.018,v+.018),.164,w-.036,fc='#cfc8b9',ec='#968772',lw=.65))
for v,s in [(5.8,'Dock'),(6,'Field'),(6.2,'Market'),(6.45,'Crown'),(6.7,'Court'),(6.9,'Pine'),(7.1,'North')]:
 line([(4.2,v),(6.2,v)],red if v==6.45 else ink,5 if v==6.45 else 2);label(4.29,v,s,n=9)
for i,u in enumerate(np.arange(4.4,6.1,.2)):
 c=blue if i in (0,7) else teal
 line([(u,6.2 if i==1 else 5.6),(u,7.3)],c,4 if c==blue else 2)
 for v in ([] if i==1 else [5.73,6.13])+[6.6,7.02,7.23]:label(u,v,'↑' if i%2==0 else '↓',c,14)
 label(u,7.14,['Gate','Elm','Bee','Ash','Bay','Finch','Oak','East','Pike'][i],c,9)
for i,(u,v) in enumerate([(4.5,6.31),(4.9,6.8),(5.3,6.32),(5.7,6.8),(5.9,5.9)]):
 a.add_patch(P.Rectangle((u-.075,v-.07),.15,.14,fc='#f0d59d',zorder=6))
 line([(u-.1,v-.045),(u+.07,v-.045)],gold,4,8);label(u,v+.016,'G'+str(i+1),ink)
poly([(4.42,5.82),(4.78,5.82),(4.78,6.18),(4.42,6.18)],'#dac0dc',10)
line([(4.6,5.6),(4.6,5.8)],teal,2);label(4.6,5.72,"↓",teal,14)
label(4.6,6.04,'ARENA',purple);line([(4.5,5.8),(4.5,5.88),(4.7,5.88),(4.7,5.8)],purple,3,12)
line([(5.4,6.36),(5.49,6.36),(5.49,6.2)],teal,4,12);label(5.49,6.31,'LOT',teal)
for u,v,s in [(5.5,6.55,'Fin'),(5.12,6.54,'Square'),(4.9,6.11,'Stalls'),(5.7,6.1,'Hotel')]:label(u,v,s)
for u,v in [(4.48,5.94),(5.19,6.45),(5.94,6.45)]:dot(u,v,purple,'D',90)
save('08-crown')
def profiles():
 f,axes=plt.subplots(3,2,figsize=(16,11),facecolor=paper)
 f.subplots_adjust(top=.84,left=.07,right=.96,bottom=.09,hspace=.58,wspace=.21)
 f.text(.069,.93,'BREAKWATER      /      09     •     VERTICAL DESIGN',color=teal,weight='bold',fontsize=14)
 f.text(.067,.88,'Where the pavement leaves the ground',weight='bold',fontsize=27)
 for ax,(title,road,ground,marks) in zip(axes.flat,[
 ('Spine north   /   +72 m in 1.2 km',[(0,16),(.5,16),(.7,18),(1.9,90),(2.32,90)],[(0,6),(.5,2),(.7,13),(1.45,46),(2,75),(2.32,79)],[(.5,16,'river'),(.7,18,'merge'),(1.9,90,'crest')]),
 ('High north   /   freight to north terrace',[(0,27),(.55,24),(1.13,21),(1.74,23),(2.2,28),(3.45,70)],[(0,27),(.55,13),(1.13,9),(1.74,3),(2.2,18),(3.45,66)],[(.55,24,'rail 13'),(1.13,21,'Wash 9'),(1.74,23,'river')]),
 ('Saddle north   /   1.20 km bore',[(0,39),(.56,59),(1.76,71),(2.64,51)],[(0,39),(.56,69),(1.12,124),(1.76,81),(2.64,51)],[(.56,59,'in'),(1.1,64.4,'Ring above'),(1.76,71,'out')]),
 ('Wash east   /   from T, valley floor',[(0,19),(1.81,8),(3.25,7),(4.20,9),(5.57,11),(7.03,12),(8.82,17)],[(0,3),(1.81,8),(3.25,7),(4.20,9),(5.57,11),(7.03,12),(8.82,17)],[(1.81,8,'West 19'),(3.25,7,'stack'),(5.57,11,'Milk 26'),(7.03,12,'C')]),
 ('West north   /   vulnerable approach',[(0,13),(.31,8),(.58,19),(1.12,21),(1.7,33),(2.68,68)],[(0,13),(.31,8),(.58,8),(1.12,2),(1.7,28),(2.68,68)],[(0,13,'gate'),(.31,8,'dip'),(.58,19,'Wash'),(1.12,21,'river')]),
 ('Radio pass   /   long way to the Bowl',[(0,39),(1,64),(2.6,144),(3.1,144),(4.6,69),(5.7,51)],[(0,39),(1,66),(2.6,152),(3.1,148),(4.6,66),(5.7,51)],[(1,64,'lay-by'),(2.6,144,'summit'),(4.6,69,'switchback')])]):
  ax.set_facecolor(paper);ax.fill_between(*np.array(ground).T,color='#c6d3bb');ax.plot(*np.array(road).T,lw=3,color=ink)
  for u,v,s in marks:
   ax.scatter(u,v,color=red,zorder=5);ax.annotate(s,(u,v),xytext=(0,12),textcoords='offset points',ha='center',weight='bold',fontsize=9)
  ax.set_title(title,loc='left',color=teal,weight='bold',fontsize=14)
  ax.set_ylim(0,max(max(t[1] for t in ground+road)*1.33,29));ax.grid(alpha=.18);ax.set_ylabel('m MSL');ax.set_xlabel('km along route')
 f.text(.07,.022,'GREEN   terrain envelope      /      NAVY   road surface      /      RED   controls      •      vertical scales vary      •      tangents before curve fitting',fontsize=11)
 f.savefig('09-profiles.png',dpi=155);plt.close(f)
profiles()

if Path('survey.json').exists():
 d=json.load(open('survey.json'))
 page('00','The regression baseline   /   Sprint 3.5','World 197   /   actual bake and GPS searches   /   3,000 target, traffic seed 197, tick 600   /   coordinates retired',[
 (blue,'Freeway   /   blue','The fastest estimate avoids every bound rail and walking site. The last block and lot still matter.'),
 (teal,'Arterial   /   green','At this snapshot, two train crossings and a deer site. The freight crossing can disappear under different traffic.'),
 (gold,'Backroads   /   orange','Three rail sites and three walks. WestFarm sits on the spur to Ridge Overlook. None of the sampled preferences reach its herd.'),
 (red,'×   /   rail     •   triangle   /   herd','Small purple dots show walking sites. Hollow circles identify interior street ends, including Home. External legs continue off sheet.'),
 (ink,'Demand nodes','Houses in teal squares, jobs in red, shops in gold and freight in navy. Overlapping uses share nodes. Shading indicates natural relief.')],(-3,3,-3,3))
 a.imshow(d['terrain'],extent=(-3,3,-3,3),origin='lower',cmap='YlGn',alpha=.38)
 for r in d['roads']:line(np.array(r['pts'])/1000,'#777d7b',1.6 if r['Freeway'] else .8)
 for r,c in zip(d['paths'][12:15],[teal,blue,gold]):line(np.array(r['pts'])/1000,c,2.5,9)
 for k,c in zip(['origins','jobs','freight','shops'],[teal,red,ink,gold]):
  for u,v,_ in d[k]:dot(u/1000,v/1000,c,'s',46)
 for s in d['sites']:
  u,v,_=np.array(s['pos'])/1000
  if s['kind']=='Deer':continue
  dot(u,v,*({'Pedestrian':(purple,'o',24),'Herd':(red,'^',120)}.get(s['kind'],(red,'X',95))))
 for s in d['ends']:
  u,v,_=np.array(s['pos'])/1000
  a.scatter(u,v,s=160,edgecolors=ink,facecolors='none',zorder=15,lw=1.7)
 for u,v,s in [(-2.43,-1.74,'Home'),(1.85,1.32,'Work'),(-2.1,.13,'WestFarm'),(-1.77,1.89,'Ridge Overlook'),(2.19,2.4,'North Fields'),(2.51,-2.4,'Pasture'),(.17,-1.97,'Freight'),(1.9,-.63,'Logistics')]:label(u,v,s)
 save('00-baseline')
 with open('routes.csv','w',newline='') as file:
  w=csv.writer(file)
  w.writerow('target seed active preference eta_s metres max_abs_100m_grade_pct herd deer pedestrian freight metro service_lanes lane_ids'.split())
  for r in d['paths']:
   pts=np.array(r['pts']);dist=np.r_[0,np.cumsum(np.linalg.norm(np.diff(pts[:,:2],axis=0),axis=1))]
   heights=np.interp(np.arange(0,dist[-1],5),dist,pts[:,2])
   w.writerow([r['density'],r['seed'],r['Active'],r['pref'],round(r['eta'],1),round(dist[-1]),round(max(abs(heights[20:]-heights[:-20])),1),*[r['hits'].count(k) for k in ['Herd','Deer','Pedestrian','Freight','Metro']],len(r['service']),' '.join(map(str,r['ids']))])

def details(title,num,sub):
 global f,a,ax
 f,axs=plt.subplots(2,2,figsize=(16,11),facecolor=paper)
 f.subplots_adjust(top=.81,left=.05,right=.95,bottom=.075,hspace=.3,wspace=.12)
 f.text(.05,.93,'BREAKWATER      /      '+num+'     •     '+sub,color=teal,weight='bold',fontsize=14)
 f.text(.05,.86,title,weight='bold',fontsize=27)
 ax=iter(axs.flat)
def panel(s):
 global a
 a=next(ax);a.set_facecolor('#eeeade');a.set_xlim(0,16);a.set_ylim(0,8);a.set_xticks([]);a.set_yticks([]);a.set_title(s,loc='left',color=ink,weight='bold',fontsize=15)
def block(u,v,w,d,s,c=teal):
 a.add_patch(P.Rectangle((u,v),w,d,fc=c,alpha=.21,zorder=2));label(u+w/2,v+d/2,s,c,10)
def flow(p,c=ink,w=3):
 line(p,c,w,6,edge=2)
 for (u,v),(i,j) in zip(p,p[1:]):
  if np.hypot(i-u,j-v)>1.3:
   a.annotate('',(.42*u+.58*i,.42*v+.58*j),(.58*u+.42*i,.58*v+.42*j),arrowprops=dict(arrowstyle='-|>',lw=2,color=c,mutation_scale=20),zorder=7)
def finish(s,n):
 f.text(.05,.029,s,fontsize=11);f.savefig(n+'.png',dpi=155);plt.close(f)
details('Four places to lose a minute','10','ACCESS PLANS     /     LOCAL SCHEMATICS')
panel('Airfield   /   two curbs and a cargo bypass')
block(.6,.28,14.8,.81,'2.25 km runway   •   clear ends',ink)
block(2,1.29,10,.48,'Taxiway and apron',ink)
block(4,1.97,7,.88,'Terminal   /   metro',purple)
block(12.4,1.57,3,1.5,'Cargo',gold);block(1,5,3.9,1.2,'Long stay');block(10,5,3.4,1.2,'Short stay')
line([(0,6.84),(16,6.84)],ink,5)
for u,v in [(2,5.6),(11,5.6),(14,2.5)]:line([(u,6.84),(u,v)],ink,2)
flow([(7,8),(7,4.78),(3.6,4.78),(3.6,3.22),(11.5,3.22),(11.5,4.78),(8.4,4.78),(8.4,8)],teal)
flow([(5.15,4.78),(5.15,4.01),(10.28,4.01),(10.28,4.78)],blue)
label(3,7.44,'Hotel road');label(7.75,7.46,'7');label(13.8,7.43,'High / 11')
panel('Bowl   /   no postgame surge in this phase')
block(5.7,2.56,4.6,3.15,'65k bowl',purple)
for u in [1,11.3]:
 for v in [1.75,4.36]:block(u,v,3.8,1.82,'300 bays');line([(u+2,v+.91),(u+2,4),(5 if u==1 else 11,4)],teal)
flow([(5,1.3),(5,6.45),(11,6.45),(11,1.3),(5,1.3)],ink)
line([(0,6.45),(5,6.45)],teal);line([(11,6.45),(16,6.45)],teal);line([(8,1.3),(8,0)],teal)
label(2,7.11,'Oaks');label(13.7,7.11,'Saddle');label(8.91,.49,'3 / High');label(8,6.98,'Green platform',purple)
panel('Cartwheel   /   the left that looked possible')
line([(0,5.86),(16,5.86)],red,4);line([(0,6.67),(16,6.67)],red,4)
line([(7.8,1.87),(7.8,3.55)],teal,2);flow([(7.8,3.1),(7.8,6.67),(2,6.67)],red);flow([(7.8,5.86),(15,5.86)],red)
line([(1.45,0),(1.45,8)],ink,3)
block(3,.48,3.5,3.36,'Big box',gold);block(9.2,1.4,6,2.71,'480 bays',teal)
for v in [1.87,3.55]:line([(7.8,v),(14.6,v)],teal,2)
flow([(14.6,3.55),(14.6,.77),(1.45,.77)],teal,2)
label(8.81,5.09,'STOP',red);label(2.6,7.42,'Signal');label(12,7.38,'Juniper Parkway');label(3, .36,'Relief')
panel('Juniper   /   collecting the morning pulse')
for u in [2,6,10]:
 block(u,4.43,3.3,1.82,'Flats',teal);block(u,2.2,3.3,1.34,'160 bays',gold)
 line([(u+1.6,3.16),(u+1.6,3.95)],ink)
line([(3.6,3.95),(11.6,3.95)],ink);line([(0,1.24),(16,1.24)],red,4)
line([(0,7.26),(16,7.26)],teal,3)
line([(3.6,3.95),(1.13,3.95),(1.13,7.26)],ink)
line([(11.6,3.95),(14.56,3.95),(14.56,1.24)],ink)
label(7.8,7.22,'School collector   /   second exit');label(7.8,.59,'Parkway   →   ramp 1');label(14.95,2,'STOP',red)
finish('North varies by panel. Arrows show selected movements. Counts reserve real bays. Drive aisles, crossing distances and queue lengths require swept-path review.','10-access')
details('How the lanes connect','11','INTERCHANGE STUDIES     /     SELECTED MOVEMENTS')
panel('S   /   exploded stack levels')
for v,u,j,s in [(1,1,15,'Wash    7 m'),(2.8,3,13,'Spine    16 m'),(4.6,4,12,'Eastbound → north    25 m'),(6.4,5,11,'Westbound → south    34 m')]:
 line([(u,v),(j,v)],ink,7);label(8,v+.52,s,ink)
 for q in [u+.4,j-.4]:line([(q,v),(q,.28)],'#958a7b',5,3)
panel('C   /   cloverleaf with distributors')
for u in [7.4,8.6]:line([(u,0),(u,8)],ink,4)
for v in [3.48,4.52]:line([(0,v),(16,v)],blue,4,6,edge=2)
for u in [6.75,9.25]:line([(u,0),(u,8)],teal,2)
for v in [2.96,5.04]:line([(0,v),(16,v)],teal,2,7,edge=1)
for i in [-1,1]:
 for j in [-1,1]:
  t=np.linspace(0,1.5*np.pi,60);line(np.c_[8+i*(2.35-1.1*np.cos(t)),4+j*(2.14+1.1*np.sin(t))],gold,3,8)
  line([(8+i*6,4+j*1.04),(8+i*4.55,4+j*1.67),(8+i*1.25,4+j*3.91)],gold,1.5,8)
label(2,6.9,'2-lane CD',teal);label(13.85,1.04,'1-lane loops',gold)
panel('9   /   northbound exit becomes a travel lane')
for v in [4.3,5.15]:flow([(16,v),(0,v)],ink)
flow([(13,.2),(13,2.26),(11.8,3.45),(0,3.45)],teal)
line([(14,.2),(14,8)],blue,4,4)
label(6.9,6.23,'Two westbound through lanes');label(5.76,2.62,'New curb lane   /   no yield',teal);label(2,1.48,'East St signal');label(11,.8,'From Spine',blue)
panel('S to 9   /   uphill merge and lane drop')
for v in [5.84,4.8]:flow([(0,v),(16,v)],ink)
flow([(0,3.76),(12.63,3.76),(15.6,1.4)],blue)
flow([(0,1.12),(3.2,2.68),(5.28,2.68),(7.15,3.76)],gold)
label(3.17,.65,'Truck merge',gold);label(9.63,6.71,'Two lanes continue north');label(10.36,3.02,'EXIT ONLY',blue);label(14.05,.77,'Crown',blue)
finish('Movement diagrams only. Parallel lines on the clover show carriageways. Stack levels apply at the core, with separate ramps descending before the river.','11-ramps')


# West bank plan and directional lane accounting
f=plt.figure(figsize=(16,10),facecolor=paper)
f.text(.05,.94,'BREAKWATER     /     12     •     THE NARROWS                                           SPRINT 3.75    /    REVIEW 02',color=teal,weight='bold',fontsize=13)
f.text(.05,.87,'Two freeways share one shelf',fontsize=30,weight='bold')
a=f.add_axes([.055,.105,.345,.69]);a.set_aspect('equal');a.axis([1.8,6.2,3.45,9.1]);base();surface(True);free(ink,3)
line(shared,red,8,9,edge=2);line(val,blue,5,8);line(coastway,blue,4,8)
line(south,teal,4,8);line(north,teal,4,8)
line([(3.38,3.66),(3.5,3.98),(3.82,4.1),(4.19,4.13)],gold,3,10,edge=2)
for u,v,s,c,dx,dy in [(*E5,'5  Marina',ink,-.5,.22),(*T,'T',red,-.32,0),(*Y,'Y',red,-.32,0),(5.07,4.13,'10  West',ink,0,-.34),(5.45,8.35,'4  Oaks',ink,0,.26)]:pin(u,v,s,c,dx,dy)
for u,v,s,c in [(2.54,7.97,'Coast  2',blue),(4.66,8.03,'Ring  3',teal),(5.53,4.55,'Wash  3',blue),(2.74,3.76,'Ring  2',teal),(2.55,5.45,'Lagoon',ink),(4.94,6.82,'Crown Mesa',ink),(3.97,6.18,'2.84 km',red)]:label(u,v,s,c,11)
a.set_xlabel('East km   /   N ↑');a.set_ylabel('North km');a.grid(alpha=.15)
for k in range(2):
 a=f.add_axes([.434,.54-.326*k,.523,.207],facecolor='#efece1')
 a.set_title(['Northbound     /     T → Y','Southbound     /     Y → T'][k],loc='left',weight='bold',fontsize=15,pad=15)
 a.set_xlim(-.47,3.31);a.set_ylim(-.25,6.25);a.set_yticks([]);a.set_xticks([0,.60,1.18,1.96,2.43,2.84]);a.tick_params(length=0,pad=6)
 a.axvspan(1.18,1.96,color='#e7ccc1')
 for i in [0,.6,1.18,1.96,2.43,2.84]:a.axvline(i,c=ink,alpha=.18)
 l=3 if k else 2
 for j in range(5):
  v=5-j
  ci=(teal if j<2 else blue) if not k else (teal if j<3 else blue)
  co=(blue if j<2 else teal) if not k else (blue if j<3 else teal)
  line([(-.19,v+(.35 if j<l else -.35)),(0,v)],ci,3.5)
  line([(2.84,v),(3.03,v+(.35 if j<l else -.35))],co,3.5)
  if j==0:
   line([(0,v),(.34,v),(.6,4)],gold,3)
   line([(2.43,4),(2.65,5),(2.84,5)],blue,3)
  elif j==4:
   line([(0,v),(.92,v),(1.18,2)],gold,3)
   line([(1.96,2),(2.2,1),(2.84,1)],teal,3)
  else:
   line([(0,v),(2.84,v)],ink,3)
   a.annotate('',(1.68,v),(1.42,v),arrowprops=dict(color=ink,arrowstyle='-|>',mutation_scale=20,lw=2))
 for u,v,t,c in [(-.32,4.85,'Ring',teal),(-.32,1.48,'Coast' if k else 'Wash',blue),(3.17,4.85,'Wash' if k else 'Coast',blue),(3.17,1.48,'Ring',teal)]:label(u,v,t,c)
 for u,t in [(.18,'5'),(.87,'4'),(1.57,'3'),(2.2,'4'),(2.69,'5')]:label(u,5.61,t,red,12)
f.text(.43,.125,'Distance from each join in km     /     gold tapers end     /     centre lanes continue',fontsize=11,weight='bold')
f.text(.43,.069,'Gold link on map: south ↔ east bypass. No local ramps in the shared section.\nEarly guide signs give drivers time to cross the seam between incoming flows.',fontsize=12)
f.savefig('12-narrows.png',dpi=155);plt.close(f)
# Neighborhood networks
f=plt.figure(figsize=(16,10),facecolor=paper)
f.text(.05,.93,'BREAKWATER    /    13     •     RESIDENTIAL STREET PLANS                                         NORTH ↑    /    KM',fontsize=13,weight='bold',color=teal)
f.text(.05,.863,'A choice of streets before the first light',fontsize=27,weight='bold')
def local(bounds,pos,title,labels):
 global a
 a=f.add_axes(pos,facecolor='#eeeade');a.set_aspect('equal');a.axis(bounds);a.tick_params(labelsize=9,length=0,pad=6)
 a.set_title(title,loc='left',fontsize=14,weight='bold',pad=12)
 surface();streets(zoom=True);free('#939c9b',3)
 line(branch,purple,2,7,'--')
 for i in ['L2','L3']:dot(*gates[i],red,'X',105)
 for xx,yy,t in labels:label(xx,yy,t,n=9)
 a.grid(alpha=.1)
local([8.69,10.16,1.94,3.1],[.044,.382,.408,.41],'Juniper    /    8.2 km of local streets',[(9.65,2.6,'H'),(9.24,2.72,'School'),(9.32,2.925,'Parkway'),(9.81,2.69,'Fire'),(9.24,2.17,'Flats'),(9.51,2.35,'Park'),(8.86,2.91,'Milk')])
local([3.87,5.57,6.93,8.51],[.485,.277,.467,.515],'Oaks    /    9.2 km of local streets',[(4.56,8.19,'Circle'),(4.07,7.65,'Park'),(4.85,7.86,'School'),(5.37,7.76,'West'),(4.3,7.3,'Homes'),(4.64,7.1,'Courts'),(5.22,7.34,'Green'),(5.31,8.29,'4')])
local([7.36,8.88,1.89,3.08],[.048,.051,.209,.24],'Cartwheel    /    5.1 km',[(7.9,2.7,'Store'),(8.1,2.99,'STOP'),(8.32,2.27,'Shops'),(8.47,2.11,'Storage')])
f.text(.272,.223,'Street key',color=teal,weight='bold',fontsize=14)
f.text(.272,.158,'Navy   residential and service roads     /     teal   collectors     /     red   arterial\nGold   local links     /     grey   freeway     /     purple   rail     /     ×   protected gate',fontsize=12)
f.text(.272,.067,'Distances cover the new local lines only. Short courts serve real addresses.\nKeep through buses and freight on the wider links. Rail and freeway crossings\nare separated except at the marked gates.',fontsize=11)
f.savefig('13-neighborhoods.png',dpi=155);plt.close(f)
# Rail conflict locations
f=plt.figure(figsize=(16,10),facecolor=paper)
f.text(.05,.935,'BREAKWATER     /     14     •     RAIL CONFLICTS                                         NORTH ↑    /    KM',fontsize=13,weight='bold',color=teal)
f.text(.05,.865,'Nine crossings with a way around',fontsize=28,weight='bold')
def gatepanel(bounds,rect,title,keys):
 global a
 a=f.add_axes(rect,facecolor='#ece9db');a.axis(bounds);a.set_aspect('equal');a.set_title(title,loc='left',fontsize=13,weight='bold',pad=13)
 a.tick_params(length=0,labelsize=9);surface();streets();free('#969895',2)
 for path,c in [(freight,red),(branch,purple),(metro,purple)]:line(path,c,3.5,9,edge=1)
 for k in keys.split():
  u,v=gates[k];dot(u,v,red if k[0]=='F' else purple,'X',120)
  label(u+.14,v+.13,k,n=10)
 a.grid(alpha=.15)
gatepanel([1.25,9.65,1.55,4.39],[.055,.435,.89,.372],'Iron Line     /     west to east     •     red freight, violet metro, grey freeway','F1 F2 F3 F4 F5 L1')
for u,v,t in [(2.06,2.29,'Strand'),(4.17,2.23,'Hotels'),(5.77,3.24,'Yard'),(7.18,3.76,'High ↑'),(8.39,2.77,'Retail'),(9.19,3.84,'Milk')]:label(u,v,t)
gatepanel([4.37,5.68,7.08,8.38],[.047,.076,.223,.271],'Green   /   Oaks','L2 L3')
gatepanel([8.65,10.4,5.65,7.14],[.297,.076,.235,.271],'Blue   /   Summit','L4')
f.text(.56,.33,'F1–5   /   Freight',weight='bold',fontsize=14,color=red)
f.text(.56,.269,'Beach Road, Dock Lane, West, Produce and Milk.\nChoose High or the Perimeter before committing.',fontsize=12)
f.text(.56,.192,'L1–4   /   Metro',weight='bold',fontsize=14,color=purple)
f.text(.56,.098,'Hotel staff, two school and station approaches, and\nthe Summit office route. Give the two Oaks gates\nindependent release logic and a separated bypass.',fontsize=12)
f.savefig('14-crossings.png',dpi=155);plt.close(f)
