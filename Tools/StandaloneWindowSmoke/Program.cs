using System.Runtime.InteropServices;

internal static class Program
{
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);

    private static void Main()
    {
        var app = new Tf2Application();
        app.Create("smoke.qst", false, false);
        var core = d2dCoreModule.gD2DE;
        core.SoundOn = false;
        core.LogFileName = Path.Combine(Path.GetTempPath(), $"FireURQ-{Environment.ProcessId}.log");
        IntPtr window = IntPtr.Zero;
        bool direct3dMissing = false;
        try
        {
            if (app.QuestFileName != "smoke.qst" || core.ScreenWidth != 800)
                throw new InvalidOperationException("Unexpected application configuration.");

            NativeLibrary.SetDllImportResolver(typeof(Tf2Application).Assembly, (name, assembly, searchPath) =>
            {
                if (!name.Equals("d3d8.dll", StringComparison.OrdinalIgnoreCase))
                    return IntPtr.Zero;

                window = core.WHandle;
                if (!IsWindow(window) || !IsWindowVisible(window))
                    throw new InvalidOperationException("The game window was not visible at graphics startup.");
                Console.WriteLine($"Visible FireURQ HWND {window} ({RuntimeInformation.ProcessArchitecture}).");
                direct3dMissing = !NativeLibrary.TryLoad(name, assembly, searchPath, out var library);
                return library;
            });

            if (core.System_Start())
            {
                if (!core.Gfx_BeginScene(null))
                    throw new InvalidOperationException("Could not begin the first frame.");
                core.Gfx_Clear(0xff000000);
                core.Gfx_EndScene();
                Console.WriteLine("Submitted a Direct3D frame.");
                core.System_Shutdown();
            }
            else if (direct3dMissing)
                Console.WriteLine("Direct3D 8 unavailable. Verified startup failure and window cleanup.");
            else
                throw new InvalidOperationException("Engine startup failed.");
            if (window == IntPtr.Zero || IsWindow(window))
                throw new InvalidOperationException("Window lifecycle check failed.");
        }
        finally
        {
            if (core.WHandle != IntPtr.Zero)
                core.System_Shutdown();
            if (File.Exists(core.LogFileName))
                Console.WriteLine(File.ReadAllText(core.LogFileName));
            app.Destroy();
        }
    }
}
