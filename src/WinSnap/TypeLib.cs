using System;
using System.IO;
using System.Reflection;

namespace WinSnap
{
    // Per-user registration of the type library that lets COM marshal ISnapServiceProvider (Windows
    // ships no proxy for it). The library is a Win32 resource of WinSnap.dll (TYPELIB 1 = 32-bit,
    // 2 = 64-bit; tlb/winsnap.res), registered as "<dll path>\N". Where the image carries no such
    // resource, the .tlb is written beside the DLL (from the managed copy) and that file is registered.
    // Nothing is written for an interface that already has a proxy registered by someone else.
    internal static unsafe class TypeLib
    {
        internal const string LibId = "{07df6997-9d4b-4a7a-a032-0c9b96abcb18}";
        internal const string SnapServiceProviderIid = "{f5bca281-598d-4411-a252-74a25d86fc95}";
        private const string PsoaInterface = "{00020424-0000-0000-C000-000000000046}"; // the type-library marshaler

        internal static string InterfaceKey => @"Software\Classes\Interface\" + SnapServiceProviderIid;
        internal static string TypeLibKey => @"Software\Classes\TypeLib\" + LibId;
        internal static string Platform => IntPtr.Size == 8 ? "win64" : "win32";
        internal static int ResourceId => IntPtr.Size == 8 ? 2 : 1;

        private static string Read(IntPtr root, string sub, string value)
        {
            char* buf = stackalloc char[1024];
            uint len = 2048, kind;
            int rc;
            fixed (char* s = sub)
            fixed (char* v = value)
                rc = Native.RegGetValueW(root, s, v, Native.RRF_RT_REG_SZ, &kind, buf, &len);
            return rc == 0 ? new string(buf, 0, Math.Max(0, (int)len / 2 - 1)) : null;
        }

        private static int Write(string sub, string value, string data)
        {
            fixed (char* s = sub)
            fixed (char* v = value)
            fixed (char* d = data)
                return Native.RegSetKeyValueW(Native.HKEY_CURRENT_USER, s, v, Native.REG_SZ, d, (uint)(data.Length + 1) * 2);
        }

        /// <summary>Full path of the image this code runs in (the native DLL under NativeAOT, WinSnap.dll otherwise).</summary>
        internal static string ModulePath()
        {
#if WINSNAP_EXPORTS
            // Under NativeAOT the code lives in the native DLL: find it from one of its own exports.
            IntPtr module;
            // Under the JIT the export address is a runtime stub: the assembly's path below is the one.
            if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported) goto managed;
            IntPtr address = (IntPtr)(delegate* unmanaged[Cdecl]<uint>)&Exports.ws_version;
            if (Native.GetModuleHandleExW(Native.GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | Native.GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, address, &module) != 0)
            {
                char* buf = stackalloc char[32768];
                uint n = Native.GetModuleFileNameW(module, buf, 32768);
                if (n > 0 && n < 32768) return new string(buf, 0, (int)n);
            }
            return null;
        managed:
#endif
#pragma warning disable IL3000 // JIT path only: under NativeAOT the module path above is returned
            string location = typeof(TypeLib).Assembly.Location;
#pragma warning restore IL3000
            return string.IsNullOrEmpty(location) ? null : location;
        }

        private static bool HasTypeLibResource(string path, int id)
        {
            IntPtr image;
            fixed (char* p = path) image = Native.LoadLibraryExW(p, IntPtr.Zero, Native.LOAD_LIBRARY_AS_DATAFILE);
            if (image == IntPtr.Zero) return false;
            try
            {
                fixed (char* t = "TYPELIB") return Native.FindResourceW(image, (IntPtr)id, t) != IntPtr.Zero;
            }
            finally { Native.FreeLibrary(image); }
        }

        /// <summary>The path to register: "&lt;dll&gt;\N", or a .tlb written beside the DLL.</summary>
        private static string TypeLibPath(string dll, out string error)
        {
            error = null;
            if (HasTypeLibResource(dll, ResourceId)) return dll + "\\" + ResourceId;
            string name = IntPtr.Size == 8 ? "winsnap64.tlb" : "winsnap32.tlb";
            string file = Path.Combine(Path.GetDirectoryName(dll), name);
            try
            {
                if (!File.Exists(file))
                    using (Stream s = typeof(TypeLib).Assembly.GetManifestResourceStream(name))
                    using (FileStream f = File.Create(file))
                        s.CopyTo(f);
                return file;
            }
            catch (Exception ex)
            {
                error = "no TYPELIB resource in " + dll + " and writing " + file + " failed: " + ex.Message;
                return null;
            }
        }

        /// <summary>Makes sure ISnapServiceProvider can be marshaled for this process. 0 = ok; else a Win32 error code (<paramref name="what"/> says where).</summary>
        internal static int EnsureRegistered(out string what)
        {
            what = null;
            string ours = Read(Native.HKEY_CURRENT_USER, InterfaceKey + @"\TypeLib", null);
            string anyProxy = Read(Native.HKEY_CLASSES_ROOT, @"Interface\" + SnapServiceProviderIid + @"\ProxyStubClsid32", null);
            bool isOurs = ours != null && ours.Equals(LibId, StringComparison.OrdinalIgnoreCase);
            if (anyProxy != null && !isOurs) return 0; // someone else's proxy: left alone
            string dll = ModulePath();
            if (dll == null) { what = "the path of WinSnap's own image is unknown"; return 2; }
            string platformKey = TypeLibKey + @"\1.0\0\" + Platform;
            string current = Read(Native.HKEY_CURRENT_USER, platformKey, null);
            if (anyProxy != null && current != null && current.StartsWith(dll, StringComparison.OrdinalIgnoreCase)
                && (current.Length == dll.Length + 2 || File.Exists(current))) return 0;
            string tlb = TypeLibPath(dll, out string error);
            if (tlb == null) { what = error; return 2; }
            string[,] steps =
            {
                { InterfaceKey, null, "ISnapServiceProvider" },
                { InterfaceKey + @"\ProxyStubClsid32", null, PsoaInterface },
                { InterfaceKey + @"\TypeLib", null, LibId },
                { InterfaceKey + @"\TypeLib", "Version", "1.0" },
                { TypeLibKey + @"\1.0", null, "WinSnapLib" },
                { platformKey, null, tlb },
                { TypeLibKey + @"\1.0\FLAGS", null, "0" },
                { TypeLibKey + @"\1.0\HELPDIR", null, "" },
            };
            for (int i = 0; i < steps.GetLength(0); i++)
            {
                int rc = Write(steps[i, 0], steps[i, 1], steps[i, 2]);
                if (rc != 0) { what = @"RegSetKeyValueW HKCU\" + steps[i, 0]; return rc; }
            }
            return 0;
        }

        /// <summary>Removes our per-user entries (only if they are ours). True when something was removed.</summary>
        internal static bool Unregister()
        {
            string ours = Read(Native.HKEY_CURRENT_USER, InterfaceKey + @"\TypeLib", null);
            bool removed = false;
            if (ours != null && ours.Equals(LibId, StringComparison.OrdinalIgnoreCase))
                fixed (char* k = InterfaceKey) removed |= Native.RegDeleteTreeW(Native.HKEY_CURRENT_USER, k) == 0;
            fixed (char* k = TypeLibKey) removed |= Native.RegDeleteTreeW(Native.HKEY_CURRENT_USER, k) == 0;
            return removed;
        }
    }
}
