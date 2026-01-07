using Android.App;
using Android.Content.PM;
using Android.OS;
using Avalonia;
using Avalonia.Android;
using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MyRtspApp.Android;

[Activity(
    Label = "MyRtspApp.Android",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        return base.CustomizeAppBuilder(builder)
            .WithInterFont();
    }

    protected override void OnCreate(Bundle savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        try
        {
            InitializeGStreamerRaw();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[GStreamer] Fatal Init Error: {ex}");
        }
    }

    // [核心邏輯] 攔截並轉址 DLL 請求
    private static IntPtr GstImportResolver(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {

        if (libraryName == "glib-2.0-0.dll") return NativeLibrary.Load("glib-2.0", assembly, searchPath);
        if (libraryName == "gobject-2.0-0.dll") return NativeLibrary.Load("gobject-2.0", assembly, searchPath);
        if (libraryName == "gio-2.0-0.dll") return NativeLibrary.Load("gio-2.0", assembly, searchPath);

        if (libraryName == "gstreamer-1.0-0.dll") return NativeLibrary.Load("gstreamer-1.0", assembly, searchPath);

        if (libraryName == "gstbase-1.0-0.dll") return NativeLibrary.Load("gstbase-1.0", assembly, searchPath);
        if (libraryName == "gstapp-1.0-0.dll") return NativeLibrary.Load("gstapp-1.0", assembly, searchPath);

        if (libraryName == "gstvideo-1.0-0.dll") return NativeLibrary.Load("gstvideo-1.0", assembly, searchPath);
        if (libraryName == "gstaudio-1.0-0.dll") return NativeLibrary.Load("gstaudio-1.0", assembly, searchPath);
        if (libraryName == "gsttag-1.0-0.dll") return NativeLibrary.Load("gsttag-1.0", assembly, searchPath);
        if (libraryName == "gstpbutils-1.0-0.dll") return NativeLibrary.Load("gstpbutils-1.0", assembly, searchPath);

        if (libraryName == "gstcontroller-1.0-0.dll") return NativeLibrary.Load("gstcontroller-1.0", assembly, searchPath);
        if (libraryName == "gstnet-1.0-0.dll") return NativeLibrary.Load("gstnet-1.0", assembly, searchPath);

        if (libraryName == "gstrtsp-1.0-0.dll") return NativeLibrary.Load("gstrtsp-1.0", assembly, searchPath);
        if (libraryName == "gstrtp-1.0-0.dll") return NativeLibrary.Load("gstrtp-1.0", assembly, searchPath);
        if (libraryName == "gstsdp-1.0-0.dll") return NativeLibrary.Load("gstsdp-1.0", assembly, searchPath);
        if (libraryName == "gstwebrtc-1.0-0.dll") return NativeLibrary.Load("gstwebrtc-1.0", assembly, searchPath);

        if (libraryName == "gstrtspserver-1.0-0.dll") return NativeLibrary.Load("gstrtspserver-1.0", assembly, searchPath);

        if (libraryName == "gstallocators-1.0-0.dll") return NativeLibrary.Load("gstallocators-1.0", assembly, searchPath);
        if (libraryName == "gstriff-1.0-0.dll") return NativeLibrary.Load("gstriff-1.0", assembly, searchPath);
        if (libraryName == "gstfft-1.0-0.dll") return NativeLibrary.Load("gstfft-1.0", assembly, searchPath);

        // 其他庫若沒特別處理，使用預設載入行為
        return IntPtr.Zero;
    }

    private void InitializeGStreamerRaw()
    {
        // 1. 環境設定
        string libPath = ApplicationInfo.NativeLibraryDir;
        string cachePath = CacheDir.AbsolutePath;
        string registryPath = System.IO.Path.Combine(cachePath, "registry.bin");

        // 刪除舊快取，避免干擾
        if (System.IO.File.Exists(registryPath)) try { System.IO.File.Delete(registryPath); } catch { }

        System.Environment.SetEnvironmentVariable("GST_PLUGIN_SYSTEM_PATH", libPath);
        System.Environment.SetEnvironmentVariable("GST_PLUGIN_PATH", libPath);
        System.Environment.SetEnvironmentVariable("GST_REGISTRY", registryPath);

        NativeLibrary.SetDllImportResolver(typeof(Gst.Application).Assembly, GstImportResolver);

        try
        {
            // ==========================================
            // 階段一：載入「底層依賴庫」 (使用 NativeLibrary.Load)
            // ==========================================
            LoadLibrary("libc++_shared.so");
            LoadLibrary("liborc-0.4.so");       // [重要] videoconvert 依賴它

            // GLib 基礎
            LoadLibrary("libglib-2.0.so");
            LoadLibrary("libgmodule-2.0.so");
            LoadLibrary("libgobject-2.0.so");
            LoadLibrary("libgio-2.0.so");

            // GStreamer 核心
            LoadLibrary("libgstreamer-1.0.so");
            LoadLibrary("libgstbase-1.0.so");
            LoadLibrary("libgstrtspserver-1.0.so"); // <--- [FIX] 請確保加入這行
            LoadLibrary("libgsttag-1.0.so");        // <--- 這次崩潰的主因，請確保加入
            LoadLibrary("libgstallocators-1.0.so"); // <--- 強烈建議一併加入
            LoadLibrary("libgstapp-1.0.so");
            LoadLibrary("libgstvideo-1.0.so"); // 影像基礎
            LoadLibrary("libgstaudio-1.0.so"); // 音訊基礎
            LoadLibrary("libgstcontroller-1.0.so");
            LoadLibrary("libgstnet-1.0.so");   // 網路基礎
            LoadLibrary("libgstpbutils-1.0.so");
            LoadLibrary("libgstpbutils-1.0.so");
            LoadLibrary("libgstcontroller-1.0.so");

            // RTSP 必要依賴 (注意：這也是庫，不是插件)
            LoadLibrary("libgstsdp-1.0.so");   // SDP 協議庫
            LoadLibrary("libgstrtp-1.0.so");   // RTP 協議庫 (這是 Library)

            try
            {
                System.Diagnostics.Debug.WriteLine("=== 嘗試載入 gstvideoconvert ===");
                // 注意：在 Java 裡載入 libgstvideoconvert.so 要寫成 "gstvideoconvert"
                Java.Lang.JavaSystem.LoadLibrary("gstvideoconvertscale");
                System.Diagnostics.Debug.WriteLine("=== gstvideoconvert 載入成功！ ===");
            }
            catch (Java.Lang.UnsatisfiedLinkError e)
            {
                // [這裡會顯示真正的死因] 或是直接忽略，因為新版通常用 videoconvertscale
                System.Diagnostics.Debug.WriteLine($"!!! [VIDEOCONVERT LINK] !!! {e.Message}");
            }

        }
        catch (System.Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Libs Load Error] {e.Message}");
        }

        // ==========================================
        // 階段二：初始化 GStreamer
        // ==========================================
        System.Diagnostics.Debug.WriteLine("[GStreamer] Initializing...");
        Gst.Application.Init();

        // ==========================================
        // 階段三：手動註冊「功能插件」 (使用 Gst.Plugin.LoadFile)
        // ==========================================
        try
        {
            // 1. 核心元件
            RegisterPlugin(libPath, "libgstcoreelements.so");

            // 2. RTSP 相關
            RegisterPlugin(libPath, "libgstudp.so");
            RegisterPlugin(libPath, "libgstrtpmanager.so");
            RegisterPlugin(libPath, "libgstrtsp.so");

            // [FIX] 這是關鍵！RTP 插件包含 rtph264depay, rtph265depay
            // 注意：檔名通常是 libgstrtp.so (沒有 -1.0，因為這是 Plugin)
            // 如果你的檔案名有 -1.0，請改為 "libgstrtp-1.0.so"，但通常 Plugin 不帶版號
            RegisterPlugin(libPath, "libgstrtp.so");

            // 3. 應用程式介接
            RegisterPlugin(libPath, "libgstapp.so");

            // 4. 解碼與處理
            RegisterPlugin(libPath, "libgstvideoparsersbad.so"); // h265parse
            RegisterPlugin(libPath, "libgstlibav.so");           // avdec_h265

            // 5. 格式轉換
            RegisterPlugin(libPath, "libgstvideoconvertscale.so");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Plugin Reg Error] {ex}");
        }

        // ==========================================
        // 階段四：診斷 (列出所有可用元件)
        // ==========================================
        CheckElementExists("rtspsrc");
        CheckElementExists("videoconvert");
        CheckElementExists("avdec_h265");

        // [CHECK] 這次應該要成功看到這個元件
        CheckElementExists("rtph265depay");
    }

    /// <summary>
    /// 檢查 GStreamer 元件是否存在於目前的註冊表中
    /// </summary>
    private void CheckElementExists(string elementName)
    {
        var factory = Gst.ElementFactory.Find(elementName);

        if (factory != null)
        {
            System.Diagnostics.Debug.WriteLine($"[GStreamer CHECK] ✅ '{elementName}' is READY (Found in {factory.PluginName})");
        }
        else
        {
            System.Diagnostics.Debug.WriteLine($"[GStreamer CHECK] ❌ '{elementName}' is MISSING!");
        }
    }

    private void LoadLibrary(string fileName)
    {
        try { NativeLibrary.Load(fileName); }
        catch { /* 忽略 */ }
    }

    private void RegisterPlugin(string libPath, string fileName)
    {
        string fullPath = System.IO.Path.Combine(libPath, fileName);
        try
        {
            var plugin = Gst.Plugin.LoadFile(fullPath);
            System.Diagnostics.Debug.WriteLine($"[Plugin Reg OK] {fileName}");
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Plugin Reg FAIL] {fileName}: {ex.Message}");
            try { Gst.Plugin.LoadFile(fileName); } catch { }
        }
    }
}