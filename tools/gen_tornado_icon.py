#!/usr/bin/env python3
"""Draws the Dai Tatsumaki jutsu icon (textures/jutsu/daitatsumaki.png): the Kamaitachi icon's frame and
background with its picture cleared, and a funnel of white wind rings drawn on it. Run from the source root."""
import numpy as np, math
from PIL import Image, ImageDraw
src='resources/assets/shinobiarts/textures/jutsu/kamaitachi.png'
im=np.array(Image.open(src).convert('RGBA')).astype(float)
h,w=im.shape[:2]
rgb=im[...,:3]
white=(rgb.min(axis=2)>95)
inner=np.zeros((h,w),bool); inner[3:61,3:61]=True
yy,xx=np.mgrid[0:h,0:w]
# radial gradient centre ~ (28,28): average colour by distance bin over non-white inner pixels
cx,cy=28,30
d=np.sqrt((xx-cx)**2+(yy-cy)**2)
bins=np.round(d).astype(int)
out=im.copy()
for b in np.unique(bins[inner]):
    sel=inner&~white&(bins==b)
    k=2
    while sel.sum()==0 and k<40:
        sel=inner&~white&(np.abs(bins-b)<=k); k+=2
    out[inner&(bins==b),:3]=rgb[sel].mean(axis=0)
img=Image.fromarray(out.clip(0,255).astype(np.uint8),'RGBA')
# draw funnel at 4x then downsample for smooth lines
S=4
big=img.resize((w*S,h*S),Image.NEAREST)
layer=Image.new('RGBA',big.size,(0,0,0,0))
dr=ImageDraw.Draw(layer)
top,bottom=12,54
n=7
for i in range(n):
    t=i/(n-1)
    y=bottom-(bottom-top)*t
    rx=4+20*t**0.9
    ry=1.5+3.5*t
    xc=32+math.sin(t*2.2)*3
    box=[(xc-rx)*S,(y-ry)*S,(xc+rx)*S,(y+ry)*S]
    width=int((1.2+1.4*t)*S)
    dr.arc(box,start=200,end=520-60*(i%2),fill=(240,252,255,235),width=width)
# debris dots
for (x,y) in [(14,40),(50,30),(47,46),(18,22),(53,18)]:
    dr.ellipse([(x-1.2)*S,(y-1.2)*S,(x+1.2)*S,(y+1.2)*S],fill=(230,245,250,200))
big.alpha_composite(layer)
res=big.resize((w,h),Image.LANCZOS)
res.save('resources/assets/shinobiarts/textures/jutsu/daitatsumaki.png')
