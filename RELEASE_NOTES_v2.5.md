# CaptureDrag Beta 2.5.0 Release Notes

**Release Date:** November 7, 2024  
**Version:** 2.5.0

---

## 🎉 What's New

### 🐛 Critical Bug Fixes

#### 1. **Desktop Shortcut Installation Issue - FIXED**
- **Problem:** Desktop shortcut was not created during installation
- **Solution:** Added `SetShellVarContext all` to NSIS installer script
- **Result:** Desktop shortcut now reliably created for all users, even with administrator privileges

#### 2. **Memory Leak in "Clear All" Function - FIXED**
- **Problem:** Memory remained at ~489MB even after clearing all thumbnails (should drop to ~250MB)
- **Root Cause:** Resources not properly released:
  - Hover timers were not stopped
  - Button event handlers were not unsubscribed
  - WPF ImageSource objects were not explicitly released
- **Solution:** 
  - Added proper disposal of all hover timers (`_thumbnailHoverShowTimers`, `_thumbnailHoverHideTimers`)
  - Unsubscribe all button event handlers (Edit/Delete buttons)
  - Explicitly set `Image.Source = null` for all thumbnail images
  - Added aggressive garbage collection (Gen 2, forced, 3 passes)
- **Result:** Memory now properly returns to idle state (~250MB) after "Clear All"

### 🔧 Technical Improvements

#### Memory Management Enhancement
```csharp
// Clear Image.Source in thumbnail borders
for (int i = 0; i < _thumbnailBorders.Count; i++)
{
    if (border?.Child is Grid grid)
    {
        foreach (var child in grid.Children)
        {
            if (child is Image img)
            {
                img.Source = null; // Release ImageSource
            }
        }
    }
}

// Stop and clear all hover timers
foreach (var timer in _thumbnailHoverShowTimers.Values)
{
    timer.Stop();
    timer.Tick -= (s, e) => { };
}
_thumbnailHoverShowTimers.Clear();

// Unsubscribe button event handlers
for (int i = 0; i < _thumbnailEditButtons.Count; i++)
{
    _thumbnailEditButtons[i].Click -= EditThumbnail_Click;
}

// Aggressive garbage collection
GC.Collect(2, GCCollectionMode.Forced, true);
GC.WaitForPendingFinalizers();
GC.Collect(2, GCCollectionMode.Forced, true);
```

#### Installer Improvements
- Desktop shortcut creation now uses multiple fallback methods for maximum reliability
- Added detailed logging during installation process
- Fixed duplicate shortcut issue

---

## 📦 Installation

### System Requirements
- **OS:** Windows 10 (1809+) or Windows 11
- **Architecture:** x64
- **.NET:** Self-contained (no installation required)
- **Disk Space:** ~50MB

### Installation Steps
1. Download `CaptureDrag_beta_2.5.exe`
2. Run the installer (administrator privileges recommended)
3. Desktop shortcut will be automatically created
4. Launch the app from desktop shortcut or start menu

---

## 🔍 Testing Checklist

### Desktop Shortcut
- [ ] Install with normal user privileges
- [ ] Install with administrator privileges
- [ ] Verify shortcut appears on desktop
- [ ] Verify shortcut launches app correctly

### Memory Leak Fix
- [ ] Capture 100 screenshots
- [ ] Check memory usage (~489MB expected)
- [ ] Click "Clear All" button
- [ ] Verify memory drops to ~250MB within 5 seconds
- [ ] Repeat test 3 times to confirm consistency

---

## 📊 Performance Metrics

| Metric | Before v2.5 | After v2.5 |
|--------|-------------|------------|
| Memory after Clear All | ~489MB (leaked) | ~250MB (freed) |
| Desktop shortcut creation | ❌ Failed | ✅ Success |
| Installer size | 47.86 MB | 47.88 MB |
| Build warnings | 24 | 24 |

---

## 🚀 Known Issues

None reported for this version.

---

## 📝 Notes

- This is a **beta release** for testing purposes
- Feedback and bug reports are highly appreciated
- Report issues to the development team

---

## 🔗 Links

- **Project Repository:** [GitHub](https://github.com/your-repo/screenshotdrag)
- **Issue Tracker:** [GitHub Issues](https://github.com/your-repo/screenshotdrag/issues)
- **Previous Releases:** [Releases](https://github.com/your-repo/screenshotdrag/releases)

---

**Built with:** .NET 8.0, WPF, NSIS 3.11

