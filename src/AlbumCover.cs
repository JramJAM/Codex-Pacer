// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Pacer
{

    internal sealed class AlbumCover : FrameworkElement
    {
        private readonly DrawingGroup sky = new DrawingGroup(), landscape = new DrawingGroup();
        private readonly SolidColorBrush s1 = new SolidColorBrush(), s2 = new SolidColorBrush(), s4 = new SolidColorBrush(), s5 = new SolidColorBrush();
        private readonly SolidColorBrush accent = new SolidColorBrush(), snow = new SolidColorBrush(), background = new SolidColorBrush();
        private readonly LinearGradientBrush dusk = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, 90);
        private readonly LinearGradientBrush lake = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, 90);

        internal AlbumCover()
        {
            AutomationProperties.SetName(this, "Mountain lake at sunset, drawn with the theme colors");
            dusk.GradientStops.Insert(1, new GradientStop(Colors.Transparent, .63));

            // Keep the same sequence as the design so each theme shows the same stars, ripples and trees.
            long seed = 1945;
            Func<double> Sample = () => (seed = seed * 16807 % 2147483647) / 2147483647.0;

            using (var dc = sky.Open())
            {
                dc.DrawRectangle(dusk, null, new Rect(0, 0, 600, 211));
                for (int i = 0; i < 43; i++)
                {
                    var center = new Point(Sample() * 600, Sample() * 108);
                    double radius = Sample() * .95 + .4;
                    dc.PushOpacity(Sample() * .45 + .4);
                    dc.DrawEllipse(s1, null, center, radius, radius);
                    dc.Pop();
                }
                dc.PushOpacity(.8);
                dc.DrawGeometry(null, new Pen(s1, 1.8), Geometry.Parse("M305 46h9m-4.5-4.5v9M523 27h6m-3-3v6M129 55h7m-3.5-3.5v7"));
                dc.Pop();
            }

            using (var scene = landscape.Open())
            {
                Action<Brush, double, string> Fill = (brush, opacity, path) =>
                {
                    if (opacity < 1) scene.PushOpacity(opacity);
                    scene.DrawGeometry(brush, null, Geometry.Parse("F1 " + path));
                    if (opacity < 1) scene.Pop();
                };

                Fill(s1, .37, "M308 107l37-3 21-4 21 2 76 5zM38 83l57-7 28 3 49 4zM449 74l44-5 23 2 29 3z");
                Fill(s4, 1, "M0 156l61-40 67 42 60-40 43 26 88-55 37 37 18-10 34 25 79-51 22 11 48-35 43 17v124H0Z");
                Fill(s5, .54, "M0 164l80-28 68 35 63-53 23 21 78-39-20 34 23-7 30 34 62-16 61-34 19-21 14 31 42-20 57-48v154H0Z");
                Fill(s5, 1, "M0 178l45-45 28 8 42-39 22 17 76-63 25 25 21 6 33 33 15-7 80 57 26-9 45 30v17H0Z");
                Fill(snow, 1, "M82 132l33-30 22 17 76-63 25 25 21 6 33 33-39-24-4 10-15-9-13-16-7 19-9-6-15 22 1-11-32 22-2-11-23 15-16-18-7 12-5-4z");
                Fill(s4, .56, "M213 56l-28 44-28 16-23 15 29-33zm2 8 23 17 21 6 33 33-39-24-4 10-15-9z");
                Fill(s2, .58, "M0 130l92 30 36-9 70 25 22-8 87 32 18 5H0ZM600 106l-38-7-75 48-23-5-95 36-37 18-30 10h298z");
                scene.DrawRectangle(lake, null, new Rect(0, 203, 600, 97));
                Fill(s5, .55, "M0 203h600l-53 15-66-4-93 27 16-17-46-5-51-12-35 19-49 22-43-19-65-1L0 274z");

                Action<double, double, double, double, Brush, double> Ripple = (x, y, length, width, brush, opacity) =>
                {
                    scene.PushOpacity(opacity);
                    scene.DrawLine(new Pen(brush, width), new Point(x, y), new Point(x + length, y));
                    scene.Pop();
                };
                for (int i = 0; i < 65; i++)
                    Ripple(Sample() * 600, 204 + Sample() * 94, Sample() * 52, Sample() * 1.5, s1, .3);
                for (int i = 0; i < 24; i++)
                    Ripple(386 + Sample() * 34, 205 + i * 3, Sample() * 50, 2.3 - i * .07, accent, .9);

                var pine = Geometry.Parse("F1 M0 0v-75l-5 18h2l-5 12h3l-6 16h4l-9 19 6-1-7 10zM0 0v-75l6 20-3-1 6 15-4-1 7 16-5-1 8 16-6-1 8 11z");
                Action<int, int, int, int, double> Trees = (x, count, spacing, y, scale) =>
                {
                    for (int i = 0; i < count; i++)
                    {
                        double size = scale * (.25 + Sample() * .8) * (1 - (double)i / count * .63);
                        scene.PushTransform(new MatrixTransform(size, 0, 0, size, x + spacing * i, y + i * .48));
                        scene.DrawGeometry(s2, null, pine);
                        scene.Pop();
                    }
                };

                Fill(s2, 1, "M0 171l54 6 45 16 33-1 54 11 71 6-257 6zm600-32-42 12-25 15-26 4-41 16-57 5-48 9-51 4 290 1z");
                Trees(0, 52, 4, 182, .9);
                Trees(600, 58, -4, 172, 1.05);
                Fill(s2, 1, "M0 214l71 8 82 32 50 5 74 29 44 12H0zm600 12-66 14-33 24-47 7-66 29h212z");
                Trees(0, 40, 4, 250, 1.13);
                Trees(600, 36, -4, 254, 1.22);
                Fill(s2, 1, "M0 219l65 16 52 17 60 10 41 19 46 19H0Zm600 17-80 10-39 16-37 6-43 27-36 5h235Z");
            }
        }

        internal void Update(Theme theme)
        {
            s1.Color = theme.Swatches[0];
            s2.Color = theme.Swatches[1];
            s4.Color = theme.Swatches[3];
            s5.Color = theme.Swatches[4];
            accent.Color = theme.Roles["graphicAccent"];
            background.Color = theme.Roles["alternateSurface"];
            snow.Color = theme.Roles["primaryText"];
            dusk.GradientStops[0].Color = background.Color;
            dusk.GradientStops[1].Color = lake.GradientStops[0].Color = s4.Color;
            dusk.GradientStops[2].Color = accent.Color;
            lake.GradientStops[1].Color = s5.Color;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = RenderSize.Width, h = RenderSize.Height;
            if (w <= 0 || h <= 0) return;

            var scale = new ScaleTransform(w / 600, h / 300);
            dc.PushClip(new RectangleGeometry(new Rect(RenderSize), 4, 4));
            dc.DrawRectangle(background, null, new Rect(RenderSize));
            dc.PushTransform(scale);
            dc.DrawDrawing(sky);
            dc.Pop();

            // Paint in display coordinates to keep the sun round as the preview changes shape.
            double radius = Math.Min(.175 * h, .135 * w);
            dc.DrawEllipse(accent, null, new Point(.6835 * w, .3133 * h), radius, radius);

            dc.PushTransform(scale);
            dc.DrawDrawing(landscape);
            dc.Pop();
            dc.Pop();
        }
    }
}
