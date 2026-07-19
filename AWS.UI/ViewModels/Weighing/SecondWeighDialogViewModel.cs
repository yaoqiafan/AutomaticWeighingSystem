using AWS.Core.Entities;
using AWS.Core.Interfaces;
using Prism.Commands;
using Prism.Mvvm;
using System.IO;
using System.Windows.Threading;

namespace AWS.UI.ViewModels.Weighing;

public class SecondWeighDialogViewModel : BindableBase
{
    private readonly ISerialPortService _serial;
    private readonly ICameraService _camera;
    private readonly IImageStorageService _imageStorage;
    private readonly int _captureChannel;
    private readonly Func<long, double, double?, string?, Task> _archiveFunc;
    private readonly Dispatcher _dispatcher;
    private readonly ILogService _log;

    public WeighingQueue QueueItem { get; }

    // ── 实时重量 ────────────────────────────────────────────
    private double _currentWeight;
    public double CurrentWeight
    {
        get => _currentWeight;
        private set => SetProperty(ref _currentWeight, value);
    }

    private bool _isStable;
    public bool IsStable
    {
        get => _isStable;
        private set { SetProperty(ref _isStable, value); CaptureCommand.RaiseCanExecuteChanged(); }
    }

    // ── 二次采集 ────────────────────────────────────────────
    private double? _capturedSecondWeight;
    public double? CapturedSecondWeight
    {
        get => _capturedSecondWeight;
        private set
        {
            SetProperty(ref _capturedSecondWeight, value);
            RaisePropertyChanged(nameof(HasCapturedWeight));
            CalculateWeights();
            ConfirmCommand.RaiseCanExecuteChanged();
        }
    }
    public bool HasCapturedWeight => _capturedSecondWeight.HasValue;

    // ── 计算结果 ────────────────────────────────────────────
    private double _grossWeight;
    public double GrossWeight { get => _grossWeight; private set => SetProperty(ref _grossWeight, value); }

    private double _tareWeight;
    public double TareWeight { get => _tareWeight; private set => SetProperty(ref _tareWeight, value); }

    private double _netWeight;
    public double NetWeight { get => _netWeight; private set => SetProperty(ref _netWeight, value); }

    // ── 价格 ────────────────────────────────────────────────
    private string _priceText = "0";
    public string PriceText
    {
        get => _priceText;
        set { SetProperty(ref _priceText, value); CalculateTotal(); }
    }

    private double _totalAmount;
    public double TotalAmount { get => _totalAmount; private set => SetProperty(ref _totalAmount, value); }

    // ── 采集时抓取的图片路径 ─────────────────────────────────
    private string? _capturedImagePath;
    public string? CapturedImagePath
    {
        get => _capturedImagePath;
        private set => SetProperty(ref _capturedImagePath, value);
    }

    // ── 备注 ────────────────────────────────────────────────
    private string _remark = string.Empty;
    public string Remark { get => _remark; set => SetProperty(ref _remark, value); }

    public bool Succeeded { get; private set; }

    public DelegateCommand CaptureCommand { get; }
    public DelegateCommand ConfirmCommand { get; }
    public DelegateCommand CancelCommand { get; }

    // View 设置此 Action 以关闭窗口
    public Action? CloseWindow { get; set; }

    public SecondWeighDialogViewModel(
        WeighingQueue item,
        double defaultPrice,
        ISerialPortService serial,
        ICameraService camera,
        IImageStorageService imageStorage,
        int captureChannel,
        Func<long, double, double?, string?, Task> archiveFunc,
        ILogService log)
    {
        QueueItem = item;
        _serial = serial;
        _camera = camera;
        _imageStorage = imageStorage;
        _captureChannel = captureChannel;
        _archiveFunc = archiveFunc;
        _log = log;
        _priceText = defaultPrice.ToString("F2");
        _dispatcher = Dispatcher.CurrentDispatcher;

        CaptureCommand = new DelegateCommand(
            async () => await OnCaptureAsync(),
            () => IsStable);
        ConfirmCommand = new DelegateCommand(OnConfirm, () => HasCapturedWeight);
        CancelCommand = new DelegateCommand(() => CloseWindow?.Invoke());

        _serial.WeightReceived += OnWeightReceived;
    }

    private async Task OnCaptureAsync()
    {
        // 锁定当前重量
        CapturedSecondWeight = CurrentWeight;

        // 同步抓取二次称重图片
        if (_camera.IsLoggedIn)
        {
            // 每次采集使用唯一文件名：否则重复采集会写回同一路径，
            // 既触发不了 SetProperty 变更通知，也会命中 WPF 的图像 URI 缓存导致界面不刷新。
            var path = _imageStorage.BuildPath(QueueItem.TicketNo, $"second_{DateTime.Now:HHmmssfff}");
            var newPath = await _camera.CaptureJpegAsync(_captureChannel, path);
            if (newPath == null) return;

            // 删除上一张未确认的采集图，避免多次采集产生残留文件
            var previous = CapturedImagePath;
            CapturedImagePath = newPath;
            if (!string.IsNullOrEmpty(previous) &&
                !string.Equals(previous, newPath, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(previous); } catch { /* 残留清理失败不影响流程 */ }
            }
        }
    }

    public void Detach() => _serial.WeightReceived -= OnWeightReceived;

    private void OnWeightReceived(object? sender, Core.Models.WeightReading reading)
    {
        // 仅响应二次称重设备或两者通用设备；首重专用设备的数据不在此弹窗显示
        if (reading.Source == Core.Enums.WeighMode.FirstWeigh) return;

        _dispatcher.Invoke(() =>
        {
            CurrentWeight = reading.Value;
            IsStable = reading.IsStable;
        });
    }

    private void CalculateWeights()
    {
        if (!_capturedSecondWeight.HasValue) return;
        GrossWeight = Math.Max(QueueItem.FirstWeight, _capturedSecondWeight.Value);
        TareWeight = Math.Min(QueueItem.FirstWeight, _capturedSecondWeight.Value);
        NetWeight = GrossWeight - TareWeight;
        CalculateTotal();
    }

    private void CalculateTotal()
    {
        if (double.TryParse(PriceText, out double price) && price > 0)
            TotalAmount = Math.Round(NetWeight * price, 2);
        else
            TotalAmount = 0;
    }

    private async void OnConfirm()
    {
        if (!_capturedSecondWeight.HasValue) return;
        double? price = double.TryParse(PriceText, out double p) && p > 0 ? p : null;
        try
        {
            await _archiveFunc(QueueItem.Id, _capturedSecondWeight.Value, price, _capturedImagePath);
            _log.Info($"二次称重存档完成：{QueueItem.TicketNo} 净重 {NetWeight:F1}kg", "二次称重");
            Succeeded = true;
            Detach();
            CloseWindow?.Invoke();
        }
        catch (Exception ex)
        {
            _log.Error($"存档失败：{ex.Message}", "二次称重");
        }
    }
}
