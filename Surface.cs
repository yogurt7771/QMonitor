using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace QMonitor;

// Per-pixel alpha preserves the taskbar background and antialiased text.
internal sealed class Surface(bool tooltip=false,nint host=0) : Form
{
    public nint Host => host;
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p=base.CreateParams;
            // Explorer moves its taskbar above ordinary topmost windows during
            // shell interactions. Docked graphics must share that parent.
            p.Parent=host;
            p.Style=host!=0 ? 0x40000000 : unchecked((int)0x80000000); // WS_CHILD / WS_POPUP
            p.ExStyle=0x80000 | 0x8000000 | 0x80 | (host==0?0x8:0) | (tooltip?0x20:0);
            return p;
        }
    }
    [StructLayout(LayoutKind.Sequential,Pack=1)]
    struct Blend { public byte Operation,Flags,Alpha,Format; }
    [DllImport("user32",SetLastError=true)] static extern bool UpdateLayeredWindow(nint hwnd,nint dc,ref Point pt,
        ref Size size,nint source,ref Point origin,uint color,ref Blend blend,uint flags);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint hdc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint hdc);
    [DllImport("gdi32")] static extern nint SelectObject(nint hdc,nint obj);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("user32")] static extern bool ShowWindow(nint hwnd,int cmd);
    [DllImport("user32",SetLastError=true)] static extern nint SetParent(nint hwnd,nint parent);
    [DllImport("user32")] static extern nint GetParent(nint hwnd);
    [DllImport("user32")] static extern bool SetWindowPos(nint hwnd,nint order,int x,int y,int w,int h,uint flags);

    public void Present(Bitmap image,Point pt)
    {
        if(host!=0 && GetParent(Handle)!=host)
        {
            SetParent(Handle,host);
            if(GetParent(Handle)!=host) throw new System.ComponentModel.Win32Exception();
        }
        var size=image.Size;
        var origin=Point.Empty;
        var blend=new Blend { Alpha=255,Format=1 };
        nint mem=CreateCompatibleDC(0);
        nint bmp=image.GetHbitmap(Color.FromArgb(0));
        nint previous=SelectObject(mem,bmp);
        try
        {
            if(!UpdateLayeredWindow(Handle,0,ref pt,ref size,mem,ref origin,0,ref blend,2))
                throw new System.ComponentModel.Win32Exception();
            if(host==0) SetWindowPos(Handle,-1,0,0,0,0,0x0013);
            ShowWindow(Handle,8);
        }
        finally
        {
            SelectObject(mem,previous);
            DeleteObject(bmp);
            DeleteDC(mem);
        }
    }
    public void Clear() { if(IsHandleCreated) ShowWindow(Handle,0); }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x21) {m.Result=3;return;} // MA_NOACTIVATE
        base.WndProc(ref m);
    }
}
