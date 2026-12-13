using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.App.Diagnostics;
using AppBar.Core.Config;
using AppBar.Core.Items;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Shell;

namespace AppBar.App.Shell;

/// <summary>
/// Cel przeciągania na oknie paska. Ręczny obiekt COM (CsWin32 bez marshalingu): vtable IDropTarget w pamięci
/// natywnej. Przyjmuje wszystko, co powłoka umie zamienić na elementy (CF_HDROP, CFSTR_SHELLIDLIST z menu Start).
/// </summary>
internal sealed unsafe class DropTarget : IDisposable
{
    private static readonly Guid IidUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IidDropTarget = new("00000122-0000-0000-C000-000000000046");
    private const uint DropEffectNone = 0, DropEffectCopy = 1, DropEffectLink = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeObject
    {
        public void** Vtbl;
        public int Refs;
    }

    private static DropTarget? current;
    private readonly HWND hwnd;
    private readonly Func<int> iconPx;
    private NativeObject* obj;
    private void** vtbl;
    private bool accept;

    /// <summary>Przeciąganie nad paskiem zaczęło się (true) albo skończyło (false).</summary>
    public event Action<bool>? DraggingChanged;

    /// <summary>Ruch przeciąganych (przyjmowanych) pozycji nad paskiem – punkt na ekranie.</summary>
    public event Action<Point>? DragMoved;

    /// <summary>Upuszczone pozycje (już sprawdzone) i punkt upuszczenia na ekranie.</summary>
    public event Action<IReadOnlyList<BarItem>, Point>? Dropped;

    public DropTarget(HWND window, Func<int> iconPixelSize)
    {
        hwnd = window;
        iconPx = iconPixelSize;
        current = this;

        vtbl = (void**)NativeMemory.Alloc((nuint)(7 * sizeof(void*)));
        vtbl[0] = (delegate* unmanaged[Stdcall]<NativeObject*, Guid*, void**, int>)&QueryInterface;
        vtbl[1] = (delegate* unmanaged[Stdcall]<NativeObject*, uint>)&AddRef;
        vtbl[2] = (delegate* unmanaged[Stdcall]<NativeObject*, uint>)&Release;
        vtbl[3] = (delegate* unmanaged[Stdcall]<NativeObject*, IDataObject*, uint, POINTL, uint*, int>)&DragEnter;
        vtbl[4] = (delegate* unmanaged[Stdcall]<NativeObject*, uint, POINTL, uint*, int>)&DragOver;
        vtbl[5] = (delegate* unmanaged[Stdcall]<NativeObject*, int>)&DragLeave;
        vtbl[6] = (delegate* unmanaged[Stdcall]<NativeObject*, IDataObject*, uint, POINTL, uint*, int>)&Drop;

        obj = (NativeObject*)NativeMemory.Alloc((nuint)sizeof(NativeObject));
        obj->Vtbl = vtbl;
        obj->Refs = 1;

        var hr = PInvoke.RegisterDragDrop(hwnd, (IDropTarget*)obj);
        if (hr.Failed) Log.Error($"RegisterDragDrop: 0x{hr.Value:X8}");
    }

    // ---------- IUnknown ----------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int QueryInterface(NativeObject* self, Guid* riid, void** ppv)
    {
        if (*riid == IidUnknown || *riid == IidDropTarget)
        {
            *ppv = self;
            Interlocked.Increment(ref self->Refs);
            return 0;
        }
        *ppv = null;
        return unchecked((int)0x80004002); // E_NOINTERFACE
    }

    // obiekt żyje do Dispose (zwalnia go nasz kod po RevokeDragDrop), więc licznik tylko dla porządku
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint AddRef(NativeObject* self) => (uint)Interlocked.Increment(ref self->Refs);

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint Release(NativeObject* self) => (uint)Math.Max(0, Interlocked.Decrement(ref self->Refs));

    // ---------- IDropTarget ----------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DragEnter(NativeObject* self, IDataObject* data, uint keys, POINTL pt, uint* effect)
    {
        try
        {
            var t = current;
            if (t == null) { *effect = DropEffectNone; return 0; }
            t.accept = CountAcceptable(data) > 0;
            *effect = t.accept ? Pick(*effect) : DropEffectNone;
            t.DraggingChanged?.Invoke(true);
            if (t.accept) t.DragMoved?.Invoke(new Point(pt.x, pt.y));
        }
        catch (Exception ex)
        {
            Log.Error("DragEnter", ex);
            *effect = DropEffectNone;
        }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DragOver(NativeObject* self, uint keys, POINTL pt, uint* effect)
    {
        try
        {
            var t = current;
            *effect = t is { accept: true } ? Pick(*effect) : DropEffectNone;
            if (t is { accept: true }) t.DragMoved?.Invoke(new Point(pt.x, pt.y));
        }
        catch (Exception ex)
        {
            Log.Error("DragOver", ex);
            *effect = DropEffectNone;
        }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DragLeave(NativeObject* self)
    {
        try
        {
            current?.DraggingChanged?.Invoke(false);
        }
        catch (Exception ex)
        {
            Log.Error("DragLeave", ex);
        }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Drop(NativeObject* self, IDataObject* data, uint keys, POINTL pt, uint* effect)
    {
        var t = current;
        try
        {
            if (t == null || !t.accept) { *effect = DropEffectNone; return 0; }
            var items = CreateItems(data, t.iconPx());
            *effect = items.Count > 0 ? Pick(*effect) : DropEffectNone;
            if (items.Count > 0) t.Dropped?.Invoke(items, new Point(pt.x, pt.y));
        }
        catch (Exception ex)
        {
            Log.Error("Drop", ex);
            *effect = DropEffectNone;
        }
        finally
        {
            t?.DraggingChanged?.Invoke(false);
        }
        return 0;
    }

    /// <summary>Skrót (LINK), a gdy źródło go nie pozwala – kopia; pliku i tak nie ruszamy.</summary>
    private static uint Pick(uint allowed) =>
        (allowed & DropEffectLink) != 0 ? DropEffectLink : (allowed & DropEffectCopy) != 0 ? DropEffectCopy : DropEffectNone;

    // ---------- elementy z danych ----------

    private static int CountAcceptable(IDataObject* data)
    {
        int n = 0;
        ForEachItem(data, si =>
        {
            string? name = ItemFactory.DisplayName(si, SIGDN.SIGDN_DESKTOPABSOLUTEPARSING);
            if (name == null) return;
            SFGAO_FLAGS attrs = 0;
            try { si->GetAttributes(SFGAO_FLAGS.SFGAO_FOLDER | SFGAO_FLAGS.SFGAO_STREAM, &attrs); } catch (COMException) { }
            bool folder = (attrs & SFGAO_FLAGS.SFGAO_FOLDER) != 0 && (attrs & SFGAO_FLAGS.SFGAO_STREAM) == 0;
            // skrót .lnk do folderu i aplikacje z menu Start (::{4234D49B…}) przechodzą jako programy/foldery w ItemFactory
            if (ItemClassifier.Classify(name, folder) != null || name.StartsWith("::{", StringComparison.Ordinal)) n++;
        });
        return n;
    }

    private static List<BarItem> CreateItems(IDataObject* data, int iconPixelSize)
    {
        var list = new List<BarItem>();
        ForEachItem(data, si =>
        {
            if (ItemFactory.Create(si, iconPixelSize) is { } item) list.Add(item);
        });
        return list;
    }

    private delegate void ItemAction(IShellItem* item);

    private static void ForEachItem(IDataObject* data, ItemAction each)
    {
        IShellItemArray* arr = null;
        try
        {
            var iid = typeof(IShellItemArray).GUID;
            if (PInvoke.SHCreateShellItemArrayFromDataObject(data, &iid, (void**)&arr).Failed) return;
            uint count;
            arr->GetCount(&count);
            for (uint i = 0; i < count; i++)
            {
                IShellItem* si = null;
                try
                {
                    arr->GetItemAt(i, &si);
                    each(si);
                }
                catch (COMException)
                {
                }
                finally
                {
                    if (si != null) si->Release();
                }
            }
        }
        catch (COMException)
        {
            // np. adres z przeglądarki – nie ma elementów powłoki
        }
        finally
        {
            if (arr != null) arr->Release();
        }
    }

    public void Dispose()
    {
        if (obj == null) return;
        PInvoke.RevokeDragDrop(hwnd);
        NativeMemory.Free(obj);
        NativeMemory.Free(vtbl);
        obj = null;
        vtbl = null;
        if (current == this) current = null;
    }
}
