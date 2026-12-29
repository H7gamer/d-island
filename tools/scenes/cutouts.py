# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""Makes cut-outs for music mode (Services/SmallThings.cs). Needs Pillow and numpy, and onnxruntime with the U2-Net model for cutting.
py tools/scenes/cutouts.py --cut <u2net.onnx> <folder of photos> <folder>   cuts the one thing out of each photo; what doesn't come out clean is left out, with the reason in <folder>.json
py tools/scenes/cutouts.py <list.json> <pack.zip> [title]                   packs them, with what the choosing needs: how light, which colour, how round
list.json: [{file, kind, faces, by, page, licence}], each one looked at. CC0 and public domain only: check every photo's own page. No people, no writing.
Environment: T threads, LIM stops after so many good ones."""
import glob, io, json, os, sys, time, zipfile
import numpy as np
from PIL import Image, ImageFilter
Image.MAX_IMAGE_PIXELS = 90_000_000

def mask(im):
    a=np.asarray(im.resize((320,320),Image.BILINEAR),np.float32); a=a/max(a.max(),1); a=(a-[.485,.456,.406])/[.229,.224,.225]
    m=net.run([net.get_outputs()[0].name],{inp:a.transpose(2,0,1)[None].astype(np.float32)})[0][0,0]; lo,hi=m.min(),m.max(); m=(m-lo)/max(hi-lo,1e-6)
    return Image.fromarray((m*255).astype(np.uint8)).resize(im.size,Image.BICUBIC)
def box(a,r):
    k=2*r+1
    for ax in (0,1):
        p=[(0,0)]*a.ndim; p[ax]=(r+1,r); c=np.cumsum(np.pad(a,p,mode='edge'),axis=ax,dtype=np.float64); a=(np.take(c,range(k,c.shape[ax]),ax)-np.take(c,range(0,c.shape[ax]-k),ax))/k
    return a.astype(np.float32)
def guided(I,p,r,e): # the mask's edge follows the photo's
    mI=box(I,r); mp=box(p,r); g=mI.mean(2); I1=I.mean(2); c=box(I1*p,r)-g*mp; v=box(I1*I1,r)-g*g; a=c/(v+e); b=mp-a*g; return box(a,r)*I1+box(b,r)
def parts(m): # the pieces of a small mask
    lab=np.zeros(m.shape,int); n=0; out=[]
    for y,x in zip(*np.nonzero(m)):
        if lab[y,x]: continue
        n+=1; st=[(y,x)]; lab[y,x]=n; c=0
        while st:
            i,j=st.pop(); c+=1
            for a,b in ((i+1,j),(i-1,j),(i,j+1),(i,j-1)):
                if 0<=a<m.shape[0] and 0<=b<m.shape[1] and m[a,b] and not lab[a,b]: lab[a,b]=n; st.append((a,b))
        out.append((c,n))
    return lab,sorted(out,reverse=True)
def cut(path, to):
    im=Image.open(path).convert('RGB'); im.thumbnail((1400,1400)); W,H=im.size; m=mask(im); a=np.asarray(m,np.float32)/255
    ys,xs=np.nonzero(a>.5)
    if len(ys)<.012*W*H: return 'too small'
    rim=(a[0]>.5).sum()+(a[-1]>.5).sum()+(a[:,0]>.5).sum()+(a[:,-1]>.5).sum()
    if rim>.12*(W+H): return 'cut off' # clearly runs out of the photo: no need for the second look
    pad=.12*max(xs.max()-xs.min(),ys.max()-ys.min()); b=(int(max(0,xs.min()-pad)),int(max(0,ys.min()-pad)),int(min(W,xs.max()+pad)),int(min(H,ys.max()+pad)))
    im=im.crop(b); k=560/max(im.size); im=im.resize((max(1,round(im.width*k)),max(1,round(im.height*k))),Image.LANCZOS); first=np.asarray(m.crop(b).resize(im.size),np.float32)/255; a=np.asarray(mask(im),np.float32)/255 # a second, closer look
    if np.minimum(a,first).sum()/max(1,np.maximum(a,first).sum())<.72: return 'unsure'
    w,h=im.size; I=np.asarray(im,np.float32)/255
    small=np.asarray(Image.fromarray((a*255).astype(np.uint8)).resize((w//4,h//4),Image.BOX))>110; lab,ps=parts(small)
    if not ps: return 'nothing'
    if len(ps)>1 and ps[1][0]>.12*ps[0][0]: return 'several'
    keep=Image.fromarray(((lab==ps[0][1])*255).astype(np.uint8)).resize((w,h),Image.BILINEAR).filter(ImageFilter.MaxFilter(9)).filter(ImageFilter.GaussianBlur(2)); a=a*np.asarray(keep,np.float32)/255
    soft=((a>.12)&(a<.88)).sum()/max(1,(a>.5).sum())
    if soft>.30: return 'blurred edge %.2f'%soft
    e=3; edge=np.concatenate([a[:e].max(0),a[-e:].max(0),a[:,:e].max(1),a[:,-e:].max(1)]); touch=(edge>.5).sum()
    if touch>.05*(w+h): return 'cut off'
    a=np.clip((guided(I,a,5,2e-4)-.5)*1.9+.42,0,1)
    solid=(a>.97).astype(np.float32); sw=box(solid,4); ins=np.stack([box(I[...,i]*solid,4) for i in range(3)],2)/np.maximum(sw,1e-3)[...,None]; rgb=np.where((solid>0)[...,None]|(sw<.01)[...,None],I,ins)
    g=I.mean(2); sharp=float(np.abs(g-box(g,2))[a>.9].mean()) if (a>.9).any() else 0
    if sharp<.008: return 'out of focus'
    ys,xs=np.nonzero(a>.05); out=Image.fromarray((np.dstack([rgb,a])*255).clip(0,255).astype(np.uint8),'RGBA').crop((xs.min(),ys.min(),xs.max()+1,ys.max()+1)); out.thumbnail((400,400),Image.LANCZOS); out.save(to,'WEBP',quality=80,method=4); return None

def cut_all(model, source, to):
    global net, inp
    import onnxruntime as ort
    o = ort.SessionOptions(); o.intra_op_num_threads = int(os.environ.get('T', '4')); o.enable_cpu_mem_arena = False  # keeps some 300 MB free
    net = ort.InferenceSession(model, o, providers=['CPUExecutionProvider']); inp = net.get_inputs()[0].name
    os.makedirs(to, exist_ok=True); lf = to.rstrip('/\\') + '.json'; log = json.load(open(lf)) if os.path.exists(lf) else {}
    for f in sorted(glob.glob(source + '/*.jpg')):
        i = os.path.splitext(os.path.basename(f))[0]
        if i in log: continue
        if sum(v == 'ok' for v in log.values()) >= int(os.environ.get('LIM', '9999')): break
        try: log[i] = cut(f, f'{to}/{i}.webp') or 'ok'
        except Exception as x: log[i] = 'error ' + str(x)[:60]
        json.dump(log, open(lf, 'w'))
    print(sum(v == 'ok' for v in log.values()), 'of', len(log))

def look(im):
    """How light it is, its colour (-1: none), how round."""
    im = im.convert('RGBA'); a = np.asarray(im.resize((max(1, im.width // 4), max(1, im.height // 4)), Image.BOX), np.float32) / 255
    rgb, o = a[..., :3], a[..., 3]; w = o / max(o.sum(), 1e-6); light = float(((rgb @ [.2126, .7152, .0722]) * w).sum())
    top, low = rgb.max(2), rgb.min(2); c = top - low; r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]; d = np.maximum(c, 1e-6)
    hue = np.where(top == r, (g - b) / d % 6, np.where(top == g, (b - r) / d + 2, (r - g) / d + 4)) * 60; strong = w * np.where(c > .1, c, 0)
    share = float((w * c).sum()); h = np.histogram(hue, 36, (0, 360), weights=strong)[0]; h = h + np.roll(h, 1) + np.roll(h, -1); k = int(h.argmax())
    near = np.abs((hue - (k * 10 + 5) + 180) % 360 - 180) < 20; mean = (k * 10 + 5 + float((((hue - (k * 10 + 5) + 180) % 360 - 180) * strong * near).sum() / max((strong * near).sum(), 1e-6))) % 360
    s = o > .5; ys, xs = np.nonzero(s); area = s.sum(); y, x = ys.mean(), xs.mean(); q = np.hypot(ys - y, xs - x); full = area / (np.pi * max(q.max(), 1) ** 2)  # a full disc: 1
    return round(light, 2), round(mean) if share > .075 else -1, round(float(min(1, full)), 2)

def pack(list_, to, title='D-Island cutouts'):
    index, credits, names = [], [], set()
    with zipfile.ZipFile(to, 'w') as z:
        for p in json.load(open(list_, encoding='utf-8')):
            data = open(p['file'], 'rb').read(); n = p['kind'] + '-' + os.path.splitext(os.path.basename(p['file']))[0] + '.webp'
            if n in names: continue
            names.add(n); light, hue, round_ = look(Image.open(io.BytesIO(data))); z.writestr(n, data)
            index.append(dict(f=n, k=p['kind'], d=p.get('faces', 0), l=light, h=hue, r=round_, **({'t': p['shows']} if p.get('shows') else {}))); credits.append(f"{n}: {p['by'] or 'unknown'}, {p['licence']}, {p['page']}")
        z.writestr('things.json', json.dumps(index)); z.writestr('CREDITS.txt', title + ': small things cut out of photos, for D-Island\'s music mode.\nAll are CC0 or in the public domain; no credit is needed, but here is who made them.\n\n' + '\n'.join(credits))
    count = {}
    for t in index: count[t['k']] = count.get(t['k'], 0) + 1
    print(len(index), 'cut-outs, %.1f MB' % (os.path.getsize(to) / 1e6), count)

if __name__ == '__main__':
    if len(sys.argv) > 4 and sys.argv[1] == '--cut': cut_all(*sys.argv[2:5])
    elif len(sys.argv) > 2: pack(*sys.argv[1:4])
    else: print(__doc__)
