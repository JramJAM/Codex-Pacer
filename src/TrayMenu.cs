// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Window = System.Windows.Window;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace Pacer
{
    // Let Windows Forms handle menu sizing, keyboard navigation and accessibility.
    // Resolve the dashboard's current brushes at paint time, including high contrast.
    internal sealed class TrayMenu : ContextMenuStrip
    {
        public readonly Font DefaultItemFont;

        internal static Color Token(Window window, string key)
        {
            var brush = (SolidColorBrush)window.TryFindResource(key);
            return Color.FromArgb(brush.Color.R, brush.Color.G, brush.Color.B);
        }

        public TrayMenu(Window window)
        {
            ShowImageMargin = false;
            ShowCheckMargin = true;
            DefaultItemFont = new Font(Font, FontStyle.Bold);
            Renderer = new ThemeRenderer(window);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && DefaultItemFont != null) DefaultItemFont.Dispose();
        }

        sealed class ThemeRenderer : ToolStripRenderer
        {
            readonly Window window;

            public ThemeRenderer(Window window) { this.window = window; }

            Color Token(string key)
            {
                return TrayMenu.Token(window, key);
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var brush = new SolidBrush(Token("Card")))
                    e.Graphics.FillRectangle(brush, e.ToolStrip.ClientRectangle);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var pen = new Pen(Token("ControlBorder")))
                    e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(Token("Edge")))
                    e.Graphics.DrawLine(pen, 0, y, e.Item.Width - 1, y);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                bool active = e.Item.Enabled && e.Item.Selected;
                using (var brush = new SolidBrush(Token(active ? "Selected" : "Card")))
                    e.Graphics.FillRectangle(brush, 0, 0, e.Item.Width, e.Item.Height);
                if (active || !e.Item.Enabled)
                {
                    using (var pen = new Pen(Token(active ? "Focus" : "Disabled")))
                    {
                        if (!active) pen.DashStyle = DashStyle.Dash;
                        e.Graphics.DrawRectangle(pen, 0, 0, e.Item.Width - 1, e.Item.Height - 1);
                    }
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                string role = !e.Item.Enabled ? "Disabled" : e.Item.Selected ? "OnSelected" : "Ink";
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Token(role), e.TextFormat);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var bounds = e.ImageRectangle;
                float unit = System.Math.Min(bounds.Width, bounds.Height) / 16f;
                var state = e.Graphics.Save();
                try
                {
                    e.Graphics.TranslateTransform(bounds.Left, bounds.Top);
                    e.Graphics.ScaleTransform(unit, unit);
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var pen = new Pen(Token(e.Item.Selected ? "OnSelected" : "Ink"), 2))
                        e.Graphics.DrawLines(pen, new[] { new Point(2, 8), new Point(6, 12), new Point(14, 4) });
                }
                finally { e.Graphics.Restore(state); }
            }
        }
    }
}
