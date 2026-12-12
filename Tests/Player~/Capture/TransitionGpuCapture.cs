using System;
using System.Runtime.InteropServices;

namespace RiseOn.Transitions.Tests {
    /// <summary>RenderDoc's public application API, version 1.6.0.<br/>Only the evidence driver calls this; no Unity internals or desktop capture are involved.</summary>
    internal static class TransitionGpuCapture {
        private static IntPtr api;
        internal static void Initialize() {
            var module = GetModuleHandle("renderdoc.dll");
            if (module == IntPtr.Zero) throw new InvalidOperationException("Launch the capture driver through renderdoccmd on hiddendesk.");
            var getApi = Marshal.GetDelegateForFunctionPointer<GetApi>(GetProcAddress(module, "RENDERDOC_GetAPI"));
            if (getApi(10600, out api) is not 1) throw new InvalidOperationException("RenderDoc application API 1.6.0 unavailable.");
            Marshal.GetDelegateForFunctionPointer<MaskOverlay>(Marshal.ReadIntPtr(api, 8 * IntPtr.Size))(0, 0);

            [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode, ExactSpelling = true)]
            static extern IntPtr GetModuleHandle(string name);
            [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi, ExactSpelling = true)]
            static extern IntPtr GetProcAddress(IntPtr module, string name);
        }
        internal static void Begin(string path) {
            Marshal.GetDelegateForFunctionPointer<SetPath>(Marshal.ReadIntPtr(api, 11 * IntPtr.Size))(path);
            Marshal.GetDelegateForFunctionPointer<Start>(Marshal.ReadIntPtr(api, 19 * IntPtr.Size))(IntPtr.Zero, IntPtr.Zero);
        }
        internal static bool End() => Marshal.GetDelegateForFunctionPointer<EndCapture>(Marshal.ReadIntPtr(api, 21 * IntPtr.Size))(IntPtr.Zero, IntPtr.Zero) is 1;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetApi(int version, out IntPtr table);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetPath([MarshalAs(UnmanagedType.LPStr)] string path);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void MaskOverlay(uint andMask, uint orMask);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Start(IntPtr device, IntPtr window);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint EndCapture(IntPtr device, IntPtr window);
    }
}