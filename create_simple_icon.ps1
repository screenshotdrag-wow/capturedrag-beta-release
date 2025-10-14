# PowerShell script to create a simple, guaranteed-to-work ICO file
# This will use the most basic approach to ensure compatibility

Add-Type -AssemblyName System.Drawing

# Create a simple 256x256 bitmap
$bitmap = New-Object System.Drawing.Bitmap(256, 256)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)

# Enable anti-aliasing
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

# Create solid colors (no gradients to avoid complexity)
$purpleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(102, 51, 204))  # Deep purple
$whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$blackBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::Black)
$redBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::Red)

# Fill background with solid purple
$graphics.FillRectangle($purpleBrush, 0, 0, 256, 256)

# Draw main screen frame (white rectangle)
$screenFrame = New-Object System.Drawing.Rectangle(48, 48, 160, 120)
$graphics.FillRectangle($whiteBrush, $screenFrame)

# Draw screen border (black)
$blackPen = New-Object System.Drawing.Pen([System.Drawing.Color]::Black, 3)
$graphics.DrawRectangle($blackPen, $screenFrame)

# Draw inner screen area (black)
$screenInner = New-Object System.Drawing.Rectangle(54, 54, 148, 108)
$graphics.FillRectangle($blackBrush, $screenInner)

# Draw corner marks (white squares)
$cornerSize = 12
$corners = @(
    @{x=48; y=48},   # Top-left
    @{x=196; y=48},  # Top-right  
    @{x=48; y=156},  # Bottom-left
    @{x=196; y=156}  # Bottom-right
)

foreach ($corner in $corners) {
    $graphics.FillRectangle($whiteBrush, $corner.x, $corner.y, $cornerSize, $cornerSize)
}

# Draw selection box with red dashed border
$selectionBox = New-Object System.Drawing.Rectangle(70, 70, 60, 40)
$redPen = New-Object System.Drawing.Pen([System.Drawing.Color]::Red, 2)
$redPen.DashStyle = [System.Drawing.Drawing2D.DashStyle]::Dash
$graphics.DrawRectangle($redPen, $selectionBox)

# Draw cursor (simple white triangle)
$cursorPoints = @(
    [System.Drawing.Point]::new(70, 70),
    [System.Drawing.Point]::new(85, 70),
    [System.Drawing.Point]::new(75, 85)
)
$graphics.FillPolygon($whiteBrush, $cursorPoints)

# Draw camera button (white circle)
$cameraX = 128 - 25
$cameraY = 200
$cameraSize = 50
$graphics.FillEllipse($whiteBrush, $cameraX, $cameraY, $cameraSize, $cameraSize)

# Draw inner camera button (purple circle)
$innerCameraSize = 25
$innerCameraX = $cameraX + 12
$innerCameraY = $cameraY + 12
$graphics.FillEllipse($purpleBrush, $innerCameraX, $innerCameraY, $innerCameraSize, $innerCameraSize)

# Save as PNG first
$pngPath = "icon-simple-256.png"
$bitmap.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)

# Create ICO using the simplest method
$icoPath = "app-simple.ico"
try {
    # Use the bitmap's GetHicon method
    $iconHandle = $bitmap.GetHicon()
    $icon = [System.Drawing.Icon]::FromHandle($iconHandle)
    
    # Save to file using FileStream
    $fileStream = New-Object System.IO.FileStream($icoPath, [System.IO.FileMode]::Create)
    $icon.Save($fileStream)
    $fileStream.Close()
    $icon.Dispose()
    
    Write-Host "Simple ICO created successfully: $icoPath"
} catch {
    Write-Host "Error creating ICO: $($_.Exception.Message)"
    # Fallback: try using the PNG directly
    $pngImage = [System.Drawing.Image]::FromFile($pngPath)
    $iconHandle = $pngImage.GetHicon()
    $icon = [System.Drawing.Icon]::FromHandle($iconHandle)
    
    $fileStream = New-Object System.IO.FileStream($icoPath, [System.IO.FileMode]::Create)
    $icon.Save($fileStream)
    $fileStream.Close()
    
    $icon.Dispose()
    $pngImage.Dispose()
    Write-Host "ICO created using fallback method: $icoPath"
}

# Clean up
$graphics.Dispose()
$bitmap.Dispose()
$purpleBrush.Dispose()
$whiteBrush.Dispose()
$blackBrush.Dispose()
$redBrush.Dispose()
$blackPen.Dispose()
$redPen.Dispose()

Write-Host ""
Write-Host "Simple icon created with:"
Write-Host "- Solid colors (no gradients)"
Write-Host "- Basic shapes"
Write-Host "- High contrast"
Write-Host "- Guaranteed compatibility"
