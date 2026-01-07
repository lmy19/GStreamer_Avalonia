using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Gst;
using Gst.App;
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MyRtspApp.Services
{
    public class GstPlayer : IDisposable
    {
        private bool _initialized;
        private Pipeline _pipeline;
        private AppSink _appSink;
        private WriteableBitmap _bitmap;
        private readonly Action<WriteableBitmap> _frameReadyCallback;
        private bool _isPlaying = false;

        // 防止 GC
        private NewSampleHandler _newSampleHandler;

        // [核心] 共享緩衝區與鎖
        private byte[] _sharedBuffer;
        private object _bufferLock = new object();
        private int _frameWidth;
        private int _frameHeight;
        private bool _hasNewFrame = false; // 標記是否有新畫面

        // [核心] UI 更新計時器
        private DispatcherTimer _renderTimer;

        public GstPlayer(Action<WriteableBitmap> frameReadyCallback)
        {
            _frameReadyCallback = frameReadyCallback;
        }

        public void Init()
        {
            if (_initialized) return;
            try
            {
                Gst.Application.Init();
                _initialized = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GStreamer] Init failed: {ex}");
            }
        }

        public void Play(string rtspUrl)
        {
            if (_isPlaying) return;
            Init();

            // Pipeline: 保持高性能設定
            // 修改您的 Pipeline 定義
            var pipelineStr = $@"
                                rtspsrc location={rtspUrl} protocols=tcp latency=0 ! 
                                rtph265depay ! 
                                h265parse ! 
                                avdec_h265 ! 
                                videoconvert ! 
                                video/x-raw,format=RGBA ! 
                                appsink name=mysink sync=false drop=true max-buffers=1
                            ";

            try { new Gst.App.AppSink("temp_sink").Dispose(); } catch { }

            try
            {
                _pipeline = (Pipeline)Gst.Parse.Launch(pipelineStr);

                var sinkElement = _pipeline.GetByName("mysink");
                _appSink = sinkElement as AppSink;

                if (_appSink != null)
                {
                    _appSink.EmitSignals = true;
                    _newSampleHandler = new NewSampleHandler(OnNewSample);
                    _appSink.NewSample += _newSampleHandler;
                }

                _pipeline.SetState(State.Playing);
                _isPlaying = true;

                // [啟動] 開始 UI 定時更新 (約 30 FPS)
                StartRenderTimer();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GStreamer] Launch Failed: {ex}");
            }
        }

        // 快取 Caps 指標，避免每幀都解析字串
        private IntPtr _lastCapsHandle = IntPtr.Zero;

        private void OnNewSample(object sender, GLib.SignalArgs args)
        {
            // 注意：GstSharp 的 NewSample 事件通常是用 SignalArgs
            // 如果您是用自定義 Delegate，請維持原樣
            var sink = sender as Gst.App.AppSink;
            if (sink == null) return;

            // PullSample 本身很快，可以先做
            using (var sample = sink.PullSample())
            {
                if (sample == null) return;

                // --- 優化 1: 減少 Caps 解析頻率 ---
                // 只有當 Caps 發生變化時，才重新解析寬高
                var caps = sample.Caps;
                if (caps.Handle != _lastCapsHandle)
                {
                    var structure = caps.GetStructure(0);
                    try
                    {
                        // 這裡只做必要的更新
                        int newW = (int)structure.GetValue("width").Val;
                        int newH = (int)structure.GetValue("height").Val;

                        // 簡單的防呆
                        if (newW > 0 && newH > 0)
                        {
                            _frameWidth = newW;
                            _frameHeight = newH;
                            _lastCapsHandle = caps.Handle;
                        }
                    }
                    catch
                    {
                        // 解析失敗就忽略這次，沿用舊的
                    }
                }

                using (var buffer = sample.Buffer)
                {
                    if (buffer == null) return;

                    Gst.MapInfo map;
                    if (buffer.Map(out map, Gst.MapFlags.Read))
                    {
                        try
                        {
                            int size = (int)map.Size;

                            // --- 優化 2: 非阻塞鎖定 (關鍵!) ---
                            // 嘗試獲取鎖，如果 UI 正在忙 (鎖被佔用)，直接放棄這一幀 (Drop)
                            // 這能確保 GStreamer 執行緒永遠不會被卡住
                            if (System.Threading.Monitor.TryEnter(_bufferLock))
                            {
                                try
                                {
                                    // 檢查並分配記憶體 (懶加載)
                                    if (_sharedBuffer == null || _sharedBuffer.Length < size)
                                    {
                                        // 建議直接分配稍大一點的空間，避免解析度微調時頻繁重分配
                                        _sharedBuffer = new byte[size];
                                    }

                                    // 複製資料 (Native -> Managed)
                                    Marshal.Copy(map.DataPtr, _sharedBuffer, 0, size);

                                    // 標記有新資料
                                    _hasNewFrame = true;
                                }
                                finally
                                {
                                    System.Threading.Monitor.Exit(_bufferLock);
                                }

                                // --- 優化 3: 通知 UI (Debounce) ---
                                // 這裡可以選擇性通知，如果你是用 Timer 輪詢 _hasNewFrame，這行可以省略
                                // 如果是用事件驅動，請確保不要 Flood UI Thread
                                // Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Render);
                            }
                            else
                            {
                                // 鎖定失敗：表示 UI 正在繪製上一幀。
                                // 策略：丟棄這一幀 (Drop Frame)。
                                // 對於即時串流 (RTSP) 來說，丟棄舊幀比卡住 Pipeline 更好。
                                // Console.WriteLine("Frame dropped due to UI lock contention.");
                            }
                        }
                        finally
                        {
                            buffer.Unmap(map);
                        }
                    }
                }
            }
        }

        // [消費者] UI 執行緒：定時檢查並繪製
        private void StartRenderTimer()
        {
            StopRenderTimer();

            // 使用 Avalonia 的 DispatcherTimer，保證在 UI 執行緒跑
            _renderTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (sender, e) =>
            {
                RenderFrame();
            });
            _renderTimer.Start();
        }

        private void StopRenderTimer()
        {
            if (_renderTimer != null)
            {
                _renderTimer.Stop();
                _renderTimer = null;
            }
        }

        private void RenderFrame()
        {
            // 1. 檢查是否有新資料
            bool needUpdate = false;
            int w = 0, h = 0;

            lock (_bufferLock)
            {
                if (_hasNewFrame)
                {
                    needUpdate = true;
                    w = _frameWidth;
                    h = _frameHeight;
                    // 注意：這裡不複製資料，只讀取狀態，把鎖的時間降到最低
                }
            }

            if (!needUpdate) return;

            try
            {
                // 2. 準備 Bitmap
                if (_bitmap == null || _bitmap.PixelSize.Width != w || _bitmap.PixelSize.Height != h)
                {
                    _bitmap?.Dispose();
                    _bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Opaque);
                }

                // 3. 再次鎖定並複製資料 (Managed -> UI Bitmap)
                using (var fb = _bitmap.Lock())
                {
                    lock (_bufferLock)
                    {
                        if (_sharedBuffer != null)
                        {
                            Marshal.Copy(_sharedBuffer, 0, fb.Address, _sharedBuffer.Length);
                            _hasNewFrame = false; // 重置標記，避免重複繪製同一幀
                        }
                    }
                }

                // 4. 通知 View 更新
                _frameReadyCallback?.Invoke(_bitmap);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UI Render Error] {ex.Message}");
            }
        }

        public void Stop()
        {
            StopRenderTimer(); // 停止 UI 更新

            if (_pipeline != null)
            {
                if (_appSink != null && _newSampleHandler != null)
                {
                    _appSink.NewSample -= _newSampleHandler;
                    _newSampleHandler = null;
                }

                _pipeline.SetState(State.Null);
                _pipeline.Dispose();
                _pipeline = null;
            }
            _isPlaying = false;
            _sharedBuffer = null;
        }

        public void Dispose()
        {
            Stop();
            _bitmap?.Dispose();
        }
    }
}