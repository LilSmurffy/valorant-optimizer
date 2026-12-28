# Counts the open handles of a program by kind. Reads only. The number of events goes up and down by hundreds while pages change, and hides everything else
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices;
public static class HandleKinds {
  [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr data, int size, out int needed);
  [DllImport("ntdll.dll")] static extern int NtQueryObject(IntPtr h, int kind, IntPtr data, int size, out int needed);
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
  [DllImport("kernel32.dll")] static extern bool DuplicateHandle(IntPtr from, IntPtr h, IntPtr to, out IntPtr copy, int access, bool inherit, int options);
  [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  static readonly Dictionary<int, string> Names = new Dictionary<int, string>();
  public static Dictionary<string, int> Count(int id) {
    int size = 1 << 22, needed; IntPtr data = Marshal.AllocHGlobal(size);
    while (NtQuerySystemInformation(64, data, size, out needed) != 0) { Marshal.FreeHGlobal(data); size *= 2; if (size > 1 << 28) throw new InvalidOperationException("Windows does not list the handles."); data = Marshal.AllocHGlobal(size); }
    var kinds = new Dictionary<int, int>(); IntPtr process = OpenProcess(0x40, false, id); long count = Marshal.ReadIntPtr(data).ToInt64();
    for (long i = 0; i < count; i++) {
      IntPtr e = new IntPtr(data.ToInt64() + 16 + i * 40); if (Marshal.ReadIntPtr(e, 8).ToInt64() != id) continue;
      int kind = (ushort)Marshal.ReadInt16(e, 30); int n; kinds.TryGetValue(kind, out n); kinds[kind] = n + 1;
      if (Names.ContainsKey(kind)) continue; IntPtr copy;
      if (!DuplicateHandle(process, Marshal.ReadIntPtr(e, 16), GetCurrentProcess(), out copy, 0, false, 2)) continue;
      IntPtr info = Marshal.AllocHGlobal(4096); if (NtQueryObject(copy, 2, info, 4096, out needed) == 0) Names[kind] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(info, 8), Marshal.ReadInt16(info) / 2);
      Marshal.FreeHGlobal(info); CloseHandle(copy);
    }
    CloseHandle(process); Marshal.FreeHGlobal(data);
    return kinds.ToDictionary(k => Names.ContainsKey(k.Key) ? Names[k.Key] : "kind " + k.Key, k => k.Value);
  }
}
'@
