import numpy as np, wave, os
SR=44100
OUT=os.path.dirname(os.path.abspath(__file__))
rng=np.random.default_rng(11)
def freq(m): return 440*2**((m-69)/12)
def add(buf,start,sig,gain=1.0,pan=0.0):
    i=int(start*SR); n=min(len(sig),len(buf)-i)
    if n<=0: return
    l=np.sqrt((1-pan)/2)*np.sqrt(2); r=np.sqrt((1+pan)/2)*np.sqrt(2)
    buf[i:i+n,0]+=sig[:n]*gain*l; buf[i:i+n,1]+=sig[:n]*gain*r
def tone(m,dur,kind='sine',attack=0.01,decay=None,detune=0.0):
    t=np.arange(int(dur*SR))/SR; f=freq(m)*(2**(detune/1200))
    if kind=='sine': s=np.sin(2*np.pi*f*t)
    elif kind=='tri': s=2*np.abs(2*((f*t)%1)-1)-1
    elif kind=='saw': s=sum(np.sin(2*np.pi*f*k*t)/k for k in range(1,7))
    elif kind=='brass': s=sum(np.sin(2*np.pi*f*k*t)/(k**1.6) for k in range(1,6))
    elif kind=='square': s=np.tanh(2.5*np.sin(2*np.pi*f*t))
    elif kind=='bell': s=np.sin(2*np.pi*f*t)+0.4*np.sin(2*np.pi*f*2.76*t)*np.exp(-t*6)+0.15*np.sin(2*np.pi*f*5.4*t)*np.exp(-t*12)
    elif kind=='pluck': s=np.sin(2*np.pi*f*t)+0.5*np.sin(2*np.pi*f*2*t)+0.2*np.sin(2*np.pi*f*3*t)
    elif kind=='rhodes': s=np.sin(2*np.pi*f*t)+0.35*np.sin(2*np.pi*f*2*t)*np.exp(-t*4)+0.12*np.sin(2*np.pi*f*4*t)*np.exp(-t*9)
    env=np.minimum(1,t/max(attack,1e-4))
    if decay: env*=np.exp(-t*decay)
    else:
        rel=min(0.15,dur*0.4); env*=np.where(t>dur-rel,np.maximum(0,(dur-t)/rel),1)
    return s*env
def kick(dur=0.18,base=110):
    t=np.arange(int(dur*SR))/SR; f=base*np.exp(-t*18)+42
    ph=np.cumsum(f)/SR; return np.sin(2*np.pi*ph)*np.exp(-t*14)
def hat(dur=0.05,open_=False):
    t=np.arange(int(dur*SR))/SR; s=rng.standard_normal(len(t))
    s=np.diff(np.concatenate([[0],s]))
    return s*np.exp(-t*(30 if not open_ else 10))*0.5
def snare(dur=0.14,chip=False):
    t=np.arange(int(dur*SR))/SR; s=rng.standard_normal(len(t))
    if not chip: s=np.convolve(s,np.ones(24)/24,mode='same')*2.2
    return s*np.exp(-t*22)*0.55
def clap(dur=0.16):
    t=np.arange(int(dur*SR))/SR; s=rng.standard_normal(len(t))
    env=(np.exp(-t*35)+0.6*np.exp(-np.abs(t-0.02)*60)+0.5*np.exp(-np.abs(t-0.04)*50))
    return s*env*0.4
def metal(m=93,dur=0.1):
    t=np.arange(int(dur*SR))/SR; f=freq(m)
    return (np.sin(2*np.pi*f*t)+0.6*np.sin(2*np.pi*f*1.51*t)+0.3*np.sin(2*np.pi*f*2.09*t))*np.exp(-t*30)
def finish(buf,echo=0.0,echo_sec=0.32):
    if echo>0:  # wrap-around echoes keep the loop seamless
        for k in range(1,4):
            buf=buf+np.roll(buf,int(echo_sec*k*SR),axis=0)*(echo**k)
    fade=int(0.08*SR)
    buf[:fade]*=np.linspace(0,1,fade)[:,None]; buf[-fade:]*=np.linspace(1,0,fade)[:,None]
    return buf/np.max(np.abs(buf))*0.82

def title_epic():
    bpm=84; beat=60/bpm; bar=beat*4
    prog=[(48,[48,52,55]),(55,[55,59,62]),(57,[57,60,64]),(53,[53,57,60])]
    melody=[[72,76,79,76],[74,71,74,79],[76,72,76,81],[77,76,72,74]]
    buf=np.zeros((int(bar*4*3*SR),2))
    for rep in range(3):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*4+bi)*bar
            for j,m in enumerate(tones):  # detuned string-ish pad
                for d in (-6,6):
                    add(buf,b0,tone(m+12,bar,'saw',attack=0.5,detune=d),0.020,pan=(j-1)*0.3+d*0.01)
            add(buf,b0,tone(root-12,bar,'sine',attack=0.15),0.16)
            add(buf,b0,kick(0.5,80),0.5); add(buf,b0+beat*2,kick(0.4,90),0.32)
            for i,m in enumerate(melody[bi]):
                add(buf,b0+i*beat,tone(m,beat*0.98,'brass',attack=0.06),0.085)
            arp=[tones[0]+24,tones[1]+24,tones[2]+24,tones[1]+24]*2
            for i,m in enumerate(arp): add(buf,b0+i*beat/2,tone(m,beat*0.8,'bell',decay=4),0.028,pan=-0.25 if i%2 else 0.25)
            if bi==0: add(buf,b0,hat(1.2,True),0.05)
    return finish(buf,echo=0.35,echo_sec=beat*0.75)

def night_chill():
    bpm=76; beat=60/bpm; bar=beat*4; swing=beat*0.12
    prog=[(50,[53,57,60,64]),(55,[53,59,62,64]),(48,[52,55,59,62]),(57,[55,60,64,67])]
    buf=np.zeros((int(bar*4*3*SR),2))
    for rep in range(3):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*4+bi)*bar
            for j,m in enumerate(tones):
                add(buf,b0,tone(m+12,bar*0.95,'rhodes',attack=0.02,decay=1.1),0.055,pan=(j-1.5)*0.18)
                add(buf,b0+beat*2.5+swing,tone(m+12,beat*1.4,'rhodes',decay=1.6),0.035,pan=(j-1.5)*0.18)
            add(buf,b0,tone(root-12,beat*1.8,'sine',attack=0.01),0.20)
            add(buf,b0+beat*2.5+swing,tone(root-5,beat*1.2,'sine',attack=0.01),0.14)
            add(buf,b0,kick(0.22,95),0.30); add(buf,b0+beat*2.5+swing,kick(0.2,95),0.22)
            add(buf,b0+beat,snare(0.16),0.10); add(buf,b0+beat*3,snare(0.16),0.10)
            for i in range(8):
                add(buf,b0+i*beat/2+(swing if i%2 else 0),hat(0.04),0.045 if i%2 else 0.07,pan=0.25)
            lead=[tones[3]+12,tones[2]+12,tones[1]+12]
            for i,m in enumerate(lead):
                if (bi+i)%2==0: add(buf,b0+(i*1.5+0.5)*beat,tone(m,beat,'bell',decay=2.5),0.045,pan=-0.2)
    # vinyl crackle
    crackle=(rng.random(len(buf))>0.9993)*rng.standard_normal(len(buf))*0.12
    buf[:,0]+=crackle; buf[:,1]+=np.roll(crackle,37)
    return finish(buf,echo=0.22,echo_sec=beat*0.75)

def chiptune():
    bpm=144; beat=60/bpm; bar=beat*4
    prog=[(48,[48,52,55]),(57,[57,60,64]),(53,[53,57,60]),(55,[55,59,62])]
    buf=np.zeros((int(bar*4*5*SR),2))
    for rep in range(5):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*4+bi)*bar
            arp=[tones[0]+12,tones[1]+12,tones[2]+12,tones[0]+24,tones[2]+12,tones[1]+12]
            for i in range(16):
                add(buf,b0+i*beat/4,tone(arp[i%6],beat/4*0.92,'square',attack=0.002),0.075,pan=-0.1 if i%2 else 0.1)
            for i in range(8):
                add(buf,b0+i*beat/2,tone(root-12+(7 if i%4==2 else 0),beat/2*0.9,'tri',attack=0.002),0.20)
            for beat_i in range(4):
                add(buf,b0+beat_i*beat,kick(0.12,130),0.34)
                if beat_i%2==1: add(buf,b0+beat_i*beat,snare(0.09,chip=True),0.16)
                add(buf,b0+beat_i*beat+beat/2,hat(0.03),0.09,pan=0.2)
            if rep%2==1:  # lead phrase every other loop
                lead=[tones[2]+24,tones[1]+24,tones[0]+24,tones[1]+24]
                for i,m in enumerate(lead): add(buf,b0+i*beat,tone(m,beat*0.9,'square',attack=0.003),0.05)
    return finish(buf)

def jazz_work():
    bpm=100; beat=60/bpm; bar=beat*4; swing=beat*0.14
    prog=[(50,[53,57,60]),(55,[53,59,62]),(48,[52,55,59]),(57,[55,61,64])]  # Dm7 G7 Cmaj7 A7
    buf=np.zeros((int(bar*4*4*SR),2))
    for rep in range(4):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*4+bi)*bar
            nxt=prog[(bi+1)%4][0]
            walk=[root-12,tones[0]-12,tones[1]-12,nxt-13]
            for i,m in enumerate(walk):
                add(buf,b0+i*beat,tone(m,beat*0.92,'tri',attack=0.008),0.20)
            for i in range(8):  # ride swing pattern
                if i%2==0 or i in (3,7):
                    add(buf,b0+i*beat/2+(swing if i%2 else 0),metal(95),0.035,pan=0.3)
                    add(buf,b0+i*beat/2+(swing if i%2 else 0),hat(0.05),0.05,pan=0.3)
            add(buf,b0+beat,hat(0.08,True),0.07,pan=-0.3); add(buf,b0+beat*3,hat(0.08,True),0.07,pan=-0.3)
            for t0 in (beat*1.5+swing,beat*3.5+swing):  # comping stabs
                for j,m in enumerate(tones):
                    add(buf,b0+t0,tone(m+12,beat*0.7,'rhodes',decay=3.5),0.05,pan=(j-1)*0.15)
            vib=[tones[2]+12,tones[1]+12,tones[0]+12,tones[1]+12]
            for i,m in enumerate(vib):
                if (rep+bi+i)%3!=2:
                    add(buf,b0+i*beat+(swing if i%2 else 0),tone(m+12,beat*1.2,'bell',decay=2.8),0.05,pan=-0.2)
    return finish(buf,echo=0.15,echo_sec=beat*0.5)

def space_ambient():
    bpm=56; beat=60/bpm; bar=beat*4
    prog=[(48,[52,55,59,62]),(57,[60,64,67,71]),(53,[57,60,64,67]),(55,[59,62,64,67])]
    buf=np.zeros((int(bar*4*2*SR),2))
    for rep in range(2):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*4+bi)*bar
            for j,m in enumerate(tones):
                for d in (-8,8):
                    sig=tone(m,bar*1.05,'tri',attack=bar*0.35,detune=d)
                    t=np.arange(len(sig))/SR
                    sig=sig*(0.75+0.25*np.sin(2*np.pi*0.07*t+j))
                    add(buf,b0,sig,0.030,pan=(j-1.5)*0.3+d*0.008)
            add(buf,b0,tone(root-24,bar,'sine',attack=1.0),0.14)
            notes=[tones[3]+12,tones[1]+12,tones[2]+12]
            for i,m in enumerate(notes):
                if (bi*2+i)%3!=1:
                    add(buf,b0+(i*1.33+0.4)*beat,tone(m,beat*2,'bell',decay=1.4),0.06,pan=(i-1)*0.35)
    return finish(buf,echo=0.45,echo_sec=beat*0.75)

def escape_clear():
    bpm=132; beat=60/bpm; bar=beat*4
    prog=[(48,[48,52,55]),(55,[55,59,62]),(57,[57,60,64]),(53,[53,57,60])]
    melody=[[72,72,76,79],[79,74,79,83],[81,76,81,84],[79,77,76,74]]
    buf=np.zeros((int(bar*4*5*SR),2))
    for rep in range(5):
        for bi,(root,tones) in enumerate(prog):
            b0=(rep*4+bi)*bar
            for j,m in enumerate(tones):
                add(buf,b0,tone(m+12,bar,'saw',attack=0.08),0.022,pan=(j-1)*0.25)
            for beat_i in range(4):
                add(buf,b0+beat_i*beat,kick(),0.44)
                if beat_i%2==1: add(buf,b0+beat_i*beat,clap(),0.15)
                add(buf,b0+beat_i*beat+beat/2,hat(0.09,True),0.11,pan=0.2)
                add(buf,b0+beat_i*beat,tone(root-12,beat*0.85,'tri',attack=0.004),0.20)
                add(buf,b0+beat_i*beat+beat/2,tone(root,beat*0.4,'tri',attack=0.004,decay=8),0.10)
            for i,m in enumerate(melody[bi]):
                add(buf,b0+i*beat,tone(m,beat*0.95,'brass',attack=0.02),0.075)
                add(buf,b0+i*beat,tone(m+12,beat*0.6,'bell',decay=5),0.025,pan=0.2)
            arp=[tones[0]+12,tones[2]+12,tones[1]+12,tones[2]+12]*4
            for i,m in enumerate(arp): add(buf,b0+i*beat/4,tone(m,beat*0.4,'pluck',decay=9),0.045,pan=-0.2 if i%2 else 0.2)
    return finish(buf,echo=0.2,echo_sec=beat*0.75)

tracks=[("05-title-epic.wav",title_epic),("06-night-factory-chill.wav",night_chill),
        ("07-chiptune-8bit.wav",chiptune),("08-jazz-workshop.wav",jazz_work),
        ("09-space-ambient.wav",space_ambient),("10-escape-clear.wav",escape_clear)]
for name,fn in tracks:
    buf=fn()
    pcm=(buf*32767).astype('<i2')
    with wave.open(os.path.join(OUT,name),'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, round(len(buf)/SR,1),'s')
