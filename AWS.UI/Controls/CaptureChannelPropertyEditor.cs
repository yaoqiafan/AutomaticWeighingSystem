using AWS.Core.Interfaces;
using AWS.Core.Models;
using PF.UI.Controls;
using Prism.Ioc;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace AWS.UI.Controls;

/// <summary>
/// 在 PropertyGrid 中为「默认抓图通道」提供下拉编辑器：
/// 选项来自 <see cref="ICameraService.GetChannels"/>（登录后设备的真实通道列表），
/// 显示通道名称、实际保存通道号（ChannelNo）。
/// 未连接摄像机时列表为空，仅回填当前已保存的通道号，避免丢失原有配置。
/// </summary>
public class CaptureChannelPropertyEditor : PropertyEditorBase
{
    public override FrameworkElement CreateElement(PropertyItem propertyItem)
    {
        // 当前已保存的通道号（从绑定源对象上反射读取）
        int current = 0;
        var prop = propertyItem.Value?.GetType().GetProperty(propertyItem.PropertyName);
        if (prop?.GetValue(propertyItem.Value) is int c) current = c;

        // 设备真实通道；未登录时返回空列表
        var channels = new List<ChannelInfo>();
        try { channels.AddRange(ContainerLocator.Container.Resolve<ICameraService>().GetChannels()); }
        catch { /* 容器/服务不可用时降级为仅当前值 */ }

        // 确保当前已保存的通道在列表中，未连接时也能正确回显、保存
        if (current > 0 && channels.All(ch => ch.ChannelNo != current))
            channels.Insert(0, new ChannelInfo(current, $"通道{current}", false));

        return new System.Windows.Controls.ComboBox
        {
            IsEnabled        = !propertyItem.IsReadOnly,
            ItemsSource      = channels,
            DisplayMemberPath = nameof(ChannelInfo.Name),
            SelectedValuePath = nameof(ChannelInfo.ChannelNo),
            ToolTip          = "选项来自已连接摄像机的通道列表；未连接时仅显示当前通道，连接后可选择全部通道",
        };
    }

    public override DependencyProperty GetDependencyProperty() => Selector.SelectedValueProperty;
}
