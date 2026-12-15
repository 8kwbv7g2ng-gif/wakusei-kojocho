import numpy as np, wave, sys
from scipy.signal import butter, sosfilt
SR=22050
rs=np.random.RandomState(272)
def T(d): return np.arange(int(d*SR))/SR
def noise(d): return rs.randn(int(d*SR))
def lp(x,f): return sosfilt(butter(2,min(f,SR/2-100),'low',fs=SR,output='sos'),x)
def bp(x,lo,hi): return sosfilt(butter(2,[max(lo,20),min(hi,SR/2-100)],'band',fs=SR,output='sos'),x)
def sweep(d,f0,f1,exp=True):
    t=T(d); f=f0*(f1/f0)**(t/d) if exp else f0+(f1-f0)*t/d
    return np.sin(2*np.pi*np.cumsum(f)/SR)
def env(n,a,r):
    e=np.ones(n);na=max(1,int(a*SR));nr=max(1,int(r*SR))
    e[:na]=np.linspace(0,1,na);e[-nr:]=np.minimum(e[-nr:],np.linspace(1,0,nr));return e
def decay(d,tau): return np.exp(-T(d)/tau)
def sq(f,d): return np.sign(np.sin(2*np.pi*np.asarray(f)*T(d) if np.isscalar(f) else 2*np.pi*np.cumsum(f)/SR))
def place(buf,x,at):
    i=int(at*SR);n=min(len(x),len(buf)-i)
    if n>0: buf[i:i+n]+=x[:n]
def fin(x,peak=.9):
    x=np.tanh(x*1.3);x=x/np.max(np.abs(x))*peak
    n=int(.02*SR);x[-n:]*=np.linspace(1,0,n);return x
def save(name,x):
    w=wave.open('sfx/'+name,'wb');w.setnchannels(1);w.setsampwidth(2);w.setframerate(SR)
    w.writeframes((np.clip(x,-1,1)*32767).astype('<i2').tobytes());w.close()
# ---- 発生（#253 の導入 3.8 秒に合わせる：ゴゴゴ 0.15-1.3 / ドン 1.3 / 帯 1.9 / 踏ん張れ 3.2）----
def occur():
    D=3.8;b=np.zeros(int(D*SR));t=T(D)
    # ゴゴゴゴ：低い唸り＋8 回/秒のうねり、1.3 秒まで育つ
    rum=lp(noise(D),180)*6+np.sin(2*np.pi*52*t)*.6+np.sin(2*np.pi*78*t+np.sin(2*np.pi*7*t))*.35
    gate=.55+.45*np.sin(2*np.pi*8.5*t)**2
    g=np.zeros_like(t);m=(t>=.15)&(t<1.3);g[m]=((t[m]-.15)/1.15)**1.4*.9
    m2=t>=1.3;g[m2]=.35*np.exp(-(t[m2]-1.3)/1.4)+.18          # ドンのあとは低く残る
    b+=rum*gate*g*.55
    # ドン
    place(b,sweep(.9,150,34)*decay(.9,.28),1.3);place(b,lp(noise(.9),700)*decay(.9,.07)*1.1,1.3)
    # 帯：2 回の警告音（四角波・低め）＋低い持続音
    for k,a in enumerate((1.95,2.35)):
        e=sq(330,.2)*env(int(.2*SR),.005,.08)*.16;place(b,e,a)
    dr=(np.sin(2*np.pi*46*t)+.5*np.sin(2*np.pi*92*t))*np.clip((t-1.9)/1.0,0,1)*.28
    b+=dr*(t>=1.9)
    # 吸い込まれる気配：2.4〜3.2 に帯域ノイズが上へ
    w=bp(noise(.9),200,2600)*np.linspace(0,1,int(.9*SR))**2*.55;place(b,w,2.4)
    # 踏ん張れ：短い一撃
    place(b,sweep(.3,240,95)*decay(.3,.09)*.9,3.2);place(b,sq(440,.1)*env(int(.1*SR),.002,.05)*.22,3.2);place(b,lp(noise(.3),1500)*decay(.3,.04)*.5,3.2)
    return fin(b)
# ---- 前ぶれ 5 秒：低い唸りが育ち、警告の点が 1 秒ごと→速く ----
def notice():
    D=5.0;b=np.zeros(int(D*SR));t=T(D);u=t/D
    b+=(np.sin(2*np.pi*(44+16*u)*t)+.5*np.sin(2*np.pi*(88+32*u)*t))*(.12+.3*u)*np.clip(t/.9,0,1)
    b+=lp(noise(D),250)*3*(.1+.35*u)
    h=bp(noise(D),300,1800)*(u**2)*.55;b+=h
    ts=[1.0,2.0,3.0,3.6,4.1,4.5,4.8]
    for i,a in enumerate(ts):
        f=620+40*i;e=sq(f,.12)*env(int(.12*SR),.003,.07)*(.13+.02*i);place(b,e,a)
    return fin(b,.8)
# ---- 逃げ切った 1.8 秒：引力がほどけ、澄んだ上昇音 ----
def ok():
    D=1.8;b=np.zeros(int(D*SR));t=T(D)
    w=bp(noise(.8),180,2200)*np.linspace(1,0,int(.8*SR))**1.5*.5;place(b,w,0)
    place(b,sweep(.7,110,48)*decay(.7,.25)*.5,0)
    for k,(f,a) in enumerate(((523.25,.45),(659.25,.6),(783.99,.75),(1046.5,.9))):
        n=int(.5*SR);tt=np.arange(n)/SR
        tri=2/np.pi*np.arcsin(np.sin(2*np.pi*f*tt))
        place(b,tri*np.exp(-tt/.16)*.32,a)
    # 外へ広がる輪の気配
    place(b,bp(noise(.6),1500,5000)*decay(.6,.18)*.12,.45)
    return fin(b,.8)
# ---- 吸い込まれた 2.6 秒：渦を巻いて上がり、ドンと消える ----
def ng():
    D=2.6;b=np.zeros(int(D*SR))
    n=int(.95*SR);u=np.arange(n)/n
    f=bp(noise(.95),150,3200)*(u**1.6)*(.6+.4*np.sin(2*np.pi*(6+14*u)*np.arange(n)/SR))*.8
    place(b,f,.0)
    sp=sweep(.95,180,1500)*(u**1.4)*.35;place(b,sp,0)         # 渦の音程が上がる
    place(b,sq(np.linspace(300,2200,int(.9*SR)),.9)*(u[:int(.9*SR)]**2)*.07,0)
    # 吸い込まれて消える：音が一点へ抜ける
    place(b,sweep(.5,1500,60)*decay(.5,.14)*.45,.9)
    place(b,sweep(.7,95,28)*decay(.7,.22),.95);place(b,lp(noise(.5),500)*decay(.5,.08)*.9,.95)
    # 空き枠（赤い角）の短い低音の二つ打ち
    for a in (1.55,1.8): place(b,sq(150,.1)*env(int(.1*SR),.002,.06)*.28,a)
    return fin(b)
for n,fn in (('blackhole_occur',occur),('blackhole_notice',notice),('blackhole_ok',ok),('blackhole_ng',ng)):
    x=fn();save(n+'.wav',x);print(n,round(len(x)/SR,2),'s')
