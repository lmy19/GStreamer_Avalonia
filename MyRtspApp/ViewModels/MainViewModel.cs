using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media.Imaging;
using MyRtspApp.Services;

namespace MyRtspApp.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private GstPlayer _player;

        [ObservableProperty]
        private WriteableBitmap _videoFrame;

        [ObservableProperty]
        private string _rtspUrl = "rtsp://192.168.1.18:554/eo";

        public MainViewModel()
        {
            // 初始化播放器，並綁定回調
            _player = new GstPlayer((frame) => 
            {
                // 觸發 UI 更新
                VideoFrame = frame;
                OnPropertyChanged(nameof(VideoFrame)); // 強制通知
            });
        }

        [RelayCommand]
        private void Play()
        {
            _player.Play(RtspUrl);
        }

        [RelayCommand]
        private void Stop()
        {
            _player.Stop();
        }
    }
}

