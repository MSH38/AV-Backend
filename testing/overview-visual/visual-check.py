"""DPI-aware native Windows client capture and strict unmasked RGB comparison."""
import ctypes as C
from ctypes import wintypes as W
import json, sys, time
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent/'.packages'))
from PIL import Image, ImageGrab, ImageChops, ImageEnhance
u=C.windll.user32
u.SetThreadDpiAwarenessContext.argtypes=[C.c_void_p]
u.SetThreadDpiAwarenessContext(C.c_void_p(-4))
u.GetWindowLongW.argtypes=[W.HWND,C.c_int]
u.GetClientRect.argtypes=[W.HWND,C.POINTER(W.RECT)]
u.ClientToScreen.argtypes=[W.HWND,C.POINTER(W.POINT)]
u.GetDpiForWindow.argtypes=[W.HWND]
u.GetDpiForWindow.restype=W.UINT
u.AdjustWindowRectExForDpi.argtypes=[C.POINTER(W.RECT),W.DWORD,W.BOOL,W.DWORD,W.UINT]
u.MoveWindow.argtypes=[W.HWND,C.c_int,C.c_int,C.c_int,C.c_int,W.BOOL]

def capture(hwnd,path,width,height,hover=False):
    dpi=u.GetDpiForWindow(hwnd)
    rect=W.RECT(0,0,width,height)
    u.AdjustWindowRectExForDpi(C.byref(rect),u.GetWindowLongW(hwnd,-16),False,u.GetWindowLongW(hwnd,-20),dpi)
    u.ShowWindow(hwnd,9)
    u.MoveWindow(hwnd,40,40,rect.right-rect.left,rect.bottom-rect.top,True)
    u.SetForegroundWindow(hwnd)
    time.sleep(1)
    client=W.RECT();u.GetClientRect(hwnd,C.byref(client));point=W.POINT();u.ClientToScreen(hwnd,C.byref(point))
    u.SetCursorPos(point.x+1243,point.y+114) if hover else u.SetCursorPos(5,5)
    time.sleep(.25)
    image=ImageGrab.grab(bbox=(point.x,point.y,point.x+client.right,point.y+client.bottom),all_screens=True)
    image.save(path)
    result={'clientWidth':client.right,'clientHeight':client.bottom,'dpi':dpi,'scale':dpi/96,'origin':[point.x,point.y],'capture':'Windows client rectangle / physical pixels; OS chrome excluded'}
    Path(path).with_suffix('.json').write_text(json.dumps(result,indent=2))
    print(json.dumps(result))

def compare(reference,implementation,prefix):
    a=Image.open(reference).convert('RGB');b=Image.open(implementation).convert('RGB')
    if a.size!=b.size:raise ValueError(f'Unmatched dimensions: {a.size} vs {b.size}')
    d=ImageChops.difference(a,b)
    pixels=list(d.getdata());changed=sum(any(v for v in p) for p in pixels)
    result={'reference':str(reference),'implementation':str(implementation),'width':a.width,'height':a.height,'changedPixels':changed,'totalPixels':a.width*a.height,'differencePercent':100*changed/(a.width*a.height),'meanAbsoluteChannelError':sum(sum(p) for p in pixels)/(a.width*a.height*3),'threshold':0,'masking':'none','formula':'100 * count(any RGB channel differs) / (width * height)'}
    side=Image.new('RGB',(a.width*2,a.height));side.paste(a,(0,0));side.paste(b,(a.width,0));side.save(str(prefix)+'-side-by-side.png')
    ImageEnhance.Brightness(d).enhance(4).save(str(prefix)+'-difference.png')
    Path(str(prefix)+'-metrics.json').write_text(json.dumps(result,indent=2));print(json.dumps(result))

if sys.argv[1] in ('capture','hover'):capture(int(sys.argv[2]),sys.argv[3],int(sys.argv[4]),int(sys.argv[5]),sys.argv[1]=='hover')
elif sys.argv[1]=='compare':compare(*sys.argv[2:5])
