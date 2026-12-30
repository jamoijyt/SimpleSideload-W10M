using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace Sideload.Controls
{
    internal static class Motion
    {
        public static DoubleAnimation To(DependencyObject target, string property, double? from, double to, int ms, int delayMs = 0, EasingFunctionBase ease = null)
        {
            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = TimeSpan.FromMilliseconds(ms),
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = ease
            };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, property);
            return animation;
        }

        public static Storyboard Play(params Timeline[] parts)
        {
            var board = new Storyboard();
            foreach (var part in parts) board.Children.Add(part);
            board.Begin();
            return board;
        }

        public static Task PlayAsync(params Timeline[] parts)
        {
            var done = new TaskCompletionSource<bool>();
            var board = new Storyboard();
            foreach (var part in parts) board.Children.Add(part);
            board.Completed += (s, e) => done.TrySetResult(true);
            board.Begin();
            return done.Task;
        }

        public static EasingFunctionBase Out { get { return new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 6 }; } }
        public static EasingFunctionBase In { get { return new ExponentialEase { EasingMode = EasingMode.EaseIn, Exponent = 5 }; } }
    }

    // The Windows Phone page turn: each piece swings in like a door hinged on the left edge, slightly after the one above it.
    public static class Turnstile
    {
        public static void In(IEnumerable<UIElement> pieces, bool forward = true)
        {
            var parts = new List<Timeline>();
            int i = 0;
            foreach (var piece in pieces)
            {
                int delay = Math.Min(i++, 12) * 35;
                Hinge(piece);
                piece.Opacity = 0;
                parts.Add(Motion.To(piece.Projection, "RotationY", forward ? -80 : 50, 0, 420, delay, Motion.Out));
                parts.Add(Motion.To(piece, "Opacity", 0, 1, 60, delay));
            }
            if (parts.Count > 0) Motion.Play(parts.ToArray());
        }

        public static Task OutAsync(IEnumerable<UIElement> pieces, UIElement last = null, bool forward = true)
        {
            var parts = new List<Timeline>();
            int i = 0;
            foreach (var piece in pieces)
            {
                // The piece that was tapped leaves last, so you can see what you chose.
                int delay = piece == last ? 180 : Math.Min(i++, 8) * 18;
                Hinge(piece);
                parts.Add(Motion.To(piece.Projection, "RotationY", 0, forward ? 70 : -80, 200, delay, Motion.In));
                parts.Add(Motion.To(piece, "Opacity", null, 0, 40, delay + 170));
            }
            return parts.Count == 0 ? Task.FromResult(true) : Motion.PlayAsync(parts.ToArray());
        }

        public static void Reset(IEnumerable<UIElement> pieces)
        {
            foreach (var piece in pieces) { piece.Opacity = 1; piece.Projection = null; }
        }

        private static void Hinge(UIElement piece)
        {
            // Hinge on the page's left edge, not the piece's own, so everything turns as one sheet.
            double centre = 0;
            var element = piece as FrameworkElement;
            if (element != null && element.ActualWidth > 0 && Window.Current.Content != null)
            {
                double left = element.TransformToVisual(Window.Current.Content).TransformPoint(new Point()).X;
                centre = -left / element.ActualWidth;
            }
            piece.Projection = new PlaneProjection { CenterOfRotationX = centre };
        }
    }

    // Leans a control towards the finger while it's pressed, and slightly towards a mouse that hovers over it.
    public static class Tilt
    {
        private const double PressAngle = 14, HoverAngle = 5, PressDepth = -28;

        public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached("IsOn", typeof(bool), typeof(Tilt), new PropertyMetadata(false, Changed));
        public static bool GetIsOn(DependencyObject o) { return (bool)o.GetValue(IsOnProperty); }
        public static void SetIsOn(DependencyObject o, bool value) { o.SetValue(IsOnProperty, value); }

        private static void Changed(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            var element = o as FrameworkElement;
            if (element == null || !(bool)e.NewValue) return;
            element.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((s, a) => Lean(element, a, true)), true);
            element.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((s, a) => Lean(element, a, a.Pointer.IsInContact)), true);
            PointerEventHandler release = (s, a) => Relax(element);
            element.AddHandler(UIElement.PointerReleasedEvent, release, true);
            element.PointerExited += release;
            element.PointerCanceled += release;
            element.PointerCaptureLost += release;
        }

        private static void Lean(FrameworkElement element, PointerRoutedEventArgs args, bool pressed)
        {
            if (element.ActualWidth == 0 || element.ActualHeight == 0) return;
            var target = element.Projection as PlaneProjection;
            if (target == null) element.Projection = target = new PlaneProjection();
            target.CenterOfRotationX = 0.5;
            var at = args.GetCurrentPoint(element).Position;
            double x = Math.Max(-1, Math.Min(1, at.X / element.ActualWidth * 2 - 1));
            double y = Math.Max(-1, Math.Min(1, at.Y / element.ActualHeight * 2 - 1));
            double angle = pressed ? PressAngle : HoverAngle;
            // Wide things need less turning for the same visible movement.
            angle *= Math.Min(1, 160 / Math.Max(element.ActualWidth, element.ActualHeight));
            Motion.Play(
                Motion.To(target, "RotationY", null, -x * angle, 90),
                Motion.To(target, "RotationX", null, y * angle, 90),
                Motion.To(target, "GlobalOffsetZ", null, pressed ? PressDepth : 0, 90));
        }

        private static void Relax(FrameworkElement element)
        {
            var target = element.Projection as PlaneProjection;
            if (target == null) return;
            Motion.Play(
                Motion.To(target, "RotationY", null, 0, 260, 0, Motion.Out),
                Motion.To(target, "RotationX", null, 0, 260, 0, Motion.Out),
                Motion.To(target, "GlobalOffsetZ", null, 0, 260, 0, Motion.Out));
        }
    }
}
