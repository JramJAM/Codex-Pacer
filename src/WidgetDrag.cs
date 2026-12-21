// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pacer
{
    internal static class WidgetDrag
    {
        internal static bool BeyondThreshold(Point start, Point current)
        {
            return Math.Abs(current.X - start.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(current.Y - start.Y) >= SystemParameters.MinimumVerticalDragDistance;
        }

        internal static void Attach(Window window, Button card, WindowPlacement placement)
        {
            // Let the button own capture, focus and ordinary click/keyboard activation.
            // Measure in window DIPs so the card's text transform does not scale the threshold.
            Point? start = null;
            bool dragging = false;
            card.PreviewMouseLeftButtonDown += (sender, e) => {
                start = e.GetPosition(window);
                dragging = false;
            };
            card.LostMouseCapture += delegate { start = null; };
            card.PreviewMouseMove += (sender, e) => {
                if (!start.HasValue || !card.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var current = e.GetPosition(window);
                if (!dragging && !BeyondThreshold(start.Value, current)) return;
                dragging = true;
                placement.MoveWidget(start.Value, current);
                e.Handled = true;
            };
            card.PreviewMouseLeftButtonUp += (sender, e) => {
                if (!start.HasValue || !card.IsMouseCaptured) return;
                var current = e.GetPosition(window);
                // Include the final position for fast gestures with coalesced moves.
                // Once the threshold is crossed, even a return to the origin is a drag.
                if (dragging || BeyondThreshold(start.Value, current))
                {
                    e.Handled = true;
                    placement.MoveWidget(start.Value, current);
                    card.ReleaseMouseCapture();
                    placement.Save();
                }
                start = null;
            };
        }
    }
}
