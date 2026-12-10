import numpy as np, wave, struct, os
SR=44100
OUT=os.path.dirname(os.path.abspath(__file__))
rng=np.random.default_rng(7)
def freq(m): return 440*2**((m-69)/12)
def add(buf,start,sig,gain=1.0,pan=0.0):
    i=int(start*SR); n=min(len(sig),len(buf)-i)
    if n<=0: return
    l=np.sqrt((1-pan)/2)*np.sqrt(2); r=np.sqrt((1+pan)/2)*np.sqrt(2)
    buf[i:i+n,0]+=sig[:n]*gain*l; buf[i:i+n,1]+=sig[:n]*gain*r
def tone(m,dur,kind='sine',attack=0.01,decay=None):
    t=np.arange(int(dur*SR))/SR; f=freq(m)
    if kind=='sine': s=np.sin(2*np.pi*f*t)
    elif kind=='tri': s=2*np.abs(2*((f*t)%1)-1)-1
    elif kind=='saw': s=sum(np.sin(2*np.pi*f*k*t)/k for k in range(1,7))
    elif kind=='bell': s=np.sin(2*np.pi*f*t)+0.4*np.sin(2*np.pi*f*2.76*t)*np.exp(-t*6)+0.15*np.sin(2*np.pi*f*5.4*t)*np.exp(-t*12)
    elif kind=='pluck': s=np.sin(2*np.pi*f*t)+0.5*np.sin(2*np.pi*f*2*t)+0.2*np.sin(2*np.pi*f*3*t)
    env=np.minimum(1,t/max(attack,1e-4))
    if decay: env*=np.exp(-t*decay)
    else:
        rel=min(0.15,dur*0.4); env*=np.where(t>dur-rel,np.maximum(0,(dur-t)/rel),1)
    return s*env
def kick(dur=0.18):
    t=np.arange(int(dur*SR))/SR; f=110*np.exp(-t*18)+42
    ph=np.cumsum(f)/SR; return np.sin(2*np.pi*ph)*np.exp(-t*14)
def hat(dur=0.05,open_=False):
    t=np.arange(int(dur*SR))/SR; s=rng.standard_normal(len(t))
    s=np.diff(np.concatenate([[0],s]))  # crude highpass
    return s*np.exp(-t*(30 if not open_ else 10))*0.5
def clap(dur=0.16):
    t=np.arange(int(dur*SR))/SR; s=rng.standard_normal(len(t))
    env=(np.exp(-t*35)+0.6*np.exp(-np.abs(t-0.02)*60)+0.5*np.exp(-np.abs(t-0.04)*50))
    return s*env*0.4
def metal(m=88,dur=0.12):
    t=np.arange(int(dur*SR))/SR; f=freq(m)
    return (np.sin(2*np.pi*f*t)+0.6*np.sin(2*np.pi*f*1.51*t)+0.3*np.sin(2*np.pi*f*2.09*t))*np.exp(-t*28)

# chords as midi note lists (root, chord tones)
def track(bpm,prog,bars_repeat=2,style='warm'):
    beat=60/bpm; bar=beat*4; total=bar*len(prog)*bars_repeat
    buf=np.zeros((int(total*SR),2))
    for rep in range(bars_repeat):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*len(prog)+bi)*bar
            # pad
            for j,m in enumerate(tones):
                add(buf,b0,tone(m,bar,kind='tri' if style!='ice' else 'sine',attack=0.4),gain=0.055 if style!='volcan' else 0.04,pan=(j-1)*0.25)
            if style=='warm':
                for beat_i in range(4):
                    add(buf,b0+beat_i*beat,kick(),0.35)
                    add(buf,b0+beat_i*beat+beat/2,hat(),0.10,pan=0.2)
                    add(buf,b0+beat_i*beat,tone(root-12,beat*0.95,'sine',attack=0.005),0.20)
                arp=[tones[0]+12,tones[1]+12,tones[2]+12,tones[1]+12,tones[0]+24,tones[2]+12,tones[1]+12,tones[2]+12]
                for i,m in enumerate(arp): add(buf,b0+i*beat/2,tone(m,beat*0.9,'pluck',decay=5),0.10,pan=-0.15 if i%2 else 0.15)
            elif style=='ice':
                add(buf,b0,tone(root-12,bar,'sine',attack=0.2),0.12)
                notes=[tones[2]+12,tones[1]+12,tones[0]+24,tones[2]+12]
                for i,m in enumerate(notes):
                    if (bi+i)%3!=2: add(buf,b0+i*beat,tone(m,beat*1.8,'bell',decay=2.2),0.13,pan=(i-1.5)*0.2)
                add(buf,b0+beat*1.5,tone(tones[0]+24,beat,'bell',decay=3),0.05,pan=0.3)
            elif style=='volcan':
                for i in range(8):
                    add(buf,b0+i*beat/2,tone(root-12+(12 if i%4==3 else 0),beat*0.45,'saw',attack=0.003,decay=6),0.13)
                    if i%2==1: add(buf,b0+i*beat/2,metal(84+ (bi%3)*2),0.05,pan=0.25)
                for beat_i in range(4): add(buf,b0+beat_i*beat,kick(),0.42)
                arp=[tones[0]+12,tones[0]+12,tones[1]+12,tones[0]+12,tones[2]+12,tones[1]+12]
                for i,m in enumerate(arp): add(buf,b0+i*beat*2/3,tone(m,beat*0.6,'pluck',decay=7),0.07,pan=-0.2)
            elif style=='fever':
                for beat_i in range(4):
                    add(buf,b0+beat_i*beat,kick(),0.45)
                    if beat_i%2==1: add(buf,b0+beat_i*beat,clap(),0.16)
                    add(buf,b0+beat_i*beat+beat/2,hat(0.09,True),0.12,pan=0.2)
                    add(buf,b0+beat_i*beat,tone(root-12,beat*0.9,'tri',attack=0.004),0.20)
                    add(buf,b0+beat_i*beat+beat/2,tone(root,beat*0.4,'tri',attack=0.004,decay=8),0.10)
                arp=[tones[0]+12,tones[2]+12,tones[1]+12,tones[2]+12]*4
                for i,m in enumerate(arp): add(buf,b0+i*beat/4,tone(m,beat*0.45,'pluck',decay=9),0.065,pan=-0.2 if i%2 else 0.2)
    # gentle fade in/out for preview (loop point is bar-aligned)
    n=len(buf); fade=int(0.08*SR)
    buf[:fade]*=np.linspace(0,1,fade)[:,None]; buf[-fade:]*=np.linspace(1,0,fade)[:,None]
    peak=np.max(np.abs(buf)); buf=buf/peak*0.82
    return buf

tracks=[
 ("01-mergeline-main-prometheus.wav",100,[(57,[57,60,64]),(53,[53,57,60]),(48,[48,52,55]),(55,[55,59,62])],'warm'),
 ("02-glacia-ice.wav",72,[(48,[48,52,55,59]),(57,[57,60,64,67]),(53,[53,57,60,64]),(55,[55,59,62,64])],'ice'),
 ("03-volcan-forge.wav",112,[(50,[50,53,57]),(50,[50,53,57]),(46,[46,50,53]),(45,[45,49,52])],'volcan'),
 ("04-tempest-fever.wav",128,[(48,[48,52,55]),(55,[55,59,62]),(57,[57,60,64]),(53,[53,57,60])],'fever'),
]
for name,bpm,prog,style in tracks:
    buf=track(bpm,prog,2,style)
    pcm=(buf*32767).astype('<i2')
    with wave.open(os.path.join(OUT,name),'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, round(len(buf)/SR,1),'s')
