using System.Runtime.InteropServices;

namespace ShiftBridge.Platform.Windows.Input;

/// <summary>
/// Lecture d'un message WM_INPUT, une seule fois pour tous les lecteurs. Le tampon est réutilisé (fil de la fenêtre, un seul
/// appelant) : un joystick peut envoyer 1000 rapports par seconde, soit autant d'allocations et d'appels natifs évités.
/// </summary>
internal sealed class RawInputReader : IDisposable
{
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Native.RAWINPUTHEADER>();
    private nint _buffer;
    private uint _capacity;

    /// <summary>Vrai si le message est un rapport HID ; <paramref name="buffer"/> reste valable jusqu'à l'appel suivant.</summary>
    public bool TryReadHid(nint lParam, out nint device, out nint buffer, out uint size)
    {
        device = 0; buffer = 0; size = 0;
        if (Native.GetRawInputData(lParam, Native.RID_INPUT, 0, ref size, HeaderSize) != 0 || size == 0) return false;
        if (size > _capacity)
        {
            if (_buffer != 0) Marshal.FreeHGlobal(_buffer);
            _buffer = Marshal.AllocHGlobal((int)size);
            _capacity = size;
        }
        if (Native.GetRawInputData(lParam, Native.RID_INPUT, _buffer, ref size, HeaderSize) == uint.MaxValue) return false;
        var header = Marshal.PtrToStructure<Native.RAWINPUTHEADER>(_buffer);
        if (header.Type != Native.RIM_TYPEHID) return false;
        device = header.Device; buffer = _buffer;
        return true;
    }

    public void Dispose()
    {
        if (_buffer != 0) { Marshal.FreeHGlobal(_buffer); _buffer = 0; _capacity = 0; }
    }
}
