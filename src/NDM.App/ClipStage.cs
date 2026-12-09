// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace NDM.App;

/// <summary>The picture area of the clip window: a small page in the app's own WebView2 that plays the preview and draws the crop frame over it
/// (a window of its own cannot be drawn over, so the frame, the dimming and the guides live in the page; the arithmetic stays in C#).
/// The page loads no address from outside: it is handed one preview address (or a still picture) by the window.</summary>
public sealed class ClipStage : Grid
{
    private readonly WebView2 web = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 11, 15, 26) };
    private TaskCompletionSource<bool> loaded = new();
    private string accent = "#3b82f6";
    public bool IsReady { get; private set; }
    public string? Unavailable { get; private set; }
    /// <summary>The player knows the length and the picture size: duration, width, height.</summary>
    public event Action<double, int, int>? Meta;
    /// <summary>Playing time (seconds) and whether the player is paused.</summary>
    public event Action<double, bool>? Time;
    public event Action<double, double>? Dragged;          // move of the crop frame as fractions of the picture
    public event Action<int, double, double>? Corner;      // corner 0..3 and the pointer place as fractions of the picture
    public event Action? PlayerError;
    public event Action? Ended;
    public event Action? Playing;
    public event Action<double, double>? CaptionDragged;   // where the person wants the middle of the caption block, as fractions of the visible picture
    public event Action? CaptionDragEnded;
    public event Action? CaptionReset;                      // double click on the caption: back to the centre
    public FrameworkElement WebControl => web;

    public ClipStage()
    {
        FlowDirection = FlowDirection.LeftToRight; Background = System.Windows.Media.Brushes.Black; MinHeight = 160;
        Children.Add(web);
    }

    /// <summary>Starts the page. Fails softly: <see cref="Unavailable"/> says why (no runtime, folder not writable).</summary>
    public async Task<bool> InitializeAsync(string dataFolder, string accentColor)
    {
        accent = accentColor;
        try
        {
            if (CoreWebView2Environment.GetAvailableBrowserVersionString() is not { Length: > 0 }) { Unavailable = "no-runtime"; return false; }
            Directory.CreateDirectory(dataFolder);
            var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-features=msSmartScreenProtection");
            var env = await CoreWebView2Environment.CreateAsync(null, dataFolder, options);
            await web.EnsureCoreWebView2Async(env);
            var core = web.CoreWebView2; var s = core.Settings;
            s.AreDevToolsEnabled = false; s.AreDefaultContextMenusEnabled = false; s.IsStatusBarEnabled = false; s.IsZoomControlEnabled = false; s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = false; s.AreBrowserAcceleratorKeysEnabled = false; s.IsSwipeNavigationEnabled = false;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => { if (e.Uri != "about:blank" && !e.Uri.StartsWith("data:", StringComparison.Ordinal)) e.Cancel = true; };
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.WebMessageReceived += OnMessage;
            core.NavigationCompleted += (_, _) => { IsReady = true; loaded.TrySetResult(true); };
            core.NavigateToString(Page(accent));
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20));
            return true;
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException or System.Runtime.InteropServices.COMException or ArgumentException)
        { Unavailable = ex.GetType().Name; return false; }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString()); var r = doc.RootElement; var kind = r.GetProperty("t").GetString();
            double N(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
            switch (kind)
            {
                case "meta": Meta?.Invoke(N("dur"), (int)N("w"), (int)N("h")); break;
                case "time": Time?.Invoke(N("v"), r.TryGetProperty("paused", out var p) && p.GetBoolean()); break;
                case "drag": Dragged?.Invoke(N("dx"), N("dy")); break;
                case "corner": Corner?.Invoke((int)N("c"), N("px"), N("py")); break;
                case "error": PlayerError?.Invoke(); break;
                case "ended": Ended?.Invoke(); break;
                case "playing": Playing?.Invoke(); break;
                case "capdrag": CaptionDragged?.Invoke(N("x"), N("y")); break;
                case "capend": CaptionDragEnded?.Invoke(); break;
                case "capreset": CaptionReset?.Invoke(); break;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
    }

    private void Send(string command)
    {
        if (!IsReady || web.CoreWebView2 is null) return;
        try { web.CoreWebView2.PostWebMessageAsString(command); } catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException) { }
    }
    private static string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
    private void Cmd(string name, string args = "") => Send("{\"c\":\"" + name + "\"" + args + "}");

    public void SetSource(string url) => Cmd("src", ",\"url\":" + JsonSerializer.Serialize(url));
    public void SetStill(string dataUri) => Cmd("still", ",\"url\":" + JsonSerializer.Serialize(dataUri));
    public void SetSize(int width, int height) => Cmd("size", $",\"w\":{width},\"h\":{height}");
    public void Play() => Cmd("play");
    public void Pause() => Cmd("pause");
    public void Seek(double t) => Cmd("seek", ",\"t\":" + F(t));
    public void SetCrop(double x, double y, double w, double h, bool active) => Cmd("crop", $",\"x\":{F(x)},\"y\":{F(y)},\"w\":{F(w)},\"h\":{F(h)},\"on\":{(active ? "true" : "false")}");
    public void SetLoop(double? start, double end) => Cmd("loop", start is { } s ? $",\"on\":true,\"s\":{F(s)},\"e\":{F(end)}" : ",\"on\":false");
    public void SetAccent(string color) { accent = color; Cmd("accent", ",\"v\":" + JsonSerializer.Serialize(color)); }
    /// <summary>Shows the captions over the visible picture. <paramref name="frame"/> is that picture as fractions of the whole page picture; (x, y) is the middle of the caption block inside it, (bw, bh) its size;
    /// <paramref name="dataUri"/> is the new see-through picture of the words drawn with the block at (x, y), or null to keep the one shown (the page then only moves it).</summary>
    public void SetCaption(bool on, (double X, double Y, double W, double H) frame, double x, double y, double bw, double bh, string? dataUri)
        => Cmd("cap", $",\"on\":{(on ? "true" : "false")},\"fx\":{F(frame.X)},\"fy\":{F(frame.Y)},\"fw\":{F(frame.W)},\"fh\":{F(frame.H)},\"x\":{F(x)},\"y\":{F(y)},\"bw\":{F(bw)},\"bh\":{F(bh)}" + (dataUri is null ? "" : ",\"url\":" + JsonSerializer.Serialize(dataUri)));
    /// <summary>The guide lines through the middle of the picture: shown while the caption is dragged; a line turns to the accent colour when the caption sits on it.</summary>
    public void SetCaptionGuides(bool show, bool snapX, bool snapY) => Cmd("capguide", $",\"on\":{(show ? "true" : "false")},\"sx\":{(snapX ? "true" : "false")},\"sy\":{(snapY ? "true" : "false")}");
    public void SetHint(string text) => Cmd("hint", ",\"v\":" + JsonSerializer.Serialize(text));
    public void SetBadge(string text) => Cmd("badge", ",\"v\":" + JsonSerializer.Serialize(text));
    /// <summary>Runs a short script in the page and gives its text answer (tests use it to read what the page shows).</summary>
    public async Task<string?> EvalAsync(string script)
    {
        if (!IsReady || web.CoreWebView2 is null) return null;
        var raw = await web.CoreWebView2.ExecuteScriptAsync(script); if (raw is null or "null") return null; try { using var doc = JsonDocument.Parse(raw); return doc.RootElement.ValueKind == JsonValueKind.String ? doc.RootElement.GetString() : raw; } catch (JsonException) { return raw; }
    }
    /// <summary>A picture of the page (the player is its own window, so a screenshot of the app window leaves it blank). PNG bytes or null.</summary>
    public async Task<byte[]?> CaptureAsync()
    {
        if (!IsReady || web.CoreWebView2 is null) return null;
        using var ms = new MemoryStream(); await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms); return ms.ToArray();
    }
    public void Release() { try { web.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { } }

    internal static string Page(string accent) => PageTemplate.Replace("__ACCENT__", System.Text.RegularExpressions.Regex.IsMatch(accent, @"\A#[0-9A-Fa-f]{6}\z") ? accent : "#3b82f6");

    private const string PageTemplate = """
<!doctype html><html><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data: blob:; media-src http://127.0.0.1:* https: http:; style-src 'unsafe-inline'; script-src 'unsafe-inline'">
<style>
html,body{margin:0;height:100%;background:#0b0f1a;overflow:hidden;font:12px 'Segoe UI',sans-serif;color:#e6ecf8;user-select:none;-webkit-user-select:none}
#wrap{position:absolute;inset:0;display:flex;align-items:center;justify-content:center}
#box{position:relative;width:320px;height:180px}
#v,#s{position:absolute;left:0;top:0;width:100%;height:100%;display:block;background:#000}
#s{display:none}
.d{position:absolute;background:rgba(0,0,0,.62);pointer-events:none;display:none}
#f{position:absolute;display:none;border:2px solid var(--a);box-sizing:border-box;cursor:move;touch-action:none}
#f .g{position:absolute;background:rgba(255,255,255,.45);pointer-events:none}
.h{position:absolute;width:14px;height:14px;background:var(--a);border:2px solid #fff;border-radius:4px;box-sizing:border-box;touch-action:none}
#c0{left:-8px;top:-8px;cursor:nwse-resize}#c1{right:-8px;top:-8px;cursor:nesw-resize}#c2{left:-8px;bottom:-8px;cursor:nesw-resize}#c3{right:-8px;bottom:-8px;cursor:nwse-resize}
.pill{position:absolute;background:rgba(0,0,0,.55);padding:2px 8px;border-radius:5px;pointer-events:none;font-size:11px}
#hint{left:10px;top:8px;display:none}#badge{right:10px;top:8px;display:none}
#cap{position:absolute;display:none;pointer-events:none;image-rendering:auto}
#caphit{position:absolute;display:none;cursor:move;touch-action:none;outline:1px dashed rgba(255,255,255,.45);outline-offset:2px}
.gl{position:absolute;display:none;pointer-events:none;background:rgba(255,255,255,.55)}#gv{width:1px}#gh{height:1px}.gl.on{background:var(--a);box-shadow:0 0 0 1px rgba(255,255,255,.6)}
#big{position:absolute;left:50%;top:50%;width:54px;height:54px;margin:-27px 0 0 -27px;border-radius:50%;border:2px solid rgba(230,236,248,.55);display:flex;align-items:center;justify-content:center;pointer-events:none;background:rgba(0,0,0,.25)}
#big svg{width:24px;height:24px;fill:#e6ecf8}
</style></head><body style="--a:__ACCENT__">
<div id="wrap"><div id="box">
<video id="v" playsinline preload="auto"></video><img id="s" alt="">
<div class="d" id="d0"></div><div class="d" id="d1"></div><div class="d" id="d2"></div><div class="d" id="d3"></div>
<div id="f"><div class="g" style="left:33.333%;top:0;bottom:0;width:1px"></div><div class="g" style="left:66.666%;top:0;bottom:0;width:1px"></div><div class="g" style="top:33.333%;left:0;right:0;height:1px"></div><div class="g" style="top:66.666%;left:0;right:0;height:1px"></div>
<div class="h" id="c0" data-c="0"></div><div class="h" id="c1" data-c="1"></div><div class="h" id="c2" data-c="2"></div><div class="h" id="c3" data-c="3"></div></div>
<img id="cap" alt=""><div class="gl" id="gv"></div><div class="gl" id="gh"></div><div id="caphit"></div>
<div class="pill" id="hint"></div><div class="pill" id="badge"></div>
<div id="big"><svg viewBox="0 0 24 24"><path d="M8 5v14l11-7z"/></svg></div>
</div></div>
<script>
const $=id=>document.getElementById(id), v=$('v'), s=$('s'), box=$('box'), f=$('f');
const post=o=>{try{window.chrome.webview.postMessage(JSON.stringify(o))}catch(e){}};
let pw=16, ph=9, crop={x:0,y:0,w:1,h:1,on:false}, loop=null, gone=0;
function layout(){
  const W=window.innerWidth, H=window.innerHeight, r=pw/ph; let w=W, h=W/r; if(h>H){h=H; w=H*r;}
  w=Math.max(40,Math.floor(w)); h=Math.max(30,Math.floor(h)); box.style.width=w+'px'; box.style.height=h+'px'; drawCrop();
}
function drawCrop(){
  const w=box.clientWidth, h=box.clientHeight, on=crop.on, d=[0,1,2,3].map(i=>$('d'+i));
  f.style.display=on?'block':'none'; d.forEach(e=>e.style.display=on?'block':'none'); if(!on) return;
  const x=crop.x*w, y=crop.y*h, cw=crop.w*w, ch=crop.h*h;
  f.style.left=x+'px'; f.style.top=y+'px'; f.style.width=cw+'px'; f.style.height=ch+'px';
  const set=(e,l,t,ww,hh)=>{e.style.left=l+'px';e.style.top=t+'px';e.style.width=Math.max(0,ww)+'px';e.style.height=Math.max(0,hh)+'px'};
  set(d[0],0,0,w,y); set(d[1],0,y+ch,w,h-y-ch); set(d[2],0,y,x,ch); set(d[3],x+cw,y,w-x-cw,ch);
}
// the captions: a see-through picture over the visible frame, a hit box around the words, and the centre guides
const cap=$('cap'), hit=$('caphit'), gv=$('gv'), gh=$('gh');
let cp={on:false,fx:0,fy:0,fw:1,fh:1,x:.5,y:.5,bx:.5,by:.5,bw:0,bh:0}, capDrag=null;
function drawCap(){
  const w=box.clientWidth, h=box.clientHeight; const show=cp.on;
  cap.style.display = show && cap.getAttribute('src') ? 'block' : 'none'; hit.style.display = show ? 'block' : 'none';
  if(!show){ gv.style.display='none'; gh.style.display='none'; return; }
  const L=cp.fx*w, T=cp.fy*h, W=cp.fw*w, H=cp.fh*h;
  cap.style.left=L+'px'; cap.style.top=T+'px'; cap.style.width=W+'px'; cap.style.height=H+'px';
  cap.style.transform='translate('+((cp.x-cp.bx)*W)+'px,'+((cp.y-cp.by)*H)+'px)';
  hit.style.left=(L+(cp.x-cp.bw/2)*W)+'px'; hit.style.top=(T+(cp.y-cp.bh/2)*H)+'px'; hit.style.width=Math.max(12,cp.bw*W)+'px'; hit.style.height=Math.max(12,cp.bh*H)+'px';
  gv.style.left=(L+W/2)+'px'; gv.style.top=T+'px'; gv.style.height=H+'px'; gh.style.top=(T+H/2)+'px'; gh.style.left=L+'px'; gh.style.width=W+'px';
}
function capFrac(e){ const r=box.getBoundingClientRect(); return {x:((e.clientX-r.left)/r.width-cp.fx)/cp.fw, y:((e.clientY-r.top)/r.height-cp.fy)/cp.fh}; }
hit.addEventListener('pointerdown',e=>{ const p=capFrac(e); capDrag={ox:cp.x-p.x, oy:cp.y-p.y}; try{hit.setPointerCapture(e.pointerId)}catch(x){} e.preventDefault(); e.stopPropagation(); });
hit.addEventListener('pointermove',e=>{ if(!capDrag) return; const p=capFrac(e); cp.x=p.x+capDrag.ox; cp.y=p.y+capDrag.oy; drawCap(); post({t:'capdrag',x:cp.x,y:cp.y}); });
const capUp=e=>{ if(!capDrag) return; capDrag=null; try{hit.releasePointerCapture(e.pointerId)}catch(x){} post({t:'capend'}); };
hit.addEventListener('pointerup',capUp); hit.addEventListener('pointercancel',capUp);
hit.addEventListener('dblclick',()=>post({t:'capreset'}));
function showBig(){ $('big').style.display = (v.style.display!=='none' && v.paused) || s.style.display==='block' ? 'flex':'none'; }
window.addEventListener('resize',()=>{layout();drawCap();});
v.addEventListener('loadedmetadata',()=>{ if(v.videoWidth){pw=v.videoWidth;ph=v.videoHeight;} layout(); post({t:'meta',dur:v.duration||0,w:v.videoWidth,h:v.videoHeight}); showBig(); });
v.addEventListener('error',()=>{ if(v.getAttribute('src')) post({t:'error'}); });
v.addEventListener('ended',()=>{ post({t:'ended'}); showBig(); });
v.addEventListener('play',()=>{ showBig(); post({t:'playing'}); }); v.addEventListener('pause',showBig);
function tick(){
  if(loop && !v.paused && v.currentTime>=loop.e-0.02){ v.currentTime=loop.s; }
  if(loop && v.currentTime<loop.s-0.3){ v.currentTime=loop.s; }
  const now=performance.now(); if(now-gone>66){ gone=now; post({t:'time',v:v.currentTime,paused:v.paused}); }
  requestAnimationFrame(tick);
}
requestAnimationFrame(tick);
box.addEventListener('click',e=>{ if(e.target.closest('#f')) return; if(v.style.display==='none') return; if(v.paused) v.play().catch(()=>{}); else v.pause(); });
// the crop frame: the page only reports the pointer, C# works out the new frame and sends it back
let mode=null, last=null;
function frac(e){ const r=box.getBoundingClientRect(); return {x:(e.clientX-r.left)/r.width, y:(e.clientY-r.top)/r.height}; }
f.addEventListener('pointerdown',e=>{ const c=e.target.dataset&&e.target.dataset.c; mode=(c!==undefined&&c!=='')?{corner:+c}:{move:true}; last=frac(e); try{f.setPointerCapture(e.pointerId)}catch(x){} e.preventDefault(); });
f.addEventListener('pointermove',e=>{ if(!mode) return; const p=frac(e);
  if(mode.move){ post({t:'drag',dx:p.x-last.x,dy:p.y-last.y}); last=p; } else post({t:'corner',c:mode.corner,px:p.x,py:p.y}); });
const up=e=>{ mode=null; try{f.releasePointerCapture(e.pointerId)}catch(x){} }; f.addEventListener('pointerup',up); f.addEventListener('pointercancel',up);
window.chrome.webview.addEventListener('message',e=>{
  let m; try{m=JSON.parse(e.data)}catch(x){return}
  switch(m.c){
    case 'src': s.style.display='none'; v.style.display='block'; v.src=m.url; v.load(); showBig(); break;
    case 'still': v.pause(); s.src=m.url; s.style.display='block'; s.onload=()=>{ if(s.naturalWidth && !v.getAttribute('src')){pw=s.naturalWidth;ph=s.naturalHeight;layout();} showBig(); }; break;
    case 'size': pw=m.w; ph=m.h; layout(); break;
    case 'play': v.play().catch(()=>post({t:'error'})); break;
    case 'pause': v.pause(); break;
    case 'seek': try{ v.currentTime=Math.max(0,m.t); }catch(x){} break;
    case 'crop': crop={x:m.x,y:m.y,w:m.w,h:m.h,on:m.on}; drawCrop(); break;
    case 'cap': { const fresh = m.url!==undefined; cp.on=m.on; cp.fx=m.fx; cp.fy=m.fy; cp.fw=m.fw; cp.fh=m.fh; cp.x=m.x; cp.y=m.y; cp.bw=m.bw; cp.bh=m.bh;
      if(fresh){ cap.onload=()=>{ cp.bx=m.x; cp.by=m.y; drawCap(); }; cap.src=m.url; } drawCap(); break; }
    case 'capguide': gv.style.display=gh.style.display=m.on?'block':'none'; gv.classList.toggle('on',!!m.sx); gh.classList.toggle('on',!!m.sy); break;
    case 'loop': loop=m.on?{s:m.s,e:m.e}:null; break;
    case 'accent': document.body.style.setProperty('--a',m.v); break;
    case 'hint': $('hint').textContent=m.v; $('hint').style.display=m.v?'block':'none'; break;
    case 'badge': $('badge').textContent=m.v; $('badge').style.display=m.v?'block':'none'; break;
  }
});
layout();
</script></body></html>
""";
}
