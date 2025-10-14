# PowerShell script to create ICO file with our new purple screenshot icon design
# Based on the Figma design we created

Add-Type -AssemblyName System.Drawing

# Create a 256x256 bitmap with our new purple icon design
$bitmap = New-Object System.Drawing.Bitmap(256, 256)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)

# Enable anti-aliasing
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

# Create gradient brush for purple background
$purpleGradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    [System.Drawing.Point]::new(0, 0),
    [System.Drawing.Point]::new(256, 256),
    [System.Drawing.Color]::FromArgb(128, 77, 230),  # Purple #804DE6
    [System.Drawing.Color]::FromArgb(139, 69, 19)   # Darker purple #8B4513
)

# Create solid brushes
$whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$semiWhiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(120, 255, 255, 255))
$purpleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(102, 77, 230)) # #664DE6

# Draw background with rounded corners (simulate rounded rectangle)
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
    @{x=48; y=48},   # Top-left
    @{x=200; y=48},  # Top-right  
    @{x=48; y=160},  # Bottom-left
    @{x=200; y=160}  # Bottom-right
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

# Save as ICO
$icoPath = "app-new.ico"
$bitmap.Save($icoPath, [System.Drawing.Imaging.ImageFormat]::Icon)

# Clean up
$graphics.Dispose()
$bitmap.Dispose()
$purpleGradient.Dispose()
$whiteBrush.Dispose()
$semiWhiteBrush.Dispose()
$purpleBrush.Dispose()

Write-Host "New purple icon created as app-new.ico!"
Write-Host "Location: $((Get-Location).Path)\app-new.ico"
Write-Host ""
Write-Host "Next steps:"
Write-Host "1. Copy app-new.ico to app.ico or rename it"
Write-Host "2. Rebuild the project"
