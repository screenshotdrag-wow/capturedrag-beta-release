# Create proper ICO file with our purple screenshot icon design
Add-Type -AssemblyName System.Drawing

# Create 256x256 bitmap
$bitmap = New-Object System.Drawing.Bitmap(256, 256)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)

# Enable anti-aliasing
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

# Create purple gradient brush
$purpleGradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    [System.Drawing.Point]::new(0, 0),
    [System.Drawing.Point]::new(256, 256),
    [System.Drawing.Color]::FromArgb(128, 77, 230),
    [System.Drawing.Color]::FromArgb(102, 51, 153)
)

# Create brushes
$whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$semiWhiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(120, 255, 255, 255))
$purpleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(102, 77, 230))

# Draw background
$graphics.FillRectangle($purpleGradient, 0, 0, 256, 256)

# Draw main screen frame (white stroke)
$screenFrame = New-Object System.Drawing.Rectangle(48, 48, 160, 120)
$graphics.FillRectangle($semiWhiteBrush, $screenFrame)
$graphics.DrawRectangle([System.Drawing.Pens]::White, $screenFrame)

# Draw inner screen area (purple gradient)
$screenInner = New-Object System.Drawing.Rectangle(58, 58, 140, 100)
$graphics.FillRectangle($purpleBrush, $screenInner)

# Draw corner marks (4 small white rectangles)
$cornerSize = 8
$corners = @(
    @{x=48; y=48},
    @{x=200; y=48},
    @{x=48; y=160},
    @{x=200; y=160}
)

foreach ($corner in $corners) {
    $graphics.FillRectangle($whiteBrush, $corner.x, $corner.y, $cornerSize, $cornerSize)
}

# Draw camera button (white circle at bottom center)
$cameraX = 128 - 20
$cameraY = 200
$cameraSize = 40
$graphics.FillEllipse($whiteBrush, $cameraX, $cameraY, $cameraSize, $cameraSize)

# Draw inner camera button (purple circle)
$innerCameraSize = 20
$innerCameraX = $cameraX + 10
$innerCameraY = $cameraY + 10
$graphics.FillEllipse($purpleBrush, $innerCameraX, $innerCameraY, $innerCameraSize, $innerCameraSize)

# Save as ICO using Icon.Save method
$icoPath = "app-final.ico"
$icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
$fileStream = [System.IO.FileStream]::new($icoPath, [System.IO.FileMode]::Create)
$icon.Save($fileStream)
$fileStream.Close()

# Clean up
$graphics.Dispose()
$bitmap.Dispose()
$icon.Dispose()
$purpleGradient.Dispose()
$whiteBrush.Dispose()
$semiWhiteBrush.Dispose()
$purpleBrush.Dispose()

Write-Host "Final ICO file created: app-final.ico"
