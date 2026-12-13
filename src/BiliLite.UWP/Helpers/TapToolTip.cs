using System;
using System.Runtime.CompilerServices;
using Windows.Devices.Input;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace BiliLite.Helpers
{
    /// <summary>
    /// 点击打开 tooltip：ToolTipService 只在指针悬停时自动打开，触摸/手柄没有 hover，设备上就看不到被截断的标题全文。
    /// 提示对象由这里建好并注册到元素上（ToolTipService.SetToolTip），悬停与点击共用这一份。
    /// 平台只认注册过所有者的 ToolTip：new 一个只设 PlacementTarget 的 ToolTip 再置 IsOpen，
    /// put_IsOpen 会抛 NullReferenceException（HResult=0x80004003），这是 BR-80 的崩溃面。
    /// 文字每次从标题 TextBlock 的 Text 取，回收复用的卡片点了也不会显示上一条。
    /// PointerExited 只在鼠标上关闭 —— 触摸抬手的 PointerExited 常常晚于 Tapped，会把刚打开的提示立刻关掉；
    /// 触摸/笔靠 4 秒超时与 Unloaded 收尾。
    /// </summary>
    public static class TapToolTip
    {
        private static readonly TimeSpan AutoCloseDelay = TimeSpan.FromSeconds(4);

        /// <summary>一个元素一份提示：ToolTip、它的计时器，以及"这次是不是点击打开的"。</summary>
        private sealed class Entry
        {
            public ToolTip Tooltip;
            public DispatcherTimer Timer;
            public long TextChangedToken;
            /// <summary>悬停那份是平台打开的，关不关由平台定；只有点击打开的才由计时器与指针收。</summary>
            public bool OpenedByTap;
        }

        private static readonly ConditionalWeakTable<FrameworkElement, Entry> Entries =
            new ConditionalWeakTable<FrameworkElement, Entry>();

        public static readonly DependencyProperty EnabledProperty =
            DependencyProperty.RegisterAttached(
                "Enabled",
                typeof(bool),
                typeof(TapToolTip),
                new PropertyMetadata(false, OnEnabledChanged));

        public static bool GetEnabled(DependencyObject element)
        {
            return (bool)element.GetValue(EnabledProperty);
        }

        public static void SetEnabled(DependencyObject element, bool value)
        {
            element.SetValue(EnabledProperty, value);
        }

        private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var element = d as FrameworkElement;
            if (element == null)
            {
                return;
            }

            if ((bool)e.NewValue)
            {
                element.Tapped += OnTapped;
                element.PointerExited += OnPointerExited;
                element.Unloaded += OnUnloaded;
                Register(element);
            }
            else
            {
                element.Tapped -= OnTapped;
                element.PointerExited -= OnPointerExited;
                element.Unloaded -= OnUnloaded;
                Release(element);
            }
        }

        private static void OnTapped(object sender, TappedRoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (element == null || !element.IsLoaded)
            {
                return;
            }

            var entry = Register(element);
            if (entry == null)
            {
                return;
            }

            var text = CurrentText(element);
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            // 连点时重启同一个计时器，而不是再起一个：ToolTip 只有一个 IsOpen
            entry.Timer.Stop();
            entry.Tooltip.Content = text;
            if (!entry.Tooltip.IsOpen)
            {
                entry.Tooltip.IsOpen = true;
                entry.OpenedByTap = true;
            }
            entry.Timer.Start();
        }

        private static void OnPointerExited(object sender, PointerRoutedEventArgs e)
        {
            // 触摸抬手的 PointerExited 会把刚打开的提示立刻关掉，只有鼠标离开才是"不想看"
            if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse)
            {
                return;
            }
            CloseFor(sender as FrameworkElement);
        }

        private static void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // 元素离树时平台随所有者收起弹出层；这时再写 IsOpen 会撞上"所有者已不在树上"的窗口期，
            // 这里只停表并放弃这次点击的所有权。
            var element = sender as FrameworkElement;
            if (element == null)
            {
                return;
            }

            Entry entry;
            if (!Entries.TryGetValue(element, out entry))
            {
                return;
            }
            entry.Timer.Stop();
            entry.OpenedByTap = false;
        }

        /// <summary>
        /// 元素自己的提示只有一份：第一次用它时创建并注册给 ToolTipService，
        /// 之后每次点击都读当前的 Text 写进 Content。只接受 TextBlock —— 提示文字就是它的 Text。
        /// </summary>
        private static Entry Register(FrameworkElement element)
        {
            Entry entry;
            if (Entries.TryGetValue(element, out entry))
            {
                // 已经挂好就直接用；Release 过的那只会剩一个壳（CWT 没有 Remove），重新挂上去
                return entry.Tooltip != null ? entry : Attach(element, entry);
            }

            entry = new Entry();
            Attach(element, entry);
            if (entry.Tooltip == null)
            {
                return null;
            }
            Entries.Add(element, entry);
            return entry;
        }

        private static Entry Attach(FrameworkElement element, Entry entry)
        {
            var textBlock = element as TextBlock;
            if (textBlock == null)
            {
                return null;
            }

            var tooltip = new ToolTip();
            tooltip.Content = textBlock.Text;
            entry.Tooltip = tooltip;
            entry.OpenedByTap = false;
            entry.Timer = new DispatcherTimer { Interval = AutoCloseDelay };
            entry.Timer.Tick += (sender, args) => Close(entry);
            // 标题随绑定/复用变化时同步文字，否则复用的卡片会显示上一条标题
            entry.TextChangedToken = textBlock.RegisterPropertyChangedCallback(
                TextBlock.TextProperty,
                (sender, dp) => tooltip.Content = textBlock.Text);

            // 先挂到所有者：平台只认 ToolTipService 注册过的 ToolTip，IsOpen 才合法（BR-80）
            ToolTipService.SetToolTip(element, tooltip);
            return entry;
        }

        private static string CurrentText(FrameworkElement element)
        {
            var textBlock = element as TextBlock;
            return textBlock == null ? "" : textBlock.Text ?? "";
        }

        private static void CloseFor(FrameworkElement element)
        {
            if (element == null)
            {
                return;
            }

            Entry entry;
            if (Entries.TryGetValue(element, out entry))
            {
                Close(entry);
            }
        }

        private static void Close(Entry entry)
        {
            if (entry == null)
            {
                return;
            }

            entry.Timer.Stop();
            if (!entry.OpenedByTap)
            {
                return;
            }

            entry.OpenedByTap = false;
            if (entry.Tooltip != null && entry.Tooltip.IsOpen)
            {
                entry.Tooltip.IsOpen = false;
            }
        }

        private static void Release(FrameworkElement element)
        {
            Entry entry;
            if (!Entries.TryGetValue(element, out entry))
            {
                return;
            }

            Close(entry);

            var textBlock = element as TextBlock;
            if (textBlock != null && entry.TextChangedToken != 0)
            {
                textBlock.UnregisterPropertyChangedCallback(TextBlock.TextProperty, entry.TextChangedToken);
                entry.TextChangedToken = 0;
            }

            // 行为关掉就不留空提示：ConditionalWeakTable 没有 Remove，清掉引用并撤掉注册即可
            entry.Tooltip = null;
            ToolTipService.SetToolTip(element, null);
        }
    }
}
