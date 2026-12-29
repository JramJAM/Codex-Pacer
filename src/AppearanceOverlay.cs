// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Pacer
{
    // Adorners leave the dashboard's scroll, hit-testing and compact window geometry intact.
    internal sealed class AppearanceOverlay : Adorner
    {
        readonly AdornerLayer layer;
        Brush fill;
        bool fading, attached = true;

        AppearanceOverlay(UIElement root, AdornerLayer layer) : base(root)
        {
            this.layer = layer;
            IsHitTestVisible = false;
        }

        internal static AppearanceOverlay Attach(Window owner)
        {
            if (owner == null || !owner.IsVisible || owner.WindowState == WindowState.Minimized) return null;
            var root = owner.Content as UIElement;
            if (root == null) return null;
            var layer = AdornerLayer.GetAdornerLayer(root);
            if (layer == null) return null;
            var overlay = new AppearanceOverlay(root, layer);
            layer.Add(overlay);
            return overlay;
        }

        internal void Remove()
        {
            if (!attached) return;
            attached = false;
            layer.Remove(this);
        }

        internal void Dim(Theme theme)
        {
            fill = theme == null ? null : ThemeColors.Brush(theme.Roles["modalScrim"]);
            Opacity = theme == null ? 0 : theme.ScrimOpacity;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (fill != null) context.DrawRectangle(fill, null, new Rect(RenderSize));
        }

        internal static void Stop(bool keepNewFrame = false)
        {
            if (Application.Current == null) return;
            foreach (Window window in Application.Current.Windows)
            {
                var root = window.Content as UIElement;
                if (root == null) continue;
                var layer = AdornerLayer.GetAdornerLayer(root);
                var adorners = layer == null ? null : layer.GetAdorners(root);
                if (adorners == null) continue;
                foreach (var item in adorners.OfType<AppearanceOverlay>())
                    if (item.fading && (!keepNewFrame || item.Opacity < 1)) item.Remove();
            }
        }

        internal static void Fade()
        {
            if (Application.Current == null || SystemParameters.HighContrast || !SystemParameters.ClientAreaAnimation)
            {
                Stop();
                return;
            }
            // A second switch in the same layout pass must not snapshot a
            // partially rebuilt gallery. Keep the first frame until it fades.
            Stop(true);
            foreach (Window window in Application.Current.Windows)
            {
                var root = window.Content as UIElement;
                if (root == null || root.RenderSize.Width < 1 || root.RenderSize.Height < 1) continue;
                var layer = AdornerLayer.GetAdornerLayer(root);
                var current = layer == null ? null : layer.GetAdorners(root);
                if (current != null && current.OfType<AppearanceOverlay>().Any(a => a.fading)) continue;
                var overlay = Attach(window);
                if (overlay == null) continue;
                overlay.fading = true;
                // Retain the previous vector frame for 200 ms, without copying a previous fade.
                var rect = new Rect(overlay.AdornedElement.RenderSize);
                var drawing = new DrawingGroup();
                using (var context = drawing.Open())
                {
                    context.DrawRectangle(window.Background, null, rect);
                    Draw(context, overlay.AdornedElement);
                }
                overlay.fill = new DrawingBrush(drawing) { Viewbox = rect, ViewboxUnits = BrushMappingMode.Absolute };
                overlay.Dispatcher.InvokeAsync(() => {
                    if (!overlay.attached) return;
                    var animation = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200))
                        { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                    animation.Completed += delegate { overlay.Remove(); };
                    overlay.BeginAnimation(OpacityProperty, animation);
                }, DispatcherPriority.Loaded);
            }
        }

        private static void Draw(DrawingContext context, Visual visual)
        {
            if (visual is UIElement && !((UIElement)visual).IsVisible) return;
            double opacity = VisualTreeHelper.GetOpacity(visual);
            if (opacity <= 0) return;
            var offset = VisualTreeHelper.GetOffset(visual);
            var local = VisualTreeHelper.GetTransform(visual);
            var transform = local == null ? Matrix.Identity : local.Value;
            transform.Translate(offset.X, offset.Y);
            var clip = VisualTreeHelper.GetClip(visual);
            if (!transform.IsIdentity) context.PushTransform(new MatrixTransform(transform));
            if (clip != null) context.PushClip(clip);
            if (opacity != 1) context.PushOpacity(opacity);
            var drawing = VisualTreeHelper.GetDrawing(visual);
            if (drawing != null) context.DrawDrawing(drawing);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); ++i)
            {
                var child = VisualTreeHelper.GetChild(visual, i) as Visual;
                if (child != null) Draw(context, child);
            }
            if (opacity != 1) context.Pop();
            if (clip != null) context.Pop();
            if (!transform.IsIdentity) context.Pop();
        }
    }
}
