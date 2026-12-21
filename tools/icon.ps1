# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

# Draw a clock with an open progress arc. The icon is embedded by the compiler.
function New-PacerIcon([string]$Path) {
    Add-Type -AssemblyName System.Drawing
    $bitmap = [Drawing.Bitmap]::new(64, 64)
    $canvas = [Drawing.Graphics]::FromImage($bitmap)
    $data = [IO.MemoryStream]::new()
    try {
        $canvas.SmoothingMode = 'AntiAlias'
        $canvas.FillEllipse([Drawing.Brushes]::White, 1, 1, 62, 62)
        $canvas.FillEllipse([Drawing.Brushes]::MidnightBlue, 4, 4, 56, 56)
        $arc = [Drawing.Pen]::new([Drawing.Color]::Turquoise, 8)
        $hand = [Drawing.Pen]::new([Drawing.Color]::White, 6)
        try {
            $arc.StartCap = $arc.EndCap = $hand.StartCap = $hand.EndCap = 'Round'
            $canvas.DrawArc($arc, 10, 10, 44, 44, -90, 288)
            $canvas.DrawLine($hand, 31, 21, 31, 33)
            $canvas.DrawLine($hand, 31, 33, 40, 38)
        } finally { $arc.Dispose(); $hand.Dispose() }
        $bitmap.Save($data, [Drawing.Imaging.ImageFormat]::Png)
        $writer = [IO.BinaryWriter]::new([IO.File]::Open($Path, [IO.FileMode]::CreateNew))
        try {
            $writer.Write([byte[]](0,0,1,0,1,0,64,64,0,0,1,0,32,0))
            $writer.Write([int]$data.Length)
            $writer.Write([int]22)
            $writer.Write($data.ToArray())
        } finally { $writer.Dispose() }
    } finally { $data.Dispose(); $canvas.Dispose(); $bitmap.Dispose() }
}
