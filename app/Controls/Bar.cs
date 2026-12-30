using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Automation.Provider;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace Sideload.Controls
{
    // A progress bar that glides between values. It only scales, so the graphics chip draws it and installing doesn't make it stutter.
    public sealed class Bar : Grid
    {
        private readonly ScaleTransform scale = new ScaleTransform { ScaleX = 0 };
        private readonly DoubleAnimation move;
        private readonly Storyboard board = new Storyboard();

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Bar), new PropertyMetadata(0.0, (o, e) => ((Bar)o).Go((double)e.NewValue)));
        public double Value { get { return (double)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }

        public Bar()
        {
            Background = Look.Brush("TrackBrush");
            Children.Add(new Border { Background = Look.Brush("AccentLightBrush"), RenderTransform = scale });
            move = new DoubleAnimation { Duration = TimeSpan.FromMilliseconds(260), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Storyboard.SetTarget(move, scale);
            Storyboard.SetTargetProperty(move, "ScaleX");
            board.Children.Add(move);
        }

        private void Go(double to)
        {
            to = Math.Max(0, Math.Min(1, to));
            if (to < scale.ScaleX) { board.Stop(); scale.ScaleX = to; return; }     // a new job starts from nothing
            double from = scale.ScaleX;
            board.Stop();
            scale.ScaleX = to;
            move.From = from;
            move.To = to;
            board.Begin();
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

        private sealed class Peer : FrameworkElementAutomationPeer, IRangeValueProvider
        {
            private readonly Bar bar;
            public Peer(Bar bar) : base(bar) { this.bar = bar; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.ProgressBar; }
            protected override string GetClassNameCore() { return "Bar"; }
            protected override object GetPatternCore(PatternInterface pattern) { return pattern == PatternInterface.RangeValue ? this : base.GetPatternCore(pattern); }
            public bool IsReadOnly { get { return true; } }
            public double LargeChange { get { return 0; } }
            public double SmallChange { get { return 0; } }
            public double Maximum { get { return 100; } }
            public double Minimum { get { return 0; } }
            public double Value { get { return bar.Value * 100; } }
            public void SetValue(double value) { throw new ElementNotEnabledException(); }
        }
    }
}
